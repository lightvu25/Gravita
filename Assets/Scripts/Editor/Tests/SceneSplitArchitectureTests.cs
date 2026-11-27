using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using GoogleMobileAds.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>
/// Automated EditMode architecture, boot-telemetry, Domain-Reload-Disabled simulation,
/// legacy wrapper reference audit, and post-Phase-5 scene ownership verification tests
/// covering <c>TEST-01C</c>, <c>TEST-16B</c>, <c>TASK-17</c>, and <c>TASK-18</c>.
/// </summary>
public class SceneSplitArchitectureTests : EconomyTestHarnessBase
{
    private static readonly Regex BlockCommentRegex = new Regex(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex LineCommentRegex = new Regex(@"//.*?$", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex LegacyWrapperUsageRegex = new Regex(
        @"\b(GameSession|GameDataManager|GameManager)\b",
        RegexOptions.Compiled);

    private static void ResetEntireAppDomainStatics()
    {
        Time.timeScale = 1f;
        PersistentRoot.ResetStaticState();
        SoundManager.ResetStaticState();
        MusicManager.ResetStaticState();
        GameInput.ResetStaticState();
        RewardService.ResetStaticState();
        EconomyManager.ResetStaticState();
        ProgressionManager.ResetStaticState();
        CosmeticService.ResetStaticState();
        IAPManager.ResetStaticState();
        ShopManager.ResetStaticState();
        AnalyticsService.ResetStaticState();
        GoogleMobileAdsConsentController.ResetStaticState();
        GoogleMobileAdsController.ResetStaticState();
        GoogleMobileAdsRewardedService.ResetStaticState();
        GoogleMobileAdsInterstitialService.ResetStaticState();
        AdRewardService.ResetStaticState();
        CoinBonusService.ResetStaticState();
        BlindBoxService.ResetStaticState();
        AnalyticsEventObserver.ResetStaticState();

        FirebaseService.ResetStaticState();
        PlayGamesService.ResetStaticState();
        ProfileCloudSyncService.ResetStaticState();

        SceneLoader.ResetStaticState();
        GameplaySessionContext.ResetStaticState();
        ScreenTransition.ResetStaticState();
        BootMetricsRecorder.ResetStaticState();
        ObjectPoolManager.ResetStaticState();
        MissionService.ResetStaticState();
        AchievementService.ResetStaticState();
        EventService.ResetStaticState();
        CampaignEconomyService.ResetStaticState();
        AdPolicyCoordinator.ResetStaticState();
        PlayGamesConfig.SetActiveConfig(null);

        typeof(LevelEvents).GetMethod("ResetStaticState", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);
        typeof(LevelFlowController).GetMethod("ResetStaticState", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);
        typeof(MazeRunnerService).GetMethod("ResetStaticState", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);

#pragma warning disable CS0618
        GameSession.ResetStaticState();
        GameDataManager.ResetStaticState();
        GameManager.ResetStaticState();
#pragma warning restore CS0618
    }

    [SetUp]
    public override void BaseSetUp()
    {
        base.BaseSetUp();
        ResetEntireAppDomainStatics();
    }

    [TearDown]
    public override void BaseTearDown()
    {
        ResetEntireAppDomainStatics();
        base.BaseTearDown();
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-01C: BootMetricsRecorder Milestones & Subsystem Reset
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Test01C_BootMetricsRecorder_RecordsMilestonesOnce_CapturesMemory_AndResetsOnSubsystemRegistration()
    {
        Assert.IsTrue(BootMetricsRecorder.HasMilestone(BootMetricsRecorder.M0_SubsystemRegistration));
        Assert.IsFalse(BootMetricsRecorder.HasMilestone(BootMetricsRecorder.M1_LoadingFirstFrame));

        Assert.IsTrue(BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.M1_LoadingFirstFrame));
        Assert.IsFalse(BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.M1_LoadingFirstFrame), "Duplicate milestone recording in same session must be ignored.");

        Assert.IsTrue(BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.M2_BootstrapPersistentRootInitialized, 12.34));
        Assert.IsTrue(BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.M3_MainMenuInteractive));
        Assert.IsTrue(BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.SDK_Firebase_Ready, 4.5, "Ready"));
        Assert.IsTrue(BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.SDK_GPGS_AuthResolved, 6.2, "Authenticated"));
        Assert.IsTrue(BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.SDK_CloudSync_InitialReconcile, 9.1, "Merged"));
        Assert.IsTrue(BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.SDK_UMP_ConsentReady, 2.0, "Obtained"));
        Assert.IsTrue(BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.SDK_MobileAds_Initialized, 3.0, "MobileAds"));
        Assert.IsTrue(BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.SDK_IAP_Initialized, 5.0, "MockIAPService"));

        Assert.IsTrue(BootMetricsRecorder.TryGetMilestone(BootMetricsRecorder.M2_BootstrapPersistentRootInitialized, out var m2));
        Assert.AreEqual(12.34, m2.CallbackDurationMs, 0.001);
        Assert.GreaterOrEqual(m2.TotalAllocatedBytes, 0);
        Assert.GreaterOrEqual(m2.TotalReservedBytes, 0);
        Assert.GreaterOrEqual(m2.MonoUsedBytes, 0);
        Assert.GreaterOrEqual(m2.TextureBytes, 0);

        BootMetricsRecorder.ResetStaticState();
        Assert.IsTrue(BootMetricsRecorder.HasMilestone(BootMetricsRecorder.M0_SubsystemRegistration));
        Assert.IsFalse(BootMetricsRecorder.HasMilestone(BootMetricsRecorder.M1_LoadingFirstFrame));
        Assert.IsFalse(BootMetricsRecorder.HasMilestone(BootMetricsRecorder.SDK_Firebase_Ready));
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-16B: Consecutive Sessions With Domain Reload Disabled
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Test16B_DomainReloadDisabled_ThreeConsecutiveSessions_ResetAllPersistentCloudAndStaticServicesCleanly()
    {
        GameObject prefab = PersistentRootPrefabBuilder.EnsurePrefabExists();
        Assert.IsNotNull(prefab);

        for (int session = 1; session <= 3; session++)
        {
            ResetEntireAppDomainStatics();

            // Simulate leftover aborted transition suppression / dirty FSM state right before session starts?
            // No — immediately after SubsystemRegistration everything must start pristine:
            Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State, $"Session {session}: SceneLoader.State must reset to Idle.");
            Assert.IsFalse(GameplaySessionContext.IsStartupSuppressedByAbortedTransition, $"Session {session}: startup suppression must be cleared.");
            Assert.IsNull(PersistentRoot.Instance);
            Assert.IsNull(FirebaseService.Instance);
            Assert.IsNull(PlayGamesService.Instance);
            Assert.IsNull(ProfileCloudSyncService.Instance);

            // Spawn PersistentRoot from disk prefab + initialize Pass 1 & 2.
            GameObject rootInstance = UnityEngine.Object.Instantiate(prefab);
            rootInstance.name = $"PersistentRoot_Session_{session}";
            PersistentRoot root = rootInstance.GetComponent<PersistentRoot>();
            Assert.IsNotNull(root);
            InvokeLifecycleIfPresent(root, "Awake");

            // Simulate standalone Cloud DDOL spawners outside PersistentRoot.
            GameObject fbGo = new GameObject($"FirebaseService_Session_{session}");
            FirebaseService fb = fbGo.AddComponent<FirebaseService>();
            InvokeLifecycleIfPresent(fb, "Awake");

            GameObject pgGo = new GameObject($"PlayGamesService_Session_{session}");
            PlayGamesService pg = pgGo.AddComponent<PlayGamesService>();
            InvokeLifecycleIfPresent(pg, "Awake");

            GameObject syncGo = new GameObject($"ProfileCloudSyncService_Session_{session}");
            ProfileCloudSyncService sync = syncGo.AddComponent<ProfileCloudSyncService>();
            InvokeLifecycleIfPresent(sync, "Awake");

            try
            {
                Assert.AreSame(root, PersistentRoot.Instance);
                Assert.AreSame(fb, FirebaseService.Instance);
                Assert.AreSame(pg, PlayGamesService.Instance);
                Assert.AreSame(sync, ProfileCloudSyncService.Instance);

                Assert.IsNotNull(SoundManager.Instance);
                Assert.IsNotNull(MusicManager.Instance);
                Assert.IsNotNull(GameInput.Instance);
                Assert.IsNotNull(RewardService.Instance);
                Assert.IsNotNull(EconomyManager.Instance);
                Assert.IsNotNull(ProgressionManager.Instance);
                Assert.IsNotNull(CosmeticService.Instance);
                Assert.IsNotNull(IAPManager.Instance);
                Assert.IsNotNull(ShopManager.Instance);
                Assert.IsNotNull(AnalyticsService.Instance);
                Assert.IsNotNull(GoogleMobileAdsConsentController.Instance);
                Assert.IsNotNull(GoogleMobileAdsController.Instance);
                Assert.IsNotNull(GoogleMobileAdsRewardedService.Instance);
                Assert.IsNotNull(GoogleMobileAdsInterstitialService.Instance);
                Assert.IsNotNull(AdRewardService.Instance);
                Assert.IsNotNull(CoinBonusService.Instance);
                Assert.IsNotNull(BlindBoxService.Instance);
                Assert.IsNotNull(AnalyticsEventObserver.Instance);

                Assert.IsTrue(MusicManager.Instance.IsSubscribed);
                Assert.IsTrue(ShopManager.Instance.IsSubscribed);
                Assert.IsTrue(GoogleMobileAdsRewardedService.Instance.IsSubscribed);
                Assert.IsTrue(GoogleMobileAdsInterstitialService.Instance.IsSubscribed);
                Assert.IsTrue(AnalyticsEventObserver.Instance.IsSubscribed);
                Assert.IsTrue(BootMetricsRecorder.HasMilestone(BootMetricsRecorder.M2_BootstrapPersistentRootInitialized));

                // Pollute state inside session before Stop -> next SubsystemRegistration must clear it.
                GameplaySessionContext.SuppressGameplayStartupForAbortedTransition();
                Assert.IsTrue(GameplaySessionContext.IsStartupSuppressedByAbortedTransition);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncGo);
                UnityEngine.Object.DestroyImmediate(pgGo);
                UnityEngine.Object.DestroyImmediate(fbGo);
                UnityEngine.Object.DestroyImmediate(rootInstance);
            }
        }
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-18 Pre-Check: Zero Active Runtime Code Refs to Obsolete Wrappers
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Task18_StaticReferenceAudit_ZeroActiveRuntimeCallsToObsoleteWrappers()
    {
        string scriptsRoot = Path.GetFullPath("Assets/Scripts");
        string editorRoot = Path.GetFullPath("Assets/Scripts/Editor") + Path.DirectorySeparatorChar;
        var stubFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.GetFullPath("Assets/Scripts/Core/GameSession.cs"),
            Path.GetFullPath("Assets/Scripts/Core/GameDataManager.cs"),
            Path.GetFullPath("Assets/Scripts/Core/GameManager.cs")
        };

        var violations = new List<string>();
        string[] csFiles = Directory.GetFiles(scriptsRoot, "*.cs", SearchOption.AllDirectories);
        foreach (string file in csFiles)
        {
            string fullPath = Path.GetFullPath(file);
            if (fullPath.StartsWith(editorRoot, StringComparison.OrdinalIgnoreCase) || stubFiles.Contains(fullPath))
                continue;

            string raw = File.ReadAllText(fullPath);
            string stripped = BlockCommentRegex.Replace(raw, string.Empty);
            stripped = LineCommentRegex.Replace(stripped, string.Empty);

            if (LegacyWrapperUsageRegex.IsMatch(stripped))
                violations.Add(fullPath);
        }

        Assert.AreEqual(0, violations.Count,
            "Active runtime C# scripts must not reference GameSession/GameDataManager/GameManager:\n" + string.Join("\n", violations));
    }

    // ─────────────────────────────────────────────────────────────
    //  Post-Phase-5 Automated Scene & BuildSettings Structural Gate
    // ─────────────────────────────────────────────────────────────

    [Test, Explicit("Run after Project Owner completes Phase 4-5 Unity Editor tasks TASK-13..16")]
    public void PostPhase5_VerifyBuildSettings_SceneOwnershipMatrix_UIManagerMappings_AndOldMainRetention()
    {
        const string oldMainPath = "Assets/Scenes/Old/OldMain.unity";
        Assert.IsTrue(File.Exists(oldMainPath), "DECISION-07=B requires permanently retaining Assets/Scenes/Old/OldMain.unity.");

        string[] expectedBuildPaths =
        {
            "Assets/Scenes/Loading.unity",
            "Assets/Scenes/Bootstrap.unity",
            "Assets/Scenes/MainMenu.unity",
            "Assets/Scenes/Gameplay.unity"
        };

        EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
        var enabledPaths = new List<string>();
        foreach (EditorBuildSettingsScene s in scenes)
        {
            if (s != null && s.enabled)
                enabledPaths.Add(s.path);
        }

        CollectionAssert.AreEqual(expectedBuildPaths, enabledPaths,
            "EditorBuildSettings enabled scenes must match [0:Loading, 1:Bootstrap, 2:MainMenu, 3:Gameplay] with OldMain excluded.");

        SceneSetup[] originalSetup = EditorSceneManager.GetSceneManagerSetup();
        try
        {
            // 1. Audit OldMain.unity for 0 Missing Scripts
            Scene oldMain = EditorSceneManager.OpenScene(oldMainPath, OpenSceneMode.Single);
            AssertZeroMissingScripts(oldMain);

            // 2. Audit Loading.unity (Index 0)
            Scene loading = EditorSceneManager.OpenScene(expectedBuildPaths[0], OpenSceneMode.Single);
            AssertZeroMissingScripts(loading);
            AssertZeroComponentsInScene<PersistentRoot>(loading);
            AssertZeroComponentsInScene<FirebaseService>(loading);
            AssertZeroComponentsInScene<PlayGamesService>(loading);
            AssertZeroComponentsInScene<ProfileCloudSyncService>(loading);
            LoadingScreen loadingScreen = FindSingleInScene<LoadingScreen>(loading);
            AssertSerializedRefNotNull(loadingScreen, "loadingAnimator");

            // 3. Audit Bootstrap.unity (Index 1)
            Scene bootstrap = EditorSceneManager.OpenScene(expectedBuildPaths[1], OpenSceneMode.Single);
            AssertZeroMissingScripts(bootstrap);
            PersistentRoot bootRoot = FindSingleInScene<PersistentRoot>(bootstrap);
            Assert.IsTrue(bootRoot.gameObject.activeSelf);
            Assert.IsNotNull(bootRoot.AudioSystemsContainer);
            Assert.IsNotNull(bootRoot.InputContainer);
            Assert.IsNotNull(bootRoot.CoreServicesContainer);
            Assert.IsNotNull(bootRoot.AdsAndAnalyticsContainer);
            Assert.IsFalse(bootRoot.AudioSystemsContainer.activeSelf);
            Assert.IsFalse(bootRoot.InputContainer.activeSelf);
            Assert.IsFalse(bootRoot.CoreServicesContainer.activeSelf);
            Assert.IsFalse(bootRoot.AdsAndAnalyticsContainer.activeSelf);
            Assert.IsNotNull(FindSingleInScene<EventSystem>(bootstrap), "DECISION-01=A requires EventSystem in Bootstrap.unity.");
            BootstrapUI bootstrapUi = FindSingleInScene<BootstrapUI>(bootstrap);
            var bootstrapSo = new SerializedObject(bootstrapUi);
            Assert.AreEqual(SceneNames.MainMenu, bootstrapSo.FindProperty("nextSceneName").stringValue);
            AssertZeroComponentsInScene<CutsceneManager>(bootstrap);
            AssertZeroComponentsInScene<LevelFlowController>(bootstrap);

            // 4. Audit MainMenu.unity (Index 2)
            Scene mainMenu = EditorSceneManager.OpenScene(expectedBuildPaths[2], OpenSceneMode.Single);
            AssertZeroMissingScripts(mainMenu);
            AssertZeroComponentsInScene<PersistentRoot>(mainMenu);
            AssertZeroComponentsInScene<SoundManager>(mainMenu);
            AssertZeroComponentsInScene<MusicManager>(mainMenu);
            AssertZeroComponentsInScene<GameInput>(mainMenu);
            AssertZeroComponentsInScene<LevelFlowController>(mainMenu);
            AssertZeroComponentsInScene<MazeRunnerService>(mainMenu);
            AssertZeroComponentsInScene<ObjectPoolManager>(mainMenu);
            AssertZeroComponentsInScene<PauseMenuUI>(mainMenu);
            AssertZeroComponentsInScene<ResultPanelUI>(mainMenu);
            Assert.IsNotNull(FindSingleInScene<BlindBoxUI>(mainMenu), "Menu-only BlindBoxUI must remain in MainMenu.unity.");

            UIManager menuUiManager = FindSingleInScene<UIManager>(mainMenu);
            Assert.IsNotNull(menuUiManager.GlitchBackdrop);
            AssertMenuUIManagerMappings(menuUiManager);

            // 5. Audit Gameplay.unity (Index 3)
            Scene gameplay = EditorSceneManager.OpenScene(expectedBuildPaths[3], OpenSceneMode.Single);
            AssertZeroMissingScripts(gameplay);
            AssertZeroComponentsInScene<PersistentRoot>(gameplay);
            AssertZeroComponentsInScene<SoundManager>(gameplay);
            AssertZeroComponentsInScene<MusicManager>(gameplay);
            AssertZeroComponentsInScene<GameInput>(gameplay);
            AssertZeroComponentsInScene<BlindBoxUI>(gameplay);
#pragma warning disable CS0618
            AssertZeroComponentsInScene<GameSession>(gameplay);
            AssertZeroComponentsInScene<GameDataManager>(gameplay);
            AssertZeroComponentsInScene<GameManager>(gameplay);
#pragma warning restore CS0618

            LevelLoader loader = FindSingleInScene<LevelLoader>(gameplay);
            AssertSerializedRefNotNull(loader, "tilemapMerger");
            PlayerSquashStretch squash = FindSingleInScene<PlayerSquashStretch>(gameplay);
            AssertSerializedRefNotNull(squash, "flowController");
            PauseMenuUI pauseUi = FindSingleInScene<PauseMenuUI>(gameplay);
            AssertSerializedRefNotNull(pauseUi, "flowController");
            ResultPanelUI resultUi = FindSingleInScene<ResultPanelUI>(gameplay);
            AssertSerializedRefNotNull(resultUi, "flowController");
            RewardOverlayUI rewardUi = FindSingleInScene<RewardOverlayUI>(gameplay);
            AssertSerializedRefNotNull(rewardUi, "flowController");

            UIManager gameplayUiManager = FindSingleInScene<UIManager>(gameplay);
            Assert.IsNotNull(gameplayUiManager.GlitchBackdrop);
            AssertGameplayUIManagerMappings(gameplayUiManager);
        }
        finally
        {
            if (originalSetup != null && originalSetup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(originalSetup);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }

    private static void AssertZeroMissingScripts(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                Assert.AreEqual(0, missing, $"Scene '{scene.path}' GameObject '{t.name}' has {missing} missing script(s).");
            }
        }
    }

    private static T FindSingleInScene<T>(Scene scene) where T : Component
    {
        var matches = new List<T>();
        foreach (GameObject root in scene.GetRootGameObjects())
            matches.AddRange(root.GetComponentsInChildren<T>(true));

        Assert.AreEqual(1, matches.Count, $"Expected 1 {typeof(T).Name} in '{scene.name}', found {matches.Count}.");
        return matches[0];
    }

    private static void AssertZeroComponentsInScene<T>(Scene scene) where T : Component
    {
        var matches = new List<T>();
        foreach (GameObject root in scene.GetRootGameObjects())
            matches.AddRange(root.GetComponentsInChildren<T>(true));

        Assert.AreEqual(0, matches.Count, $"Expected 0 {typeof(T).Name} components in '{scene.name}', found {matches.Count}.");
    }

    private static void AssertSerializedRefNotNull(UnityEngine.Object target, string propertyName)
    {
        var so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(propertyName);
        Assert.IsNotNull(prop, $"Expected serialized field '{propertyName}' on {target.GetType().Name}.");
        Assert.IsNotNull(prop.objectReferenceValue, $"Expected '{target.GetType().Name}.{propertyName}' to be assigned in scene.");
    }

    private static void AssertMenuUIManagerMappings(UIManager uiManager)
    {
        var expectedTypes = new HashSet<UIPanelType>
        {
            UIPanelType.MainMenu, UIPanelType.Map, UIPanelType.Event, UIPanelType.Shop,
            UIPanelType.Powerups, UIPanelType.Mission, UIPanelType.Setting, UIPanelType.Login,
            UIPanelType.CoinBonus, UIPanelType.Runner, UIPanelType.Multiplayer, UIPanelType.BlindBox,
            UIPanelType.Achievement, UIPanelType.EventDetail
        };
        AssertExactMappings(uiManager, expectedTypes);
    }

    private static void AssertGameplayUIManagerMappings(UIManager uiManager)
    {
        var expectedTypes = new HashSet<UIPanelType>
        {
            UIPanelType.GameplayHUD, UIPanelType.Pause, UIPanelType.Result,
            UIPanelType.Revive, UIPanelType.CoinBonus
        };
        AssertExactMappings(uiManager, expectedTypes);
    }

    private static void AssertExactMappings(UIManager uiManager, HashSet<UIPanelType> expectedTypes)
    {
        var field = typeof(UIManager).GetField("panelMappings", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field);
        var mappings = field.GetValue(uiManager) as List<UIManager.UIPanelMapping>;
        Assert.IsNotNull(mappings);
        Assert.AreEqual(expectedTypes.Count, mappings.Count, $"Unexpected UIManager panelMappings count on '{uiManager.gameObject.scene.name}'.");

        var seen = new HashSet<UIPanelType>();
        foreach (UIManager.UIPanelMapping mapping in mappings)
        {
            Assert.IsNotNull(mapping);
            Assert.IsNotNull(mapping.panelObject, $"UIManager mapping '{mapping.panelType}' has null panelObject.");
            Assert.IsTrue(expectedTypes.Contains(mapping.panelType), $"Unexpected mapping '{mapping.panelType}' in '{uiManager.gameObject.scene.name}'.");
            Assert.IsTrue(seen.Add(mapping.panelType), $"Duplicate mapping '{mapping.panelType}' in '{uiManager.gameObject.scene.name}'.");
        }
    }
}
