using System.Diagnostics;
using GoogleMobileAds.Samples;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Formal 6-callback contract for every core service hosted under <see cref="PersistentRoot"/>.
/// </summary>
public interface IPersistentManagedService
{
    bool IsInitialized { get; }
    void RegisterSingletonInstance();
    void InitializeService();
}

/// <summary>
/// Single authoritative application-lifetime coordinator for the 18 core services
/// across 4 serialized-inactive child containers (DECISION-06=B excludes standalone Cloud DDOL spawners).
/// </summary>
[DefaultExecutionOrder(-500)]
public sealed class PersistentRoot : MonoBehaviour
{
    public const string DefaultPrefabAssetPath = "Assets/Prefabs/Manager/PersistentRoot.prefab";

    public static PersistentRoot Instance { get; private set; }
    public static bool EditorDirectPlayEnabled { get; set; } = true;

    [Header("Child Containers (Serialized Inactive m_IsActive: 0 in Prefab)")]
    [SerializeField] private GameObject audioSystemsContainer;
    [SerializeField] private GameObject inputContainer;
    [SerializeField] private GameObject coreServicesContainer;
    [SerializeField] private GameObject adsAndAnalyticsContainer;

    public bool IsInitialized { get; private set; }
    public GameObject AudioSystemsContainer => audioSystemsContainer;
    public GameObject InputContainer => inputContainer;
    public GameObject CoreServicesContainer => coreServicesContainer;
    public GameObject AdsAndAnalyticsContainer => adsAndAnalyticsContainer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        Instance = null;
        EditorDirectPlayEnabled = true;
    }

#if UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void EditorEnsurePersistentRootForDirectPlay()
    {
        if (!Application.isPlaying || !EditorDirectPlayEnabled || Instance != null)
            return;

        string activeScene = SceneManager.GetActiveScene().name;
        if (activeScene == SceneNames.Loading || activeScene == SceneNames.Bootstrap)
            return;

        GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DefaultPrefabAssetPath);
        if (prefab != null)
            Instantiate(prefab);
    }
