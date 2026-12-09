using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

[TestFixture]
public class GameFeelPhaseATests
{
    private const float Dt = 0.02f;
    private static readonly Vector3 ArenaOrigin = new Vector3(1600f, 1600f, 0f);

    private readonly List<GameObject> spawned = new List<GameObject>();
    private readonly List<UnityEngine.Object> tempAssets = new List<UnityEngine.Object>();
    private SimulationMode2D previousSimMode;
    private float savedTimeScale;

    private sealed class TestPopupPanel : MonoBehaviour, IUIPanel
    {
        public void Show() => gameObject.SetActive(true);
        public void Hide() => gameObject.SetActive(false);
    }

    [SetUp]
    public void SetUp()
    {
        previousSimMode = Physics2D.simulationMode;
        Physics2D.simulationMode = SimulationMode2D.Script;
        savedTimeScale = Time.timeScale;
        Time.timeScale = 1f;
    }

    [TearDown]
    public void TearDown()
    {
        SoundManager.UnscaledTimeProvider = () => Time.unscaledTime;
        EntityAudio.UnscaledTimeProvider = () => Time.unscaledTime;
        CinemachineCameraShake2D.FrameCountProvider = () => Time.frameCount;

        for (int i = spawned.Count - 1; i >= 0; i--)
        {
            GameObject go = spawned[i];
            if (go == null)
                continue;

            if (!Application.isPlaying)
            {
                MonoBehaviour[] behaviours = go.GetComponentsInChildren<MonoBehaviour>(true);
                for (int b = 0; b < behaviours.Length; b++)
                {
                    MonoBehaviour mb = behaviours[b];
                    if (mb == null)
                        continue;

                    if (mb.enabled && mb.gameObject.activeInHierarchy)
                        InvokeLifecycleIfPresent(mb, "OnDisable");

                    InvokeLifecycleIfPresent(mb, "OnDestroy");
                }
            }

            UnityEngine.Object.DestroyImmediate(go);
        }
        spawned.Clear();

        for (int i = tempAssets.Count - 1; i >= 0; i--)
        {
            if (tempAssets[i] != null)
                UnityEngine.Object.DestroyImmediate(tempAssets[i]);
        }
        tempAssets.Clear();

        Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
        Physics2D.simulationMode = previousSimMode;
        Physics2D.SyncTransforms();
    }

    private GameObject Track(GameObject go)
    {
        spawned.Add(go);
        return go;
    }

    private static void InvokeLifecycleIfPresent(object target, string methodName)
    {
        if (target == null)
            return;

        MethodInfo method = target.GetType().GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        method?.Invoke(target, null);
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsNotNull(field, $"Expected field '{fieldName}' on {target.GetType().Name}.");
        field.SetValue(target, value);
    }

    private static Vector2 CellCenter(int cx, int cy) =>
        new Vector2(ArenaOrigin.x + cx + 0.5f, ArenaOrigin.y + cy + 0.5f);

    [Test]
    public void SoundConfigAsset_AllEntries_HaveAssignedClipsAndFastTileTickInterval()
    {
        SoundConfig cfg = AssetDatabase.LoadAssetAtPath<SoundConfig>("Assets/Data/Sound/SoundConfig.asset");
        Assert.IsNotNull(cfg, "Assets/Data/Sound/SoundConfig.asset must exist.");

        FieldInfo[] fields = typeof(SoundConfig).GetFields(BindingFlags.Public | BindingFlags.Instance);
        int checkedCount = 0;
        for (int i = 0; i < fields.Length; i++)
        {
            if (fields[i].FieldType != typeof(SoundEntry))
                continue;

            SoundEntry entry = (SoundEntry)fields[i].GetValue(cfg);
            checkedCount++;
            Assert.IsTrue(entry.HasClips, $"SoundConfig.{fields[i].Name} must have at least one AudioClip assigned.");
        }

        Assert.GreaterOrEqual(checkedCount, 29, "SoundConfig must define all Phase A SoundEntry fields.");
        Assert.LessOrEqual(cfg.tileTick.minInterval, 0.01f, "tileTick.minInterval must be <= 0.01s so 33.3ms ticks never drop.");
    }

    [Test]
    public void PlayerMovement_RedirectAndPhaseLaunch_DoNotInflateMoveStarted_OrMisroutePhaseToRedirected()
    {
        BuildWallBoxArena(width: 10, height: 5);
        PlayerMovement player = CreateTestPlayer(CellCenter(1, 2), speed: 15f);

        int moveStartedCount = 0;
        int redirectedCount = 0;
        player.OnMoveStarted += _ => moveStartedCount++;
        player.OnRedirected += _ => redirectedCount++;

        // 1. Launch from rest -> OnMoveStarted fires once.
        player.QueueDirection(Vector2.right);
        player.SimulateStep(Dt);
        Assert.AreEqual(1, moveStartedCount, "Launching from rest must fire OnMoveStarted exactly once.");
        Assert.AreEqual(0, redirectedCount);

        // 2. Wedge/Pad Redirect -> OnRedirected fires once, OnMoveStarted does NOT re-fire.
        player.Redirect(Vector2.up, CellCenter(3, 2));
        Assert.AreEqual(1, moveStartedCount, "Redirect must not re-fire OnMoveStarted.");
        Assert.AreEqual(1, redirectedCount, "Redirect must fire OnRedirected once.");

        // 3. VectorLauncher StartPhaseLaunch + arrival -> neither OnMoveStarted nor OnRedirected fires.
        player.StartPhaseLaunch(CellCenter(3, 2), CellCenter(6, 2), Vector2.right, VelocityTier.KineticRam, 1.6f);
        Assert.AreEqual(1, moveStartedCount, "StartPhaseLaunch must not fire OnMoveStarted.");
        Assert.AreEqual(1, redirectedCount, "StartPhaseLaunch must not fire OnRedirected.");

        for (int i = 0; i < 12; i++)
            player.SimulateStep(Dt);

        Assert.AreEqual(1, moveStartedCount, "Phase arrival must not fire OnMoveStarted.");
        Assert.AreEqual(1, redirectedCount, "Phase arrival must not fire OnRedirected.");
    }

