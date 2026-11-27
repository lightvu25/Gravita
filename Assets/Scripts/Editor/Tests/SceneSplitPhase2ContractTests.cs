using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Firebase.Analytics;
using GoogleMobileAds.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Phase 2 EditMode contract tests covering TASK-05 through TASK-08:
///   - TASK-05: Neutralized legacy wrappers & SaveManager without GameSession split-brain
///   - TEST-12A: PersistentRoot 18-service 6-callback lifecycle, reactivation, & duplicate suppression
///   - TEST-12B: Acyclic IAPManager -> ShopManager initialization & pending order replay
///   - TEST-12C: Standalone Cloud DDOL disjoint ownership (DECISION-06=B), bidirectional Analytics handshake, & post-merge reloads
///   - TEST-13: AnalyticsEventObserver & GoogleMobileAdsInterstitialService across sequential LevelFlowController sessions
/// </summary>
public class SceneSplitPhase2ContractTests : EconomyTestHarnessBase
{
    private sealed class FakePlayGamesBackend : IPlayGamesBackend
    {
        public bool IsSupported => true;
        public bool IsAuthenticated { get; set; }
        public string UserId { get; set; } = "gpgs_user_01";
        public string DisplayName => "Agent";
        public readonly Dictionary<string, string> SavedSlots = new Dictionary<string, string>();

        public void Initialize() { }

        public Task<bool> AuthenticateAsync(bool interactive)
        {
            IsAuthenticated = true;
            return Task.FromResult(true);
        }

        public Task<string> ReadSavedGameJsonAsync(string slotName)
        {
            SavedSlots.TryGetValue(slotName, out string json);
            return Task.FromResult(json);
        }

        public Task<bool> WriteSavedGameJsonAsync(string slotName, string json)
        {
            SavedSlots[slotName] = json;
            return Task.FromResult(true);
        }

        public Task<bool> UnlockAchievementAsync(string gpgsAchievementId) => Task.FromResult(true);
        public Task<bool> ReportScoreAsync(string gpgsLeaderboardId, long score) => Task.FromResult(true);
        public Task<IReadOnlyList<PlayGamesLeaderboardEntry>> LoadLeaderboardEntriesAsync(string gpgsLeaderboardId, int maxCount = 20)
            => Task.FromResult<IReadOnlyList<PlayGamesLeaderboardEntry>>(Array.Empty<PlayGamesLeaderboardEntry>());
        public void ShowAchievementsUI() { }
        public void ShowLeaderboardsUI(string gpgsLeaderboardId = null) { }
    }

    private sealed class PersistentRootHarness
    {
        public GameObject RootGo;
        public PersistentRoot Root;
        public GameObject AudioContainer;
        public GameObject InputContainer;
        public GameObject CoreContainer;
        public GameObject AdsContainer;

        public SoundManager SoundManager;
        public MusicManager MusicManager;
        public GameInput GameInput;
        public RewardService RewardService;
        public EconomyManager EconomyManager;
        public ProgressionManager ProgressionManager;
        public CosmeticService CosmeticService;
        public IAPManager IAPManager;
        public MockIAPService MockIap;
        public ShopManager ShopManager;
        public AnalyticsService AnalyticsService;
        public GoogleMobileAdsConsentController ConsentController;
        public GoogleMobileAdsController AdsController;
        public GoogleMobileAdsRewardedService RewardedService;
        public GoogleMobileAdsInterstitialService InterstitialService;
        public AdRewardService AdRewardService;
        public CoinBonusService CoinBonusService;
        public BlindBoxService BlindBoxService;
        public AnalyticsEventObserver AnalyticsObserver;

        public IPersistentManagedService[] All18Services => new IPersistentManagedService[]
        {
            SoundManager, MusicManager, GameInput,
            RewardService, EconomyManager, ProgressionManager, CosmeticService,
            IAPManager, ShopManager, AnalyticsService, ConsentController, AdsController,
            RewardedService, InterstitialService, AdRewardService,
            CoinBonusService, BlindBoxService, AnalyticsObserver
        };
    }

    [SetUp]
    public override void BaseSetUp()
    {
        base.BaseSetUp();
        ResetAllPhase2Statics();
    }

    [TearDown]
    public override void BaseTearDown()
    {
        base.BaseTearDown();
        ResetAllPhase2Statics();
    }