#endif

    public static bool HasPersistentRootAncestor(Component component)
    {
        return component != null && component.GetComponentInParent<PersistentRoot>(true) != null;
    }

    public static void DestroyDuplicateComponentOrGameObject(MonoBehaviour component, bool destroyGameObjectWhenStandalone = false)
    {
        if (component == null)
            return;

        bool destroyWholeGo = destroyGameObjectWhenStandalone
                              && component.transform.parent == null
                              && component.GetComponents<Component>().Length <= 2;

        Object target = destroyWholeGo ? (Object)component.gameObject : component;
        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }

    private void Awake()
    {
        if (Instance != null && !ReferenceEquals(Instance, this))
        {
            // Keep all 4 child containers inactive so zero child Awake/OnEnable callbacks fire on duplicates.
            gameObject.SetActive(false);
            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
            return;
        }

        Instance = this;
        if (Application.isPlaying && transform.parent == null)
            DontDestroyOnLoad(gameObject);

        ResolveContainers();
        InitializeCoreServicesTwoPass();
    }

    private void OnDestroy()
    {
        if (ReferenceEquals(Instance, this))
            Instance = null;
    }

    private void ResolveContainers()
    {
        if (audioSystemsContainer == null)
            audioSystemsContainer = FindDirectChildContainer("AudioSystems");
        if (inputContainer == null)
            inputContainer = FindDirectChildContainer("Input");
        if (coreServicesContainer == null)
            coreServicesContainer = FindDirectChildContainer("CoreServices");
        if (adsAndAnalyticsContainer == null)
            adsAndAnalyticsContainer = FindDirectChildContainer("AdsAndAnalytics");
    }

    private GameObject FindDirectChildContainer(string childName)
    {
        Transform child = transform.Find(childName);
        return child != null ? child.gameObject : null;
    }

    private void InitializeCoreServicesTwoPass()
    {
        if (IsInitialized)
            return;

        Stopwatch initStopwatch = Stopwatch.StartNew();

        // Tier 1 (Audio & Input)
        SoundManager soundManager = GetComponentInChildren<SoundManager>(true);
        MusicManager musicManager = GetComponentInChildren<MusicManager>(true);
        GameInput gameInput = GetComponentInChildren<GameInput>(true);

        // Tier 2 (Core Profile & Ledger)
        RewardService rewardService = GetComponentInChildren<RewardService>(true);
        EconomyManager economyManager = GetComponentInChildren<EconomyManager>(true);
        ProgressionManager progressionManager = GetComponentInChildren<ProgressionManager>(true);
        CosmeticService cosmeticService = GetComponentInChildren<CosmeticService>(true);

        // Tier 3 (Store & Monetization — Acyclic)
        IAPManager iapManager = GetComponentInChildren<IAPManager>(true);
        ShopManager shopManager = GetComponentInChildren<ShopManager>(true);

        // Tier 4 (Analytics Queue, Consent, Ad SDK, Placements, & Reward Router)
        AnalyticsService analyticsService = GetComponentInChildren<AnalyticsService>(true);
        GoogleMobileAdsConsentController consentController = GetComponentInChildren<GoogleMobileAdsConsentController>(true);
        GoogleMobileAdsController adsController = GetComponentInChildren<GoogleMobileAdsController>(true);
        GoogleMobileAdsRewardedService rewardedService = GetComponentInChildren<GoogleMobileAdsRewardedService>(true);
        GoogleMobileAdsInterstitialService interstitialService = GetComponentInChildren<GoogleMobileAdsInterstitialService>(true);
        AdRewardService adRewardService = GetComponentInChildren<AdRewardService>(true);

        // Tier 5 (Meta Rewards & Telemetry Observer)
        CoinBonusService coinBonusService = GetComponentInChildren<CoinBonusService>(true);
        BlindBoxService blindBoxService = GetComponentInChildren<BlindBoxService>(true);
        AnalyticsEventObserver analyticsObserver = GetComponentInChildren<AnalyticsEventObserver>(true);

        ActivateContainer(audioSystemsContainer);
        ActivateContainer(inputContainer);
        ActivateContainer(coreServicesContainer);
        ActivateContainer(adsAndAnalyticsContainer);

        // Pass 1: Claim all 18 singleton pointers before any service initializes or reads a sibling.
        soundManager?.RegisterSingletonInstance();
        musicManager?.RegisterSingletonInstance();
        gameInput?.RegisterSingletonInstance();
        rewardService?.RegisterSingletonInstance();
        economyManager?.RegisterSingletonInstance();
        progressionManager?.RegisterSingletonInstance();
        cosmeticService?.RegisterSingletonInstance();
        iapManager?.RegisterSingletonInstance();
        shopManager?.RegisterSingletonInstance();
        analyticsService?.RegisterSingletonInstance();
        consentController?.RegisterSingletonInstance();
        adsController?.RegisterSingletonInstance();
        rewardedService?.RegisterSingletonInstance();
        interstitialService?.RegisterSingletonInstance();
        adRewardService?.RegisterSingletonInstance();
        coinBonusService?.RegisterSingletonInstance();
        blindBoxService?.RegisterSingletonInstance();
        analyticsObserver?.RegisterSingletonInstance();

        // Pass 2: Topological Initialization (Tiers 0 -> 5).
        // Tier 0 (Static Domain)
        SaveManager.loadProfile();
        AdPolicyCoordinator.ResetRuntimeFlags();
        MissionService.EnsureSessionInitialized();
        AchievementService.EnsureInitialized();
        EventService.EnsureInitialized();

        // Tier 1 (Audio & Input)
        soundManager?.InitializeService();
        musicManager?.InitializeService();
        gameInput?.InitializeService();

        // Tier 2 (Core Profile & Ledger)
        rewardService?.InitializeService();
        economyManager?.InitializeService();
        progressionManager?.InitializeService();
        cosmeticService?.InitializeService();

        // Tier 3A -> 3B (Acyclic IAP -> Shop)
        if (iapManager != null && shopManager != null)
            iapManager.BindCatalogIfNull(shopManager.Database);
        iapManager?.InitializeService();

        if (shopManager != null && iapManager != null)
            shopManager.BindIAPManager(iapManager);
        shopManager?.InitializeService();

        // Tier 4A -> 4B -> 4C -> 4D (Analytics -> Consent & Ad SDK -> Placements -> Router)
        analyticsService?.InitializeService();
        consentController?.InitializeService();
        adsController?.InitializeService();
        rewardedService?.InitializeService();
        interstitialService?.InitializeService();
        adRewardService?.InitializeService();

        // Tier 5A -> 5B (Meta Services -> Telemetry Observer)
        coinBonusService?.InitializeService();
        blindBoxService?.InitializeService();
        analyticsObserver?.InitializeService();

        initStopwatch.Stop();
        IsInitialized = true;
        BootMetricsRecorder.RecordMilestoneOnce(
            BootMetricsRecorder.M2_BootstrapPersistentRootInitialized,
            initStopwatch.Elapsed.TotalMilliseconds);
    }

    private static void ActivateContainer(GameObject container)
    {
        if (container != null && !container.activeSelf)
            container.SetActive(true);
    }
}