    [Test]
    public void CinemachineCameraShake2D_SameFrameImpulses_CoalesceToMaxForceWithoutStacking()
    {
        var go = Track(new GameObject("TestCameraShake"));
        var shake = go.AddComponent<CinemachineCameraShake2D>();

        int fakeFrame = 42;
        CinemachineCameraShake2D.FrameCountProvider = () => fakeFrame;
        shake.ResetCoalescingState();

        shake.ShakeCamera(Vector2.right, 0.22f);
        Assert.AreEqual(1, shake.EmittedImpulseCount);
        Assert.AreEqual(0.22f, shake.MaxForceInCurrentFrame, 0.0001f);
        Assert.AreEqual(Vector3.right * 0.22f, shake.LastEmittedVelocity);

        // Equal same-frame impulse is dropped completely (e.g., 2-block Breaker sweep).
        shake.ShakeCamera(Vector2.right, 0.22f);
        Assert.AreEqual(1, shake.EmittedImpulseCount);
        Assert.AreEqual(0.22f, shake.MaxForceInCurrentFrame, 0.0001f);

        // Stronger same-frame impulse emits only the delta (0.28 - 0.22 = 0.06).
        shake.ShakeCamera(Vector2.up, 0.28f);
        Assert.AreEqual(2, shake.EmittedImpulseCount);
        Assert.AreEqual(0.28f, shake.MaxForceInCurrentFrame, 0.0001f);
        Assert.AreEqual(0.06f, shake.LastEmittedVelocity.magnitude, 0.0001f);

        // Next frame starts a fresh budget.
        fakeFrame = 43;
        shake.ShakeCamera(Vector2.down, 0.13f);
        Assert.AreEqual(3, shake.EmittedImpulseCount);
        Assert.AreEqual(0.13f, shake.MaxForceInCurrentFrame, 0.0001f);
    }

    [Test]
    public void PlayerImpactFeedback_HitStopAndUIManager_CoordinateTimeScaleOwnershipCleanly()
    {
        var uiGo = Track(new GameObject("TestUIManager"));
        var pauseGo = Track(new GameObject("PausePopup"));
        pauseGo.SetActive(false);
        pauseGo.AddComponent<TestPopupPanel>();

        var uiManager = uiGo.AddComponent<UIManager>();
        var mappings = new List<UIManager.UIPanelMapping>
        {
            new UIManager.UIPanelMapping
            {
                panelType = UIPanelType.Pause,
                panelObject = pauseGo,
                layer = UILayer.Popup,
                freezeTime = true
            }
        };
        SetPrivateField(uiManager, "panelMappings", mappings);
        InvokeLifecycleIfPresent(uiManager, "Awake");
        Assert.IsTrue(uiManager.IsPanelRegistered(UIPanelType.Pause), "Test Pause panel must be registered in EditMode.");

        var playerGo = Track(new GameObject("TestImpactPlayer"));
        playerGo.AddComponent<Rigidbody2D>();
        playerGo.AddComponent<BoxCollider2D>();
        playerGo.AddComponent<PlayerMovement>();
        var impact = playerGo.AddComponent<PlayerImpactFeedback>();
        InvokeLifecycleIfPresent(impact, "Awake");
        InvokeLifecycleIfPresent(impact, "OnEnable");

        // 1. Trigger hit-stop -> Time.timeScale drops to 0 and IsHitStopActive becomes true.
        impact.TriggerHitStop(0.05f);
        Assert.IsTrue(PlayerImpactFeedback.IsHitStopActive);
        Assert.AreEqual(0f, Time.timeScale, 0.0001f);
        float firstEnd = impact.ActiveHitStopEndRealtime;

        // 2. Chained hit-stop extends end timestamp while still active.
        impact.TriggerHitStop(0.25f);
        Assert.GreaterOrEqual(impact.ActiveHitStopEndRealtime, firstEnd);
        Assert.IsTrue(PlayerImpactFeedback.IsHitStopActive);

        // 3. Opening a freezing Pause popup while hit-stop ends must keep Time.timeScale at 0.
        uiManager.OpenPanel(UIPanelType.Pause);
        Assert.IsTrue(uiManager.HasTimeFreezingPopupOpen);

        impact.CancelHitStop();
        Assert.IsFalse(PlayerImpactFeedback.IsHitStopActive);
        Assert.AreEqual(0f, Time.timeScale, 0.0001f, "Ending hit-stop while Pause modal is open must preserve freeze.");

        // 4. Closing the Pause modal restores Time.timeScale to 1.
        uiManager.CloseTopPopup();
        Assert.IsFalse(uiManager.HasTimeFreezingPopupOpen);
        Assert.AreEqual(1f, Time.timeScale, 0.0001f);
    }

