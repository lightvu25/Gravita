using System;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public class PooledGlitchTransitionEffect : MonoBehaviour
{
    [Header("Animator")]
    [Tooltip("Animator playing the glitch clip. Auto-resolved on this GameObject if left empty.")]
    [SerializeField] private Animator targetAnimator;
    [Tooltip("Optional Animator state name on Layer 0 to restart from t=0. Leave empty to replay the default entry state.")]
    [SerializeField] private string animatorStateName = "";
    [Tooltip("Forces Animator.updateMode = UnscaledTime so the glitch still plays when Time.timeScale == 0 (e.g. Pause).")]
    [SerializeField] private bool forceUnscaledAnimatorTime = true;
    [Tooltip("Fallback duration (seconds) if UIPanelAnimator does not override duration and the Animator clip length is unavailable.")]
    [SerializeField, Min(0.01f)] private float defaultDuration = 0.35f;

    [Header("Layout Options")]
    [SerializeField] private Image targetImage;
    [Tooltip("Keep true for full-screen or full-panel stretched overlays.")]
    [SerializeField] private bool stretchFullScreen = true;

    private float elapsedTime;
    private float activeDuration;
    private bool isPlaying;
    private Action onCompleteCallback;

    public Image TargetImage => targetImage != null ? targetImage : (targetImage = GetComponent<Image>());
    public Animator TargetAnimator => targetAnimator != null ? targetAnimator : (targetAnimator = GetComponent<Animator>());

    public float DefaultDuration
    {
        get => defaultDuration;
        set => defaultDuration = Mathf.Max(0.01f, value);
    }

    public float ActiveDuration => activeDuration;
    public float ElapsedTime => elapsedTime;
    public bool IsPlaying => isPlaying;

    /// <summary>
    /// Spawns a <see cref="PooledGlitchTransitionEffect"/> from <see cref="ObjectPoolManager"/> (<see cref="ObjectPoolManager.PoolType.UI"/>)
    /// and plays its Animator state until <paramref name="durationOverride"/> (or clip duration) elapses before returning it to the pool.
    /// </summary>
    public static PooledGlitchTransitionEffect SpawnAndPlay(
        PooledGlitchTransitionEffect prefab,
        Transform parent,
        Action onComplete = null,
        float durationOverride = -1f)
    {
        if (prefab == null)
        {
            onComplete?.Invoke();
            return null;
        }

        PooledGlitchTransitionEffect instance = ObjectPoolManager.SpawnObject(
            prefab,
            Vector3.zero,
            Quaternion.identity,
            parent,
            ObjectPoolManager.PoolType.UI);

        if (instance == null)
        {
            onComplete?.Invoke();
            return null;
        }

        instance.transform.SetAsLastSibling();
        instance.Play(onComplete, durationOverride);
        return instance;
    }

    private void Awake()
    {
        if (targetImage == null)
            targetImage = GetComponent<Image>();

        if (targetImage != null)
            targetImage.raycastTarget = false;

        if (targetAnimator == null)
            targetAnimator = GetComponent<Animator>();

        if (forceUnscaledAnimatorTime && targetAnimator != null)
            targetAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
    }

    private void OnEnable()
    {
        if (stretchFullScreen && transform is RectTransform rt)
        {
            StretchFullScreen(rt);
        }

        if (forceUnscaledAnimatorTime && TargetAnimator != null)
        {
            TargetAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }
    }

    private void OnDisable()
    {
        isPlaying = false;
        elapsedTime = 0f;
        onCompleteCallback = null;
    }

    public void Play(Action onComplete = null, float durationOverride = -1f, bool autoCompleteInEditMode = true)
    {
        onCompleteCallback = onComplete;
        elapsedTime = 0f;

        if (stretchFullScreen && transform is RectTransform rt)
        {
            StretchFullScreen(rt);
        }

        if (TargetImage != null)
        {
            TargetImage.enabled = true;
            TargetImage.raycastTarget = false;
        }

        Animator anim = TargetAnimator;
        if (anim != null)
        {
            if (forceUnscaledAnimatorTime)
                anim.updateMode = AnimatorUpdateMode.UnscaledTime;
            anim.enabled = true;

            if (anim.runtimeAnimatorController != null && anim.isActiveAndEnabled)
            {
                if (!string.IsNullOrEmpty(animatorStateName))
                    anim.Play(animatorStateName, 0, 0f);
                else
                    anim.Play(0, 0, 0f);
                anim.Update(0f);
            }
        }

        activeDuration = ResolvePlaybackDuration(durationOverride, anim);
        isPlaying = true;

        if (!Application.isPlaying && autoCompleteInEditMode)
        {
            CompleteAndReturnToPool();
        }
    }

    private float ResolvePlaybackDuration(float durationOverride, Animator anim)
    {
        if (durationOverride > 0f)
            return durationOverride;

        if (anim != null && anim.runtimeAnimatorController != null && anim.isActiveAndEnabled)
        {
            AnimatorStateInfo stateInfo = anim.GetCurrentAnimatorStateInfo(0);
            float effectiveSpeed = Mathf.Abs(stateInfo.speed * stateInfo.speedMultiplier);
            if (stateInfo.length > 0.001f)
                return stateInfo.length / Mathf.Max(0.01f, effectiveSpeed);
        }

        return Mathf.Max(0.01f, defaultDuration);
    }

    private void Update()
    {
        if (!isPlaying)
            return;

        TickPlayback(Time.unscaledDeltaTime);
    }

    public void TickPlayback(float unscaledDeltaTime)
    {
        if (!isPlaying)
            return;

        elapsedTime += Mathf.Max(0f, unscaledDeltaTime);
        if (elapsedTime >= activeDuration)
        {
            CompleteAndReturnToPool();
        }
    }

    public void StopAndReturnToPool(bool invokeCallback = false)
    {
        isPlaying = false;
        elapsedTime = 0f;

        Action callback = onCompleteCallback;
        onCompleteCallback = null;

        if (invokeCallback)
            callback?.Invoke();

        if (gameObject != null && gameObject.activeSelf)
        {
            ObjectPoolManager.ReturnOrDeactivate(gameObject);
        }
    }

    private void CompleteAndReturnToPool()
    {
        StopAndReturnToPool(invokeCallback: true);
    }

    private static void StretchFullScreen(RectTransform rect)
    {
        if (rect == null)
            return;

        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
    }
}