    private static void ResetAllPhase2Statics()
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
        typeof(LevelEvents).GetMethod("ResetStaticState", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, null);
        MissionService.ResetStaticState();
        AchievementService.ResetStaticState();
        EventService.ResetStaticState();
        AdPolicyCoordinator.ResetStaticState();
        PlayGamesConfig.SetActiveConfig(null);
#pragma warning disable CS0618
        GameSession.ResetStaticState();
        GameDataManager.ResetStaticState();
        GameManager.ResetStaticState();
#pragma warning restore CS0618
    }

    private PersistentRootHarness BuildPersistentRootHierarchy(string name, bool autoInitMockIap = true)
    {
        var h = new PersistentRootHarness();
        h.RootGo = CreateTestGameObject(name);
        h.Root = h.RootGo.AddComponent<PersistentRoot>();

        h.AudioContainer = CreateInactiveChild(h.RootGo.transform, "AudioSystems");
        h.InputContainer = CreateInactiveChild(h.RootGo.transform, "Input");
        h.CoreContainer = CreateInactiveChild(h.RootGo.transform, "CoreServices");
        h.AdsContainer = CreateInactiveChild(h.RootGo.transform, "AdsAndAnalytics");

        h.SoundManager = h.AudioContainer.AddComponent<SoundManager>();
        h.MusicManager = h.AudioContainer.AddComponent<MusicManager>();
        h.GameInput = h.InputContainer.AddComponent<GameInput>();

        h.RewardService = h.CoreContainer.AddComponent<RewardService>();
        h.EconomyManager = h.CoreContainer.AddComponent<EconomyManager>();
        h.ProgressionManager = h.CoreContainer.AddComponent<ProgressionManager>();
        h.CosmeticService = h.CoreContainer.AddComponent<CosmeticService>();
        h.MockIap = h.CoreContainer.AddComponent<MockIAPService>();
        h.MockIap.SetAutoInitialize(autoInitMockIap);
        h.IAPManager = h.CoreContainer.AddComponent<IAPManager>();
        h.ShopManager = h.CoreContainer.AddComponent<ShopManager>();
        h.CoinBonusService = h.CoreContainer.AddComponent<CoinBonusService>();
        h.BlindBoxService = h.CoreContainer.AddComponent<BlindBoxService>();

        h.AnalyticsService = h.AdsContainer.AddComponent<AnalyticsService>();
        h.ConsentController = h.AdsContainer.AddComponent<GoogleMobileAdsConsentController>();
        h.AdsController = h.AdsContainer.AddComponent<GoogleMobileAdsController>();
        h.RewardedService = h.AdsContainer.AddComponent<GoogleMobileAdsRewardedService>();
        h.InterstitialService = h.AdsContainer.AddComponent<GoogleMobileAdsInterstitialService>();
        h.AdRewardService = h.AdsContainer.AddComponent<AdRewardService>();
        h.AnalyticsObserver = h.AdsContainer.AddComponent<AnalyticsEventObserver>();

        return h;
    }

    private static GameObject CreateInactiveChild(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        go.transform.SetParent(parent, false);
        return go;
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-05: Neutralized Wrappers & SaveManager Decoupling
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Task05_LegacyWrappersAreObsoleteInertStubs_AndSaveManagerIgnoresGameSession()
    {
#pragma warning disable CS0618
        Assert.IsTrue(typeof(GameSession).IsDefined(typeof(ObsoleteAttribute), false));
        Assert.IsTrue(typeof(GameDataManager).IsDefined(typeof(ObsoleteAttribute), false));
        Assert.IsTrue(typeof(GameManager).IsDefined(typeof(ObsoleteAttribute), false));

        string[] forbiddenCallbacks = { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "Update" };
        Type[] stubTypes = { typeof(GameSession), typeof(GameDataManager), typeof(GameManager) };
        foreach (Type stubType in stubTypes)
        {
            foreach (string callback in forbiddenCallbacks)
            {
                MethodInfo method = stubType.GetMethod(
                    callback,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                Assert.IsNull(method, $"{stubType.Name} must be inert without {callback}().");
            }
        }

        // Seed stale GameSession.currentProfile and verify SaveManager & EconomyManager ignore it.
        var sessionGo = CreateTestGameObject("LegacySessionStub");
        GameSession staleSession = sessionGo.AddComponent<GameSession>();
        typeof(GameSession).GetProperty("Instance").SetValue(null, staleSession);
        staleSession.currentProfile = new ProfileData { coins = 99999 };
#pragma warning restore CS0618

        ProfileData realProfile = SaveManager.loadProfile();
        realProfile.coins = 125;
        Assert.IsTrue(SaveManager.TrySaveProfile(realProfile));

        var economy = SpawnSingleton<EconomyManager>("Economy");
        Assert.AreEqual(125, economy.Coins, "EconomyManager & SaveManager must read canonical profile, never stale GameSession.");
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-12A: 18 Services, 6-Callback Contract, Reactivation, Duplicate Suppression
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Test12A_PersistentRoot_InitializesAll18Services_Preserves1xListeners_AndSuppressesDuplicates()
    {
        PersistentRootHarness live = BuildPersistentRootHierarchy("PersistentRoot_Live", autoInitMockIap: true);

        // Verify zero Cloud components are hosted on PersistentRoot.
        Assert.IsNull(live.RootGo.GetComponentInChildren<FirebaseService>(true));
        Assert.IsNull(live.RootGo.GetComponentInChildren<PlayGamesService>(true));
        Assert.IsNull(live.RootGo.GetComponentInChildren<ProfileCloudSyncService>(true));

        // Verify pre-Awake OnEnable() & child Awake() under PersistentRoot cause ZERO side effects or LoadAd calls.
        GoogleMobileAdsController.SetSdkInitializedForTesting(true);
        foreach (IPersistentManagedService svc in live.All18Services)
        {
            InvokeLifecycleIfPresent(svc, "Awake");
            InvokeLifecycleIfPresent(svc, "OnEnable");
            Assert.IsFalse(svc.IsInitialized);
        }

        Assert.IsNull(SoundManager.Instance);
        Assert.IsNull(MusicManager.Instance);
        Assert.IsNull(EconomyManager.Instance);
        Assert.AreEqual(0, live.AdsController.SdkInitializeCallCount);
        Assert.AreEqual(0, live.RewardedService.LoadAdCallCount);
        Assert.AreEqual(0, live.InterstitialService.LoadAdCallCount);
        Assert.IsFalse(live.MusicManager.IsSubscribed);
        Assert.IsFalse(live.GameInput.IsSubscribed);
        Assert.IsFalse(live.ShopManager.IsSubscribed);
        Assert.IsFalse(live.AnalyticsObserver.IsSubscribed);
        Assert.IsFalse(live.RewardedService.IsSubscribed);
        Assert.IsFalse(live.InterstitialService.IsSubscribed);

        // Authoritative PersistentRoot.Awake() initializes Pass 1 + Pass 2 across Tiers 0..5.
        InvokeLifecycleIfPresent(live.Root, "Awake");
        Assert.IsTrue(live.Root.IsInitialized);

        foreach (IPersistentManagedService svc in live.All18Services)
            Assert.IsTrue(svc.IsInitialized, $"Expected {svc.GetType().Name} to be initialized after PersistentRoot.Awake.");

        Assert.AreSame(live.SoundManager, SoundManager.Instance);
        Assert.AreSame(live.MusicManager, MusicManager.Instance);
        Assert.AreSame(live.GameInput, GameInput.Instance);
        Assert.AreSame(live.RewardService, RewardService.Instance);
        Assert.AreSame(live.EconomyManager, EconomyManager.Instance);
        Assert.AreSame(live.ProgressionManager, ProgressionManager.Instance);
        Assert.AreSame(live.CosmeticService, CosmeticService.Instance);
        Assert.AreSame(live.IAPManager, IAPManager.Instance);
        Assert.AreSame(live.ShopManager, ShopManager.Instance);
        Assert.AreSame(live.AnalyticsService, AnalyticsService.Instance);
        Assert.AreSame(live.ConsentController, GoogleMobileAdsConsentController.Instance);
        Assert.AreSame(live.AdsController, GoogleMobileAdsController.Instance);
        Assert.AreSame(live.RewardedService, GoogleMobileAdsRewardedService.Instance);
        Assert.AreSame(live.InterstitialService, GoogleMobileAdsInterstitialService.Instance);
        Assert.AreSame(live.AdRewardService, AdRewardService.Instance);
        Assert.AreSame(live.CoinBonusService, CoinBonusService.Instance);
        Assert.AreSame(live.BlindBoxService, BlindBoxService.Instance);
        Assert.AreSame(live.AnalyticsObserver, AnalyticsEventObserver.Instance);

        Assert.AreEqual(1, live.AdsController.SdkInitializeCallCount);
        Assert.AreEqual(1, live.RewardedService.LoadAdCallCount);
        Assert.AreEqual(1, live.InterstitialService.LoadAdCallCount);

        Assert.IsTrue(live.MusicManager.IsSubscribed);
        Assert.IsTrue(live.GameInput.IsSubscribed);
        Assert.IsTrue(live.ShopManager.IsSubscribed);
        Assert.IsTrue(live.AnalyticsObserver.IsSubscribed);
        Assert.IsTrue(live.RewardedService.IsSubscribed);
        Assert.IsTrue(live.InterstitialService.IsSubscribed);

        // Reactivation cycle (OnDisable -> OnEnable) detaches and cleanly re-attaches 1x listeners without extra SDK init.
        foreach (IPersistentManagedService svc in live.All18Services)
            InvokeLifecycleIfPresent(svc, "OnDisable");

        Assert.IsFalse(live.MusicManager.IsSubscribed);
        Assert.IsFalse(live.ShopManager.IsSubscribed);
        Assert.IsFalse(live.AnalyticsObserver.IsSubscribed);
        Assert.IsFalse(live.RewardedService.IsSubscribed);
        Assert.IsFalse(live.InterstitialService.IsSubscribed);

        foreach (IPersistentManagedService svc in live.All18Services)
            InvokeLifecycleIfPresent(svc, "OnEnable");

        Assert.AreEqual(1, live.AdsController.SdkInitializeCallCount, "Reactivation must never re-initialize MobileAds SDK.");
        Assert.AreEqual(2, live.RewardedService.LoadAdCallCount, "Reactivation calls EnsureAdPreloadedIfEligible when no ad loaded.");
        Assert.AreEqual(2, live.InterstitialService.LoadAdCallCount);

        var spyProvider = new SpyAnalyticsProvider();
        live.AnalyticsService.SetProvider(spyProvider);
        LevelEvents.RaiseLevelCompleted(null);
        Assert.AreEqual(1, spyProvider.CountEvents(AnalyticsEvents.LevelCompleted), "Listener count must stay 1x after reactivation.");

        // Duplicate PersistentRoot is suppressed before activating containers or running any child callbacks.
        PersistentRootHarness dup = BuildPersistentRootHierarchy("PersistentRoot_Duplicate", autoInitMockIap: true);
        InvokeLifecycleIfPresent(dup.Root, "Awake");

        Assert.IsTrue(dup.RootGo == null, "Duplicate PersistentRoot GameObject must be destroyed immediately.");
        Assert.IsTrue(dup.AudioContainer == null, "Child containers are destroyed together with duplicate root.");
        Assert.IsFalse(dup.SoundManager.IsInitialized);
        Assert.AreEqual(0, dup.AdsController.SdkInitializeCallCount);
        Assert.AreSame(live.Root, PersistentRoot.Instance);
        Assert.AreSame(live.SoundManager, SoundManager.Instance);
        Assert.AreSame(live.EconomyManager, EconomyManager.Instance);
        Assert.AreSame(live.IAPManager, IAPManager.Instance);
        Assert.AreSame(live.ShopManager, ShopManager.Instance);
        Assert.AreSame(live.AnalyticsObserver, AnalyticsEventObserver.Instance);
        Assert.AreEqual(1, live.AdsController.SdkInitializeCallCount);
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-12B: Acyclic IAPManager -> ShopManager & Pending Order Replay
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Test12B_IAPManager_HasZeroShopManagerDependency_AndReplaysPendingOrdersBeforeShopInit()
    {
        // Reflection proof: IAPManager holds zero fields or methods referencing ShopManager.
        foreach (FieldInfo f in typeof(IAPManager).GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            Assert.AreNotEqual(typeof(ShopManager), f.FieldType, $"IAPManager field '{f.Name}' must not reference ShopManager.");
        foreach (MethodInfo m in typeof(IAPManager).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            Assert.AreNotEqual(typeof(ShopManager), m.ReturnType, $"IAPManager method '{m.Name}' must not return ShopManager.");

        var economy = SpawnSingleton<EconomyManager>("Economy");
        var cosmetic = SpawnSingleton<CosmeticService>("Cosmetic");

        ShopItemDefinition removeAds = TrackAsset(ScriptableObject.CreateInstance<ShopItemDefinition>());
        removeAds.Configure(
            "shop_remove_ads", "Remove Ads", "",
            ShopItemCategory.RemoveAds, ShopCostType.RealMoney, 0,
            null, iapProductId: "remove_ads",
            productKind: IAPProductTypeKind.NonConsumable, oneTime: true, removeAds: true);

        ShopItemDefinition starterPack = TrackAsset(ScriptableObject.CreateInstance<ShopItemDefinition>());
        starterPack.Configure(
            "shop_starter", "Starter Pack", "",
            ShopItemCategory.StarterPack, ShopCostType.RealMoney, 0,
            new[]
            {
                new RewardItem(RewardType.Gems, 150),
                new RewardItem(RewardType.Coins, 400),
                new RewardItem(RewardType.Cosmetic, 1, "skin_prism")
            },
            iapProductId: "starter_pack",
            productKind: IAPProductTypeKind.Consumable, oneTime: true);

        ShopDatabase shopDb = TrackAsset(ScriptableObject.CreateInstance<ShopDatabase>());
        shopDb.SetItems(new[] { removeAds, starterPack });

        GameObject iapGo = CreateTestGameObject("IAPManager_Tier3A");
        MockIAPService mockIap = iapGo.AddComponent<MockIAPService>();
        mockIap.SetAutoInitialize(false);
        mockIap.QueuePendingStartupOrder("remove_ads", "tx_replay_noads_01");
        mockIap.QueuePendingStartupOrder("starter_pack", "tx_replay_starter_01");

        IAPManager iap = iapGo.AddComponent<IAPManager>();
        iap.BindCatalog(shopDb);
        iap.SetIAPService(mockIap);

        Assert.IsNull(ShopManager.Instance);
        iap.RegisterSingletonInstance();
        iap.InitializeService();

        Assert.IsTrue(iap.NoAdsPurchased);
        Assert.AreEqual(150, economy.Gems);
        Assert.AreEqual(400, economy.Coins);
        Assert.IsTrue(CosmeticService.IsOwned("skin_prism"));

        // Repeat InitializeService() is a strict no-op.
        mockIap.QueuePendingStartupOrder("starter_pack", "tx_replay_starter_02");
        iap.InitializeService();
        Assert.AreEqual(150, economy.Gems);

        // Tier 3B ShopManager initializes cleanly afterward and reflects already-replayed one-time items.
        GameObject shopGo = CreateTestGameObject("ShopManager_Tier3B");
        ShopManager shop = shopGo.AddComponent<ShopManager>();
        shop.SetDatabase(shopDb);
        shop.RegisterSingletonInstance();
        shop.BindIAPManager(iap);
        shop.InitializeService();

        Assert.IsTrue(shop.HasPurchasedOneTime("shop_starter"));
        Assert.IsTrue(shop.IsSubscribed);
        shop.InitializeService();
        Assert.IsTrue(shop.IsSubscribed);
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-12C: Standalone Cloud DDOL (DECISION-06=B), Handshake, & Post-Merge Reloads
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Test12C_StandaloneCloud_DestroysDuplicates_HandshakesBothOrders_AndReloadsAllMergedServices()
    {
        // 1. Duplicate standalone Cloud singletons destroy duplicate GO without clearing live Instance.
        GameObject fbGo1 = CreateTestGameObject("FirebaseLive");
        FirebaseService fbLive = fbGo1.AddComponent<FirebaseService>();
        InvokeLifecycleIfPresent(fbLive, "Awake");
        GameObject fbGo2 = CreateTestGameObject("FirebaseDup");
        FirebaseService fbDup = fbGo2.AddComponent<FirebaseService>();
        InvokeLifecycleIfPresent(fbDup, "Awake");
        Assert.AreSame(fbLive, FirebaseService.Instance);
        Assert.IsTrue(fbGo2 == null);

        GameObject pgGo1 = CreateTestGameObject("PlayGamesLive");
        PlayGamesService pgLive = pgGo1.AddComponent<PlayGamesService>();
        InvokeLifecycleIfPresent(pgLive, "Awake");
        GameObject pgGo2 = CreateTestGameObject("PlayGamesDup");
        PlayGamesService pgDup = pgGo2.AddComponent<PlayGamesService>();
        InvokeLifecycleIfPresent(pgDup, "Awake");
        Assert.AreSame(pgLive, PlayGamesService.Instance);
        Assert.IsTrue(pgGo2 == null);

        GameObject syncGo1 = CreateTestGameObject("CloudSyncLive");
        ProfileCloudSyncService syncLive = syncGo1.AddComponent<ProfileCloudSyncService>();
        InvokeLifecycleIfPresent(syncLive, "Awake");
        GameObject syncGo2 = CreateTestGameObject("CloudSyncDup");
        ProfileCloudSyncService syncDup = syncGo2.AddComponent<ProfileCloudSyncService>();
        InvokeLifecycleIfPresent(syncDup, "Awake");
        Assert.AreSame(syncLive, ProfileCloudSyncService.Instance);
        Assert.IsTrue(syncGo2 == null);

        var fakePgBackend = new FakePlayGamesBackend { UserId = "gpgs_cloud_99" };
        pgLive.SetBackendForTesting(fakePgBackend);
        Assert.IsTrue(pgLive.SignInAsync(false).GetAwaiter().GetResult().Success);

        // 2A. Order A: Firebase resolves BEFORE AnalyticsService.InitializeService().
        var eventsA = new List<string>();
        var userIdsA = new List<string>();
        AnalyticsService.FirebaseProviderFactoryForTesting = () => new FirebaseAnalyticsProvider(
            logWithParams: (n, _) => eventsA.Add(n),
            logWithoutParams: n => eventsA.Add(n),
            setUserId: uid => userIdsA.Add(uid),
            setCollectionEnabled: _ => { },
            echoToConsoleInEditor: false);

        fbLive.SimulateReadyForTesting();
        Assert.IsTrue(fbLive.IsReady);

        GameObject analyticsGoA = CreateTestGameObject("Analytics_OrderA");
        AnalyticsService analyticsA = analyticsGoA.AddComponent<AnalyticsService>();
        analyticsA.RegisterSingletonInstance();
        analyticsA.InitializeService();

        Assert.IsInstanceOf<FirebaseAnalyticsProvider>(analyticsA.Provider);
        Assert.AreEqual(1, eventsA.FindAll(e => e == "game_session_start").Count);
        Assert.Contains("gpgs_cloud_99", userIdsA);

        // 2B. Order B: AnalyticsService initializes FIRST, then Firebase resolves later.
        AnalyticsService.ResetStaticState();
        UnityEngine.Object.DestroyImmediate(analyticsGoA);
        FirebaseService.ResetStaticState();
        UnityEngine.Object.DestroyImmediate(fbGo1);

        GameObject analyticsGoB = CreateTestGameObject("Analytics_OrderB");
        AnalyticsService analyticsB = analyticsGoB.AddComponent<AnalyticsService>();
        analyticsB.RegisterSingletonInstance();
        analyticsB.InitializeService();
        Assert.IsInstanceOf<MockAnalyticsProvider>(analyticsB.Provider);

        var eventsB = new List<string>();
        var userIdsB = new List<string>();
        var fbProviderB = new FirebaseAnalyticsProvider(
            logWithParams: (n, _) => eventsB.Add(n),
            logWithoutParams: n => eventsB.Add(n),
            setUserId: uid => userIdsB.Add(uid),
            setCollectionEnabled: _ => { },
            echoToConsoleInEditor: false);

        GameObject fbGoB = CreateTestGameObject("Firebase_OrderB");
        FirebaseService fbB = fbGoB.AddComponent<FirebaseService>();
        InvokeLifecycleIfPresent(fbB, "Awake");
        fbB.SimulateReadyForTesting(fbProviderB);

        Assert.IsInstanceOf<FirebaseAnalyticsProvider>(analyticsB.Provider);
        Assert.AreEqual(1, eventsB.FindAll(e => e == "game_session_start").Count);
        Assert.Contains("gpgs_cloud_99", userIdsB);

        // 3. Post-merge reload updates Economy, Progression, Cosmetic, IAP, & Shop immediately.
        var eco = SpawnSingleton<EconomyManager>("Eco");
        var prog = SpawnSingleton<ProgressionManager>("Prog");
        var cos = SpawnSingleton<CosmeticService>("Cos");
        var iap = SpawnSingleton<IAPManager>("IAP");
        var shop = SpawnSingleton<ShopManager>("Shop");

        var remoteProfile = new ProfileData
        {
            coins = 777,
            gems = 25,
            noAdsPurchased = true,
            bestRunnerEndlessRooms = 12
        };
        remoteProfile.ownedCosmeticIds.Add("skin_cobalt");
        remoteProfile.purchasedShopItemIDs.Add("shop_starter");
        remoteProfile.MigrateIfNeeded();
        fakePgBackend.SavedSlots[ProfileCloudSyncService.ProfileSlot] = JsonUtility.ToJson(remoteProfile, false);

        bool syncOk = syncLive.ReconcileAndSyncAsync(pgLive.CloudSave, pgLive.PlayerId).GetAwaiter().GetResult();
        Assert.IsTrue(syncOk);
        Assert.AreEqual(777, eco.Coins);
        Assert.IsTrue(CosmeticService.IsOwned("skin_cobalt"));
        Assert.IsTrue(iap.NoAdsPurchased);
        Assert.IsTrue(shop.HasPurchasedOneTime("shop_starter"));
        Assert.GreaterOrEqual(prog.GetProfileBestRunnerRoomsForTest(), 12);
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-13: Sequential LevelFlowController Sessions via Static LevelEvents
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Test13_PersistentObservers_SurviveLevelFlowControllerDestroyAndRecreate()
    {
        PersistentRootHarness root = BuildPersistentRootHierarchy("PersistentRoot_Test13", autoInitMockIap: true);
        InvokeLifecycleIfPresent(root.Root, "Awake");

        var spy = new SpyAnalyticsProvider();
        root.AnalyticsService.SetProvider(spy);

        LevelData level = TrackAsset(ScriptableObject.CreateInstance<LevelData>());
        level.levelId = "001_Tutorial";

        // Session 1: Create LevelFlowController #1, complete level, destroy #1.
        GameObject flowGo1 = CreateTestGameObject("Flow_Session1");
        LevelFlowController flow1 = flowGo1.AddComponent<LevelFlowController>();
        SetPrivateField(flow1, "levelData", level);
        LevelEvents.RaiseLevelStarted(flow1);
        LevelEvents.RaiseLevelCompleted(flow1);
        UnityEngine.Object.DestroyImmediate(flowGo1);

        Assert.AreEqual(1, spy.CountEvents(AnalyticsEvents.LevelCompleted));
        Assert.AreEqual(1, SaveManager.loadProfile().interstitialCompletedLevelsSinceLastAd);

        // Session 2: Create LevelFlowController #2, complete level, verify persistent observers fire again.
        GameObject flowGo2 = CreateTestGameObject("Flow_Session2");
        LevelFlowController flow2 = flowGo2.AddComponent<LevelFlowController>();
        SetPrivateField(flow2, "levelData", level);
        LevelEvents.RaiseLevelStarted(flow2);
        LevelEvents.RaiseLevelCompleted(flow2);
        UnityEngine.Object.DestroyImmediate(flowGo2);

        Assert.AreEqual(2, spy.CountEvents(AnalyticsEvents.LevelCompleted));
        Assert.AreEqual(2, SaveManager.loadProfile().interstitialCompletedLevelsSinceLastAd);
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-09: PersistentRoot.prefab Structural & Reference Audit
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Task09_PersistentRootPrefab_ExistsOutsideResources_Has4InactiveContainers_18Services_ZeroCloudAndZeroNullDatabases()
    {
        GameObject prefab = PersistentRootPrefabBuilder.EnsurePrefabExists();
        Assert.IsNotNull(prefab, "PersistentRoot.prefab must exist at Assets/Prefabs/Manager/PersistentRoot.prefab.");
        Assert.IsTrue(File.Exists(PersistentRoot.DefaultPrefabAssetPath));
        Assert.IsFalse(PersistentRoot.DefaultPrefabAssetPath.StartsWith("Assets/Resources/", StringComparison.OrdinalIgnoreCase));

        if (Directory.Exists("Assets/Resources"))
        {
            string[] leakedResourcePrefabs = Directory.GetFiles("Assets/Resources", "*PersistentRoot*.prefab", SearchOption.AllDirectories);
            Assert.AreEqual(0, leakedResourcePrefabs.Length, "PersistentRoot must never be stored under Assets/Resources/.");
        }

        Assert.IsTrue(prefab.activeSelf, "PersistentRoot prefab root must remain active.");

        PersistentRoot root = prefab.GetComponent<PersistentRoot>();
        Assert.IsNotNull(root);
        Assert.IsNotNull(root.AudioSystemsContainer);
        Assert.IsNotNull(root.InputContainer);
        Assert.IsNotNull(root.CoreServicesContainer);
        Assert.IsNotNull(root.AdsAndAnalyticsContainer);

        Assert.IsFalse(root.AudioSystemsContainer.activeSelf, "AudioSystems child container must be serialized inactive.");
        Assert.IsFalse(root.InputContainer.activeSelf, "Input child container must be serialized inactive.");
        Assert.IsFalse(root.CoreServicesContainer.activeSelf, "CoreServices child container must be serialized inactive.");
        Assert.IsFalse(root.AdsAndAnalyticsContainer.activeSelf, "AdsAndAnalytics child container must be serialized inactive.");

        IPersistentManagedService[] services = prefab.GetComponentsInChildren<IPersistentManagedService>(true);
        Assert.AreEqual(18, services.Length, "PersistentRoot.prefab must host exactly 18 IPersistentManagedService components.");

        Assert.AreEqual(0, prefab.GetComponentsInChildren<Canvas>(true).Length, "PersistentRoot.prefab must remain non-UI.");
        Assert.AreEqual(0, prefab.GetComponentsInChildren<RectTransform>(true).Length, "PersistentRoot.prefab must contain zero RectTransforms.");

        // DECISION-06=B: Standalone Cloud & excluded legacy types must not live inside PersistentRoot.prefab.
        Assert.IsNull(prefab.GetComponentInChildren<FirebaseService>(true));
        Assert.IsNull(prefab.GetComponentInChildren<PlayGamesService>(true));
        Assert.IsNull(prefab.GetComponentInChildren<ProfileCloudSyncService>(true));
#pragma warning disable CS0618
        Assert.IsNull(prefab.GetComponentInChildren<GameSession>(true));
        Assert.IsNull(prefab.GetComponentInChildren<GameDataManager>(true));
        Assert.IsNull(prefab.GetComponentInChildren<GameManager>(true));
#pragma warning restore CS0618
        Assert.IsNull(prefab.GetComponentInChildren<DailyRewardService>(true));
        Assert.IsNull(prefab.GetComponentInChildren<ScreenTransition>(true));
        Assert.IsNull(prefab.GetComponentInChildren<ObjectPoolManager>(true));

        // Verify all required ScriptableObjects, Mixers, AdMob refs, and fallback tables are populated.
        SoundManager sound = prefab.GetComponentInChildren<SoundManager>(true);
        Assert.IsNotNull(sound);
        Assert.IsNotNull(sound.Config);
        Assert.IsNotNull(sound.SfxMixerGroup);
        AssertSerializedArraySize(sound, "sfxPool", 10);

        MusicManager music = prefab.GetComponentInChildren<MusicManager>(true);
        Assert.IsNotNull(music);
        AssertSerializedObjectRefNotNull(music, "musicSource");
        AssertSerializedObjectRefNotNull(music, "ambientSource");
        AssertSerializedObjectRefNotNull(music, "musicMixerGroup");
        AssertSerializedArraySize(music, "sceneMusicEntries", 3);

        GameInput input = prefab.GetComponentInChildren<GameInput>(true);
        Assert.IsNotNull(input);
        AssertSerializedObjectRefNotNull(input, "inputConfig");

        EconomyManager economy = prefab.GetComponentInChildren<EconomyManager>(true);
        Assert.IsNotNull(economy);
        AssertSerializedObjectRefNotNull(economy, "balanceConfig");

        ProgressionManager progression = prefab.GetComponentInChildren<ProgressionManager>(true);
        Assert.IsNotNull(progression);
        Assert.IsNotNull(progression.Database);

        CosmeticService cosmetic = prefab.GetComponentInChildren<CosmeticService>(true);
        Assert.IsNotNull(cosmetic);
        Assert.IsNotNull(cosmetic.Database);

        IAPManager iap = prefab.GetComponentInChildren<IAPManager>(true);
        Assert.IsNotNull(iap);
        Assert.IsNotNull(iap.Catalog);

        ShopManager shop = prefab.GetComponentInChildren<ShopManager>(true);
        Assert.IsNotNull(shop);
        Assert.IsNotNull(shop.Database);

        BlindBoxService blindBox = prefab.GetComponentInChildren<BlindBoxService>(true);
        Assert.IsNotNull(blindBox);
        Assert.IsNotNull(blindBox.LootPack);
        AssertSerializedArraySize(blindBox, "rewardTable", 5);

        GoogleMobileAdsController adsController = prefab.GetComponentInChildren<GoogleMobileAdsController>(true);
        Assert.IsNotNull(adsController);
        AssertSerializedObjectRefNotNull(adsController, "_consentController");

        GoogleMobileAdsInterstitialService interstitial = prefab.GetComponentInChildren<GoogleMobileAdsInterstitialService>(true);
        Assert.IsNotNull(interstitial);
        var interstitialSo = new SerializedObject(interstitial);
        Assert.IsFalse(interstitialSo.FindProperty("showOnReturnToMap").boolValue, "Legacy showOnReturnToMap must be disabled.");
    }

    private static void AssertSerializedObjectRefNotNull(UnityEngine.Object target, string propertyName)
    {
        var so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(propertyName);
        Assert.IsNotNull(prop, $"Expected property '{propertyName}' on {target.GetType().Name}.");
        Assert.IsNotNull(prop.objectReferenceValue, $"Expected '{target.GetType().Name}.{propertyName}' to be assigned in PersistentRoot.prefab.");
    }

    private static void AssertSerializedArraySize(UnityEngine.Object target, string propertyName, int expectedSize)
    {
        var so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(propertyName);
        Assert.IsNotNull(prop, $"Expected array property '{propertyName}' on {target.GetType().Name}.");
        Assert.AreEqual(expectedSize, prop.arraySize, $"Unexpected size for '{target.GetType().Name}.{propertyName}'.");
    }

    private sealed class SpyAnalyticsProvider : IAnalyticsProvider
    {
        public readonly List<string> Events = new List<string>();

        public void TrackEvent(string eventName, Dictionary<string, object> parameters)
        {
            if (!string.IsNullOrEmpty(eventName))
                Events.Add(eventName);
        }

        public int CountEvents(string eventName)
        {
            int count = 0;
            for (int i = 0; i < Events.Count; i++)
            {
                if (string.Equals(Events[i], eventName, StringComparison.Ordinal))
                    count++;
            }
            return count;
        }
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(field, $"Expected field '{fieldName}' on {target.GetType().Name}");
        field.SetValue(target, value);
    }
}

internal static class Phase2TestProfileExtensions
{
    public static int GetProfileBestRunnerRoomsForTest(this ProgressionManager _)
    {
        ProfileData p = SaveManager.loadProfile();
        return p != null ? p.bestRunnerEndlessRooms : 0;
    }
}