    [Test]
    public void CrackedBlock_BreakWithDirection_StoresNormalizedLastBreakDirection()
    {
        var blockGo = Track(new GameObject("TestCrackedBlock"));
        blockGo.SetActive(false);
        int wallLayer = LayerMask.NameToLayer("Wall");
        if (wallLayer >= 0)
            blockGo.layer = wallLayer;

        blockGo.AddComponent<BoxCollider2D>();
        var cracked = blockGo.AddComponent<CrackedBlock>();
        blockGo.SetActive(true);

        Vector2 observedOnEvent = Vector2.zero;
        Action<CrackedBlock> handler = b => observedOnEvent = b.LastBreakDirection;
        CrackedBlock.OnAnyBroken += handler;
        try
        {
            cracked.Break(new Vector2(3f, 0f));
        }
        finally
        {
            CrackedBlock.OnAnyBroken -= handler;
        }

        Assert.IsTrue(cracked.IsBroken);
        Assert.AreEqual(Vector2.right, cracked.LastBreakDirection);
        Assert.AreEqual(Vector2.right, observedOnEvent);

        cracked.ResetBlock();
        Assert.IsFalse(cracked.IsBroken);
        Assert.AreEqual(Vector2.zero, cracked.LastBreakDirection);
    }

    [Test]
    public void EntityAudio_SameFrameMagnetCoinSweep_AllocatesDistinctVoicesWithAscendingSemitones()
    {
        AudioClip coinClip = AudioClip.Create("TestCoinClip", 4410, 1, 44100, false);
        tempAssets.Add(coinClip);

        SoundConfig cfg = ScriptableObject.CreateInstance<SoundConfig>();
        cfg.coinCollect = new SoundEntry
        {
            clips = new[] { coinClip },
            volume = 0.8f,
            randomizePitch = false,
            pitchVariance = 0f,
            minInterval = 0.01f
        };
        tempAssets.Add(cfg);

        var smGo = Track(new GameObject("TestSoundManager"));
        var poolRoot = new GameObject("SFXPool");
        poolRoot.transform.SetParent(smGo.transform, false);

        var poolSources = new List<AudioSource>();
        for (int i = 0; i < 10; i++)
        {
            var voiceGo = new GameObject($"SFX_{i}");
            voiceGo.transform.SetParent(poolRoot.transform, false);
            poolSources.Add(voiceGo.AddComponent<AudioSource>());
        }

        var sm = smGo.AddComponent<SoundManager>();
        SetPrivateField(sm, "soundConfig", cfg);
        SetPrivateField(sm, "poolContainer", poolRoot.transform);
        InvokeLifecycleIfPresent(sm, "Awake");
        Assert.AreSame(sm, SoundManager.Instance, "SoundManager singleton must be active in EditMode.");

        var entityGo = Track(new GameObject("TestEntityAudio"));
        var entityAudio = entityGo.AddComponent<EntityAudio>();
        InvokeLifecycleIfPresent(entityAudio, "Awake");
        InvokeLifecycleIfPresent(entityAudio, "OnEnable");
        entityAudio.ResetStreakState();
        Assert.IsTrue(EntityAudio.HasActiveInstance, "EntityAudio must register active instance on OnEnable.");

        float fakeTime = 100f;
        SoundManager.UnscaledTimeProvider = () => fakeTime;
        EntityAudio.UnscaledTimeProvider = () => fakeTime;

        // Collect 4 coins on the exact same unscaled timestamp (Magnet sweep): 3 fallback + 1 custom-SFX coin.
        for (int i = 0; i < 4; i++)
        {
            var coinGo = Track(new GameObject($"TestCoin_{i}"));
            var col = coinGo.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            var collectible = coinGo.AddComponent<Collectible>();
            if (i == 3)
                SetPrivateField(collectible, "collectSfx", coinClip);

            coinGo.SetActive(true);
            InvokeLifecycleIfPresent(collectible, "Awake");
            collectible.Collect();
        }

        var playedPitches = new List<float>();
        for (int i = 0; i < poolSources.Count; i++)
        {
            if (poolSources[i].clip != null)
                playedPitches.Add(poolSources[i].pitch);
        }

        Assert.AreEqual(4, playedPitches.Count, "All 4 same-frame Magnet coins must allocate distinct SFXPool voices.");
        playedPitches.Sort();
        Assert.AreEqual(1.0000f, playedPitches[0], 0.002f);
        Assert.AreEqual(Mathf.Pow(1.0594631f, 1), playedPitches[1], 0.002f);
        Assert.AreEqual(Mathf.Pow(1.0594631f, 2), playedPitches[2], 0.002f);
        Assert.AreEqual(Mathf.Pow(1.0594631f, 3), playedPitches[3], 0.002f);
    }

