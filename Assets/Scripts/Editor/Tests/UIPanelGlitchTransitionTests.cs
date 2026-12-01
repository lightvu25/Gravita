using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

[TestFixture]
public class UIPanelGlitchTransitionTests
{
    private readonly List<GameObject> spawned = new List<GameObject>();

    [SetUp]
    public void SetUp()
    {
        ObjectPoolManager.ResetStaticState();
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = 0; i < ObjectPoolManager.ObjectPools.Count; i++)
        {
            var pool = ObjectPoolManager.ObjectPools[i];
            if (pool?.pooledObjects == null) continue;
            for (int j = 0; j < pool.pooledObjects.Count; j++)
            {
                if (pool.pooledObjects[j] != null)
                    Object.DestroyImmediate(pool.pooledObjects[j]);
            }
        }

        ObjectPoolManager.ResetStaticState();

        GameObject pooledRoot = GameObject.Find("Pooled Objects");
        if (pooledRoot != null)
            Object.DestroyImmediate(pooledRoot);

        for (int i = spawned.Count - 1; i >= 0; i--)
        {
            if (spawned[i] != null)
                Object.DestroyImmediate(spawned[i]);
        }
        spawned.Clear();
    }

    [Test]
    public void PooledGlitchTransitionEffect_CutsOffAtDurationOverride_BeforeFullDefaultDuration()
    {
        PooledGlitchTransitionEffect effect = CreateEffect("TestGlitchCutoff");
        effect.DefaultDuration = 0.35f;

        int completed = 0;
        effect.Play(() => completed++, durationOverride: 0.1f, autoCompleteInEditMode: false);

        Assert.IsTrue(effect.IsPlaying);
        Assert.AreEqual(0.1f, effect.ActiveDuration, 0.0001f);
        Assert.AreEqual(0, completed);
        Assert.IsTrue(effect.gameObject.activeSelf);

        effect.TickPlayback(0.05f);
        Assert.IsTrue(effect.IsPlaying);
        Assert.AreEqual(0, completed);
        Assert.IsTrue(effect.gameObject.activeSelf);

        effect.TickPlayback(0.05f);
        Assert.IsFalse(effect.IsPlaying);
        Assert.AreEqual(1, completed);
        Assert.IsFalse(effect.gameObject.activeSelf);
    }

    [Test]
    public void PooledGlitchTransitionEffect_UsesDefaultDuration_WhenDurationOverrideIsDisabled()
    {
        PooledGlitchTransitionEffect effect = CreateEffect("TestGlitchDefaultDuration");
        effect.DefaultDuration = 0.35f;

        int completed = 0;
        effect.Play(() => completed++, durationOverride: -1f, autoCompleteInEditMode: false);

        Assert.IsTrue(effect.IsPlaying);
        Assert.AreEqual(0.35f, effect.ActiveDuration, 0.0001f);

        effect.TickPlayback(0.20f);
        Assert.IsTrue(effect.IsPlaying);
        Assert.AreEqual(0, completed);

        effect.TickPlayback(0.16f);
        Assert.IsFalse(effect.IsPlaying);
        Assert.AreEqual(1, completed);
        Assert.IsFalse(effect.gameObject.activeSelf);
    }

    [Test]
    public void PooledGlitchTransitionEffect_StopAndReturnToPool_CancelsWithoutInvokingCallback()
    {
        PooledGlitchTransitionEffect effect = CreateEffect("TestGlitchCancel");
        int completed = 0;
        effect.Play(() => completed++, durationOverride: 0.25f, autoCompleteInEditMode: false);

        Assert.IsTrue(effect.IsPlaying);
        effect.StopAndReturnToPool(invokeCallback: false);

        Assert.IsFalse(effect.IsPlaying);
        Assert.AreEqual(0, completed);
        Assert.IsFalse(effect.gameObject.activeSelf);
    }

    [Test]
    public void UIPanelAnimator_GlitchMode_ResolvesDurationAndCompletesPlayInAndPlayOut()
    {
        PooledGlitchTransitionEffect prefab = CreateEffect("TestGlitchPrefab");
        prefab.gameObject.SetActive(false);

        var parentGo = Track(new GameObject("TestParent", typeof(RectTransform)));
        var panelGo = Track(new GameObject("TestGlitchPanel", typeof(RectTransform), typeof(CanvasGroup)));
        panelGo.transform.SetParent(parentGo.transform, false);

        UIPanelAnimator animator = panelGo.AddComponent<UIPanelAnimator>();
        var so = new SerializedObject(animator);
        so.FindProperty("mode").enumValueIndex = (int)UIPanelAnimator.AnimationMode.Glitch;
        so.FindProperty("glitchEffectPrefab").objectReferenceValue = prefab;
        so.FindProperty("glitchSpawnParent").objectReferenceValue = parentGo.transform;
        so.FindProperty("clampGlitchToDuration").boolValue = true;
        so.FindProperty("showDuration").floatValue = 0.1f;
        so.FindProperty("hideDuration").floatValue = 0.05f;
        so.FindProperty("deactivateOnHide").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();

        Assert.AreEqual(0.1f, animator.ResolveGlitchDuration(0.1f), 0.0001f);

        so.FindProperty("clampGlitchToDuration").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
        Assert.AreEqual(-1f, animator.ResolveGlitchDuration(0.1f), 0.0001f);

        so.FindProperty("clampGlitchToDuration").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();

        CanvasGroup cg = panelGo.GetComponent<CanvasGroup>();
        animator.PlayIn();
        Assert.IsTrue(panelGo.activeSelf);
        Assert.IsTrue(cg.interactable);
        Assert.IsTrue(cg.blocksRaycasts);

        int hidden = 0;
        animator.PlayOut(() => hidden++);
        Assert.AreEqual(1, hidden);
        Assert.IsFalse(panelGo.activeSelf);
    }

    [Test]
    public void GlitchBackdropPrefab_HasAnimatorUnscaledTime_AndPooledGlitchTransitionEffect()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/GlitchBackdrop.prefab");
        Assert.IsNotNull(prefab, "GlitchBackdrop.prefab must exist at Assets/Prefabs/UI/GlitchBackdrop.prefab.");
        Assert.IsNotNull(prefab.GetComponent<Image>(), "GlitchBackdrop.prefab must have an Image component.");

        Animator anim = prefab.GetComponent<Animator>();
        Assert.IsNotNull(anim, "GlitchBackdrop.prefab must have an Animator component for Option 2.");
        Assert.AreEqual(AnimatorUpdateMode.UnscaledTime, anim.updateMode,
            "GlitchBackdrop Animator must use AnimatorUpdateMode.UnscaledTime so it keeps playing when Time.timeScale == 0.");

        Assert.IsNotNull(prefab.GetComponent<PooledGlitchTransitionEffect>(),
            "GlitchBackdrop.prefab must have PooledGlitchTransitionEffect.");
    }

    private PooledGlitchTransitionEffect CreateEffect(string name)
    {
        var go = Track(new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Animator)));
        return go.AddComponent<PooledGlitchTransitionEffect>();
    }

    private GameObject Track(GameObject go)
    {
        spawned.Add(go);
        return go;
    }
}