    [Test]
    public void VfxRotationUtility_Splits3DZParticlesFrom2DXAnimations()
    {
        var particleGo = Track(new GameObject("Test3DParticlePrefab"));
        particleGo.AddComponent<ParticleSystem>();

        var animGo = Track(new GameObject("Test2DAnimPrefab"));
        animGo.AddComponent<Animator>();

        Quaternion pRot = VfxRotationUtility.ResolveRotationForPrefab(particleGo, align: true, Vector2.right);
        Vector3 emittedForward = pRot * Vector3.forward;
        Assert.Greater(Vector3.Dot(emittedForward.normalized, Vector3.right), 0.99f, "ParticleSystem prefabs must align local +Z with direction.");

        Quaternion aRot = VfxRotationUtility.ResolveRotationForPrefab(animGo, align: true, Vector2.up);
        Vector3 animatedRight = aRot * Vector3.right;
        Assert.Greater(Vector3.Dot(animatedRight.normalized, Vector3.up), 0.99f, "Animator sprite prefabs must align local +X in XY with direction.");
    }

    [Test]
    public void OverclockPostFxController_WallImpactAndCloseCall_DoNotFlashVignetteOrPostFx()
    {
        BuildWallBoxArena(width: 10, height: 5);
        PlayerMovement player = CreateTestPlayer(CellCenter(1, 2), speed: 25f);

        var shakeGo = Track(new GameObject("TestShake"));
        var shake = shakeGo.AddComponent<CinemachineCameraShake2D>();
        InvokeLifecycleIfPresent(shake, "Awake");
        shake.ResetCoalescingState();

        var impact = player.gameObject.AddComponent<PlayerImpactFeedback>();
        InvokeLifecycleIfPresent(impact, "Awake");
        InvokeLifecycleIfPresent(impact, "OnEnable");

        var volGo = Track(new GameObject("TestGlobalVolume"));
        var volume = volGo.AddComponent<Volume>();
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        tempAssets.Add(profile);

        var vig = profile.Add<Vignette>(overrides: true);
        vig.color.value = Color.black;
        vig.intensity.value = 0.2f;
        var bloom = profile.Add<Bloom>(overrides: true);
        bloom.intensity.value = 5f;
        var ca = profile.Add<ChromaticAberration>(overrides: true);
        ca.intensity.value = 0.2f;
        volume.profile = profile;
        tempAssets.Add(vig);
        tempAssets.Add(bloom);
        tempAssets.Add(ca);

        var postFx = player.gameObject.AddComponent<OverclockPostFxController>();
        SetPrivateField(postFx, "globalVolume", volume);
        SetPrivateField(postFx, "playerMovement", player);
        InvokeLifecycleIfPresent(postFx, "Awake");
        InvokeLifecycleIfPresent(postFx, "OnEnable");

        Assert.IsFalse(postFx.EnablePostFxSurge, "Post-FX surge flashing must be disabled by default.");

        // Slide 7 tiles right into wall at KineticRam tier.
        int frame = 100;
        CinemachineCameraShake2D.FrameCountProvider = () => ++frame;
        player.QueueDirection(Vector2.right);
        for (int i = 0; i < 40; i++)
        {
            player.SimulateStep(Dt);
            Physics2D.Simulate(Dt);
            Physics2D.SyncTransforms();
            if (i > 0 && !player.IsMoving)
                break;
        }

        Assert.IsFalse(player.IsMoving, "Player must reach the right wall and stop.");
        Assert.AreEqual(VelocityTier.KineticRam, player.LastImpactTier);
        Assert.GreaterOrEqual(shake.EmittedImpulseCount, 1, "Camera shake must still fire on wall impact.");
        Assert.AreEqual(0.2f, vig.intensity.value, 0.0001f, "Vignette intensity must not flash on wall impact.");
        Assert.AreEqual(5f, bloom.intensity.value, 0.0001f, "Bloom intensity must remain at baseline.");
        Assert.AreEqual(0.2f, ca.intensity.value, 0.0001f, "ChromaticAberration must remain at baseline.");

        // Also invoke HandleCloseCall directly to verify close-call triggers leave Vignette unchanged.
        MethodInfo handleCloseCall = typeof(OverclockPostFxController).GetMethod(
            "HandleCloseCall",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(handleCloseCall);
        handleCloseCall.Invoke(postFx, new object[] { Vector3.zero });

        Assert.AreEqual(0.2f, vig.intensity.value, 0.0001f, "Vignette intensity must not flash on close call.");
        Assert.AreEqual(5f, bloom.intensity.value, 0.0001f);
        Assert.AreEqual(0.2f, ca.intensity.value, 0.0001f);
    }

    [Test]
    public void BreakableBlocksAndFloors_EmitBreakEvent_DeactivateWithoutDestroy_AndRestoreOnReset()
    {
        Sprite testSpriteA = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
        Sprite testSpriteB = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0f), 4f);
        tempAssets.Add(testSpriteA);
        tempAssets.Add(testSpriteB);

        // Verify zero duplicate per-entity particle prefab fields remain (InteractionEffectPlayer is single source of truth).
        const BindingFlags PrivateInst = BindingFlags.Instance | BindingFlags.NonPublic;
        Assert.IsNull(typeof(CrackedBlock).GetField("breakParticlePrefab", PrivateInst));
        Assert.IsNull(typeof(BrittleFloor).GetField("breakParticlePrefab", PrivateInst));
        Assert.IsNull(typeof(FailingTile).GetField("breakParticlePrefab", PrivateInst));
        Assert.IsNull(typeof(Hazard).GetField("breakParticlePrefab", PrivateInst));
        Assert.IsNull(typeof(Collectible).GetField("collectParticlePrefab", PrivateInst));

        int globalBreakBroadcasts = 0;
        Action<Component, InteractionContext> globalBreakListener = (_, ctx) =>
        {
            if (ctx.Kind == InteractionKind.Break) globalBreakBroadcasts++;
        };
        PlayerInteractableEvents.OnAnyInteracted += globalBreakListener;
        try
        {
            // 1. CrackedBlock uses its SpriteRenderer directly & hides via ObjectPoolManager.ReturnOrDeactivate
            var crackedGo = Track(new GameObject("TestCrackedPrefabStyle"));
            var crackedSr = crackedGo.AddComponent<SpriteRenderer>();
            crackedSr.sprite = testSpriteA;
            var crackedCol = crackedGo.AddComponent<BoxCollider2D>();
            var cracked = crackedGo.AddComponent<CrackedBlock>();
            InvokeLifecycleIfPresent(cracked, "Awake");
            Assert.AreSame(testSpriteA, crackedSr.sprite);

            int crackedBreakEvents = 0;
            cracked.OnPlayerInteracted += ctx =>
            {
                if (ctx.Kind == InteractionKind.Break) crackedBreakEvents++;
            };

            cracked.Break(Vector2.right);
            Assert.AreEqual(1, crackedBreakEvents);
            Assert.IsTrue(cracked.IsBroken);
            Assert.IsFalse(crackedCol.enabled);
            Assert.IsFalse(crackedSr.enabled, "Root SpriteRenderer must be hidden when CrackedBlock breaks.");
            Assert.IsFalse(crackedGo.activeSelf, "Non-pooled CrackedBlock must deactivate safely without Destroy.");

            cracked.ResetBlock();
            Assert.IsFalse(cracked.IsBroken);
            Assert.IsTrue(crackedGo.activeSelf);
            Assert.IsTrue(crackedSr.enabled);
            Assert.IsTrue(crackedCol.enabled);
            Assert.AreSame(testSpriteA, crackedSr.sprite);

            // 2. EnergyGate uses Sprite visuals (closedSprite / openSprite) via GameplayVisualUtility.ApplySpriteOrTint
            var gateGo = Track(new GameObject("TestEnergyGateSprites"));
            var gateSr = gateGo.AddComponent<SpriteRenderer>();
            var gateCol = gateGo.AddComponent<BoxCollider2D>();
            gateCol.offset = new Vector2(0f, 0.5f);
            var gate = gateGo.AddComponent<EnergyGate>();
            SetPrivateField(gate, "closedSprite", testSpriteA);
            SetPrivateField(gate, "openSprite", testSpriteB);
            InvokeLifecycleIfPresent(gate, "Awake");
            Assert.AreSame(testSpriteA, gateSr.sprite);
            Assert.AreEqual(Color.white, gateSr.color);
            gate.SetPowered(true);
            Assert.AreSame(testSpriteB, gateSr.sprite);
            Assert.AreEqual(Color.white, gateSr.color);

            // 3. BrittleFloor with bottom-pivot offset (0, 0.5) resolves CellCenter accurately, swaps crackedSprite, & shatters cleanly
            var brittleGo = Track(new GameObject("TestBrittlePrefabStyle"));
            brittleGo.transform.position = new Vector3(10f, 20f, 0f);
            var brittleSr = brittleGo.AddComponent<SpriteRenderer>();
            brittleSr.sprite = testSpriteA;
            var brittleTrigger = brittleGo.AddComponent<BoxCollider2D>();
            brittleTrigger.isTrigger = true;
            brittleTrigger.offset = new Vector2(0f, 0.5f);
            var brittle = brittleGo.AddComponent<BrittleFloor>();
            SetPrivateField(brittle, "crackedSprite", testSpriteB);
            InvokeLifecycleIfPresent(brittle, "Awake");
            Assert.AreEqual(new Vector2(10f, 20.5f), brittle.CellCenter, "Bottom-pivot BrittleFloor must resolve CellCenter via Collider2D.offset.");
            Assert.IsTrue(brittleTrigger.enabled);

            int brittleBreakEvents = 0;
            brittle.OnPlayerInteracted += ctx =>
            {
                if (ctx.Kind == InteractionKind.Break) brittleBreakEvents++;
            };

            brittle.Shatter(Vector2.up);

            Assert.AreEqual(1, brittleBreakEvents);
            Assert.IsTrue(brittle.IsShattered);
            Assert.IsFalse(brittleTrigger.enabled);
            Assert.IsFalse(brittleSr.enabled);
            Assert.IsFalse(brittleGo.activeSelf, "Non-pooled BrittleFloor must deactivate after shattering (open walkable floor).");

            brittle.ResetTile();
            Assert.IsFalse(brittle.IsShattered);
            Assert.IsTrue(brittleGo.activeSelf);
            Assert.IsTrue(brittleSr.enabled);
            Assert.IsTrue(brittleTrigger.enabled);
            Assert.AreSame(testSpriteA, brittleSr.sprite);

            // 4. Pooled breakable block returns directly to ObjectPoolManager on Break
            ObjectPoolManager.ResetStaticState();
            var pooledTemplate = Track(new GameObject("PooledCrackedTemplate"));
            pooledTemplate.AddComponent<SpriteRenderer>();
            pooledTemplate.AddComponent<BoxCollider2D>();
            pooledTemplate.AddComponent<CrackedBlock>();
            pooledTemplate.SetActive(false);

            GameObject spawnedPooled = ObjectPoolManager.SpawnObject(pooledTemplate, new Vector3(30f, 30f, 0f), Quaternion.identity, ObjectPoolManager.PoolType.GameObject);
            Track(spawnedPooled);
            CrackedBlock pooledCracked = spawnedPooled.GetComponent<CrackedBlock>();
            InvokeLifecycleIfPresent(pooledCracked, "Awake");
            pooledCracked.Break(Vector2.left);
            Assert.IsFalse(spawnedPooled.activeSelf, "Pooled CrackedBlock must hide back into ObjectPoolManager on Break.");

            // 5. Breakable Hazard trap
            var hazardGo = Track(new GameObject("TestBreakableTrap"));
            var hazardSr = hazardGo.AddComponent<SpriteRenderer>();
            hazardSr.sprite = testSpriteA;
            var hazardCol = hazardGo.AddComponent<BoxCollider2D>();
            hazardCol.isTrigger = true;
            var hazard = hazardGo.AddComponent<Hazard>();
            InvokeLifecycleIfPresent(hazard, "Awake");
            Assert.AreSame(testSpriteA, hazardSr.sprite);

            int hazardBreakEvents = 0;
            hazard.OnPlayerInteracted += ctx =>
            {
                if (ctx.Kind == InteractionKind.Break) hazardBreakEvents++;
            };

            Assert.IsTrue(hazard.BreakTrap());
            Assert.AreEqual(1, hazardBreakEvents);
            Assert.IsTrue(hazard.IsBroken);
            Assert.IsFalse(hazardCol.enabled);
            Assert.IsFalse(hazardSr.enabled);
            Assert.IsFalse(hazardGo.activeSelf);

            hazard.ResetHazard();
            Assert.IsFalse(hazard.IsBroken);
            Assert.IsTrue(hazardGo.activeSelf);
            Assert.IsTrue(hazardSr.enabled);
            Assert.IsTrue(hazardCol.enabled);

            // 4 Break broadcasts across CrackedBlock, BrittleFloor, pooled CrackedBlock, and Hazard
            Assert.AreEqual(4, globalBreakBroadcasts, "All breakable entities must broadcast InteractionKind.Break via PlayerInteractableEvents.");
        }
        finally
        {
            PlayerInteractableEvents.OnAnyInteracted -= globalBreakListener;
            GameObject pooledRoot = GameObject.Find("Pooled Objects");
            if (pooledRoot != null)
                UnityEngine.Object.DestroyImmediate(pooledRoot);
            ObjectPoolManager.ResetStaticState();
        }
    }

    [Test]
    public void PlayerMovement_1x1BodyFromWallStop_ShattersBottomPivotBrittleAt3Tiles_AndCrushesCrackedAt5Tiles()
    {
        BuildWallBoxArena(width: 10, height: 5);
        int wallLayer = LayerMask.NameToLayer("Wall");

        // Real Gameplay.unity Player uses 1x1 BoxCollider2D: start at cell (5, 2), slide RIGHT into wall at x=9 (stops at cell 8: x = 8.499)
        PlayerMovement player = CreateTestPlayer(CellCenter(5, 2), speed: 30f);
        player.GetComponent<BoxCollider2D>().size = Vector2.one;
        Physics2D.SyncTransforms();

        player.QueueDirection(Vector2.right);
        for (int i = 0; i < 40; i++)
        {
            player.SimulateStep(Dt);
            Physics2D.Simulate(Dt);
            Physics2D.SyncTransforms();
            if (i > 0 && !player.IsMoving) break;
        }
        Assert.IsFalse(player.IsMoving);

        // Place Level_012-style bottom-pivot BrittleFloor 3 cells left at cell (5, 2) -> center (5.5, 2.5)
        Vector2 brittleCenter = CellCenter(5, 2);
        var brittleGo = Track(new GameObject("Level012StyleBrittle"));
        brittleGo.transform.position = new Vector3(brittleCenter.x + 0.015625f, brittleCenter.y - 0.484375f, 0f);
        brittleGo.AddComponent<SpriteRenderer>();
        var brittleCol = brittleGo.AddComponent<BoxCollider2D>();
        brittleCol.isTrigger = true;
        brittleCol.size = new Vector2(0.96875f, 0.96875f);
        brittleCol.offset = new Vector2(-0.015625f, 0.484375f);
        var brittle = brittleGo.AddComponent<BrittleFloor>();
        InvokeLifecycleIfPresent(brittle, "Awake");
        Physics2D.SyncTransforms();

        // Slide LEFT from wall stop at cell (8, 2) across cell (5, 2) (3 tiles = Cruise) all the way to left wall cell (1, 2)
        player.QueueDirection(Vector2.left);
        for (int i = 0; i < 60; i++)
        {
            player.SimulateStep(Dt);
            Physics2D.Simulate(Dt);
            Physics2D.SyncTransforms();
            if (i > 0 && !player.IsMoving) break;
        }

        Assert.IsTrue(brittle.IsShattered, "3-tile Cruise slide from a wall stop (2.999u) must shatter bottom-pivot BrittleFloor at cell centre.");
        Assert.IsFalse(brittleGo.activeSelf, "Shattered BrittleFloor must deactivate/hide via ObjectPoolManager.");

        // Now player is stopped against left wall at cell (1, 2) (x = 1.501). Place CrackedBlock 5 steps right at cell (7, 2) (player stops/crushes at x = 6.5 -> 4.999u = 5 tiles = KineticRam).
        Vector2 crackedCenter = CellCenter(7, 2);
        var crackedGo = Track(new GameObject("BottomPivotCracked"));
        crackedGo.layer = wallLayer;
        crackedGo.transform.position = new Vector3(crackedCenter.x, crackedCenter.y - 0.5f, 0f);
        crackedGo.AddComponent<SpriteRenderer>();
        var crackedCol = crackedGo.AddComponent<BoxCollider2D>();
        crackedCol.size = Vector2.one;
        crackedCol.offset = new Vector2(0f, 0.5f);
        var cracked = crackedGo.AddComponent<CrackedBlock>();
        InvokeLifecycleIfPresent(cracked, "Awake");
        Physics2D.SyncTransforms();

        player.QueueDirection(Vector2.right);
        for (int i = 0; i < 60; i++)
        {
            player.SimulateStep(Dt);
            Physics2D.Simulate(Dt);
            Physics2D.SyncTransforms();
            if (i > 0 && !player.IsMoving) break;
        }

        Assert.IsTrue(cracked.IsBroken, "5-tile KineticRam slide from a wall stop (4.999u) must smash CrackedBlock and slide through.");
        Assert.IsFalse(crackedGo.activeSelf, "Broken CrackedBlock must deactivate/hide via ObjectPoolManager.");
        Assert.Greater(player.transform.position.x, crackedCenter.x + 0.5f, "Player must continue sliding past the broken CrackedBlock.");
    }

    [Test]
    public void PlayerMovement_1x1BodyInOneTileCorridor_NeverOscillatesOrTunnelsThroughWalls()
    {
        // Build a 1-tile-wide L-corridor (mirroring Level_006 top-left stem & top bar):
        // walkable cells: (1,1)..(1,5) vertical 1-tile corridor, (1,5)..(5,5) horizontal 1-tile corridor.
        int wallLayer = LayerMask.NameToLayer("Wall");
        Assert.GreaterOrEqual(wallLayer, 0);

        var tempTile = ScriptableObject.CreateInstance<Tile>();
        tempTile.colliderType = Tile.ColliderType.Grid;
        tempAssets.Add(tempTile);

        var gridGo = Track(new GameObject("CorridorJitterTestGrid"));
        gridGo.transform.position = ArenaOrigin;
        var grid = gridGo.AddComponent<Grid>();
        grid.cellSize = new Vector3(1f, 1f, 0f);

        var wallGo = new GameObject("WallTilemap");
        wallGo.layer = wallLayer;
        wallGo.transform.SetParent(gridGo.transform, false);
        var tm = wallGo.AddComponent<Tilemap>();
        wallGo.AddComponent<TilemapRenderer>();
        var tmCol = wallGo.AddComponent<TilemapCollider2D>();
        tmCol.compositeOperation = Collider2D.CompositeOperation.Merge;
        var wallRb = wallGo.AddComponent<Rigidbody2D>();
        wallRb.bodyType = RigidbodyType2D.Static;
        var composite = wallGo.AddComponent<CompositeCollider2D>();
        composite.geometryType = CompositeCollider2D.GeometryType.Polygons;

        for (int x = 0; x <= 6; x++)
        {
            for (int y = 0; y <= 6; y++)
            {
                bool walkable = (x == 1 && y >= 1 && y <= 5) || (y == 5 && x >= 1 && x <= 5);
                if (!walkable)
                    tm.SetTile(new Vector3Int(x, y, 0), tempTile);
            }
        }
        tm.RefreshAllTiles();
        tmCol.ProcessTilemapChanges();
        composite.GenerateGeometry();
        Physics2D.SyncTransforms();

        PlayerMovement player = CreateTestPlayer(CellCenter(1, 4), speed: 30f);
        player.GetComponent<BoxCollider2D>().size = Vector2.one;
        var playerRb = player.GetComponent<Rigidbody2D>();
        Physics2D.SyncTransforms();

        // 1. Slide DOWN to dead-end (1,1) and idle for 15 ticks — must never oscillate horizontally
        player.QueueDirection(Vector2.down);
        for (int i = 0; i < 20; i++)
        {
            player.SimulateStep(Dt);
            Physics2D.Simulate(Dt);
        }
        Assert.IsFalse(player.IsMoving, "Player must stop cleanly at bottom of 1-tile corridor.");
        Vector2 settledBottom = playerRb.position;
        for (int i = 0; i < 15; i++)
        {
            player.SimulateStep(Dt);
            Physics2D.Simulate(Dt);
            Assert.LessOrEqual(Vector2.Distance(settledBottom, playerRb.position), 0.001f,
                "1x1 player resting in a 1-tile corridor must not jitter/oscillate.");
        }

        // 2. Slide UP to top-left corner (1,5) — must stop cleanly without tunneling through top wall or staying KineticRam
        player.QueueDirection(Vector2.up);
        for (int i = 0; i < 30; i++)
        {
            player.SimulateStep(Dt);
            Physics2D.Simulate(Dt);
        }
        Assert.IsFalse(player.IsMoving, "Player must stop cleanly at top-left corner instead of tunneling/oscillating.");
        Assert.AreEqual(CellCenter(1, 5).x, playerRb.position.x, 0.02f);
        Assert.AreEqual(CellCenter(1, 5).y, playerRb.position.y, 0.02f);
        Vector2 settledTopLeft = playerRb.position;
        for (int i = 0; i < 15; i++)
        {
            player.SimulateStep(Dt);
            Physics2D.Simulate(Dt);
            Assert.LessOrEqual(Vector2.Distance(settledTopLeft, playerRb.position), 0.001f,
                "1x1 player resting at top-left corner must not oscillate.");
        }

        // 3. Slide RIGHT to top-right dead-end (5,5) and idle — must not oscillate at corner either
        player.QueueDirection(Vector2.right);
        for (int i = 0; i < 30; i++)
        {
            player.SimulateStep(Dt);
            Physics2D.Simulate(Dt);
        }
        Assert.IsFalse(player.IsMoving);
        Assert.AreEqual(CellCenter(5, 5).x, playerRb.position.x, 0.02f);
        Assert.AreEqual(CellCenter(5, 5).y, playerRb.position.y, 0.02f);
        Vector2 settledTopRight = playerRb.position;
        for (int i = 0; i < 15; i++)
        {
            player.SimulateStep(Dt);
            Physics2D.Simulate(Dt);
            Assert.LessOrEqual(Vector2.Distance(settledTopRight, playerRb.position), 0.001f,
                "1x1 player resting at top-right corner must not oscillate.");
        }
    }

    private void BuildWallBoxArena(int width, int height)
    {
        int wallLayer = LayerMask.NameToLayer("Wall");
        Assert.GreaterOrEqual(wallLayer, 0);

        var tempTile = ScriptableObject.CreateInstance<Tile>();
        tempTile.colliderType = Tile.ColliderType.Grid;
        tempAssets.Add(tempTile);

        var gridGo = Track(new GameObject("PhaseATestGrid"));
        gridGo.transform.position = ArenaOrigin;
        var grid = gridGo.AddComponent<Grid>();
        grid.cellSize = new Vector3(1f, 1f, 0f);

        var wallGo = new GameObject("WallTilemap");
        wallGo.layer = wallLayer;
        wallGo.transform.SetParent(gridGo.transform, false);

        var tm = wallGo.AddComponent<Tilemap>();
        wallGo.AddComponent<TilemapRenderer>();
        var tmCol = wallGo.AddComponent<TilemapCollider2D>();
        tmCol.compositeOperation = Collider2D.CompositeOperation.Merge;

        var rb = wallGo.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Static;
        var composite = wallGo.AddComponent<CompositeCollider2D>();
        composite.geometryType = CompositeCollider2D.GeometryType.Polygons;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                if (x == 0 || y == 0 || x == width - 1 || y == height - 1)
                    tm.SetTile(new Vector3Int(x, y, 0), tempTile);
            }
        }

        tm.RefreshAllTiles();
        tmCol.ProcessTilemapChanges();
        composite.GenerateGeometry();
        Physics2D.SyncTransforms();
    }

    private PlayerMovement CreateTestPlayer(Vector2 startPos, float speed)
    {
        var go = Track(new GameObject("PhaseATestPlayer"));
        go.transform.position = startPos;

        var rb = go.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0f;
        rb.freezeRotation = true;

        var col = go.AddComponent<BoxCollider2D>();
        col.size = new Vector2(0.90f, 0.90f);
        col.isTrigger = false;

        var pm = go.AddComponent<PlayerMovement>();
        var so = new SerializedObject(pm);
        so.FindProperty("moveSpeed").floatValue = speed;
        so.FindProperty("wallLayers").intValue = LayerMask.GetMask("Wall");
        so.FindProperty("turnClearance").floatValue = 0.35f;
        so.FindProperty("moveWithHeldDirection").boolValue = false;
        so.FindProperty("bufferTurnsUntilStop").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();

        pm.EnsureInitialized();
        pm.TeleportTo(startPos);
        Physics2D.SyncTransforms();
        return pm;
    }
}
