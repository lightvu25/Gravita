using System;
using System.IO;
using GoogleMobileAds.Samples;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Editor utility that authors and validates the non-UI <c>Assets/Prefabs/Manager/PersistentRoot.prefab</c>
/// hosting the 18 PersistentRoot-owned core services across 4 serialized-inactive child containers
/// (DECISION-06=B: Cloud/Identity DDOL spawners stay strictly external).
/// </summary>
public static class PersistentRootPrefabBuilder
{
    private const string PrefabDirectoryAssetPath = "Assets/Prefabs/Manager";

    private const string SoundConfigPath = "Assets/Data/Sound/SoundConfig.asset";
    private const string MainAudioMixerPath = "Assets/Audio/AudioMixer/MainAudioMixer.mixer";
    private const string MenuMusicClipPath = "Assets/Audio/Musics/星河不可及 (钢琴版).mp3";
    private const string GameplayMusicClipPath = "Assets/Audio/Musics/所念皆星河.mp3";
    private const string GameplayAmbientClipPath = "Assets/Audio/Musics/New IDK/200817__proglifter__fx_atm_dungeon_01_loop_225khz.wav";
    private const string InputConfigPath = "Assets/Data/Input/Input.asset";
    private const string EconomyConfigPath = "Assets/Data/Economy/EconomyBalanceConfig.asset";
    private const string CampaignDatabasePath = "Assets/Data/Campaign/CampaignDatabase.asset";
    private const string CosmeticDatabasePath = "Assets/Data/Cosmetics/CosmeticDatabase_Main.asset";
    private const string ShopDatabasePath = "Assets/Data/Shop/ShopDatabase_Main.asset";
    private const string BlindBoxLootPackPath = "Assets/Data/LootPacks/LootPack_BlindBox.asset";

    private readonly struct BlindBoxFallbackSpec
    {
        public readonly int TypeValue;
        public readonly string ItemId;
        public readonly int MinAmount;
        public readonly int MaxAmount;
        public readonly int Weight;
        public readonly string DisplayName;

        public BlindBoxFallbackSpec(int typeValue, string itemId, int minAmount, int maxAmount, int weight, string displayName)
        {
            TypeValue = typeValue;
            ItemId = itemId;
            MinAmount = minAmount;
            MaxAmount = maxAmount;
            Weight = weight;
            DisplayName = displayName;
        }
    }

    private static readonly BlindBoxFallbackSpec[] DefaultBlindBoxFallbackTable =
    {
        new BlindBoxFallbackSpec(0, string.Empty, 15, 30, 40, "Coins"),
        new BlindBoxFallbackSpec(0, string.Empty, 50, 80, 15, "Coins"),
        new BlindBoxFallbackSpec(1, string.Empty, 1, 2, 20, "Gems"),
        new BlindBoxFallbackSpec(1, string.Empty, 3, 5, 5, "Gems"),
        new BlindBoxFallbackSpec(2, "kinetic_shield", 1, 1, 20, "Kinetic Shield"),
    };

    /// <summary>
    /// Returns the existing PersistentRoot prefab asset if present, or builds it cleanly on disk.
    /// </summary>
    public static GameObject EnsurePrefabExists()
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PersistentRoot.DefaultPrefabAssetPath);
        if (existing != null)
            return existing;

        return BuildOrUpdatePrefab();
    }

    /// <summary>
    /// Constructs and saves <see cref="PersistentRoot.DefaultPrefabAssetPath"/> with zero UI components,
    /// 4 serialized-inactive child containers, 18 core services, and verified ScriptableObject/Audio references.
    /// </summary>
    [MenuItem("Tools/Gravita/Build PersistentRoot Prefab (TASK-09)")]
    public static GameObject BuildOrUpdatePrefab()
    {
        EnsureFolderRecursive(PrefabDirectoryAssetPath);

        SoundConfig soundConfig = LoadRequiredAsset<SoundConfig>(SoundConfigPath);
        AudioMixer audioMixer = LoadRequiredAsset<AudioMixer>(MainAudioMixerPath);
        AudioMixerGroup sfxMixerGroup = LoadRequiredMixerGroup(audioMixer, "SFX");
        AudioMixerGroup musicMixerGroup = LoadRequiredMixerGroup(audioMixer, "Music");
        AudioClip menuMusicClip = LoadRequiredAsset<AudioClip>(MenuMusicClipPath);
        AudioClip gameplayMusicClip = LoadRequiredAsset<AudioClip>(GameplayMusicClipPath);
        AudioClip gameplayAmbientClip = LoadRequiredAsset<AudioClip>(GameplayAmbientClipPath);
        InputConfig inputConfig = LoadRequiredAsset<InputConfig>(InputConfigPath);
        EconomyBalanceConfig economyConfig = LoadRequiredAsset<EconomyBalanceConfig>(EconomyConfigPath);
        CampaignDatabase campaignDatabase = LoadRequiredAsset<CampaignDatabase>(CampaignDatabasePath);
        CosmeticDatabase cosmeticDatabase = LoadRequiredAsset<CosmeticDatabase>(CosmeticDatabasePath);
        ShopDatabase shopDatabase = LoadRequiredAsset<ShopDatabase>(ShopDatabasePath);
        LootPackDefinition blindBoxLootPack = LoadRequiredAsset<LootPackDefinition>(BlindBoxLootPackPath);

        GameObject tempRoot = new GameObject("PersistentRoot");
        try
        {
            PersistentRoot rootComponent = tempRoot.AddComponent<PersistentRoot>();

            // 1. AudioSystems container (m_IsActive: 0)
            GameObject audioContainer = CreateInactiveContainer(tempRoot.transform, "AudioSystems");
            BuildAudioContainer(
                audioContainer,
                soundConfig,
                audioMixer,
                sfxMixerGroup,
                musicMixerGroup,
                menuMusicClip,
                gameplayMusicClip,
                gameplayAmbientClip);

            // 2. Input container (m_IsActive: 0)
            GameObject inputContainer = CreateInactiveContainer(tempRoot.transform, "Input");
            GameInput gameInput = inputContainer.AddComponent<GameInput>();
            ApplySerializedProperties(gameInput, so =>
            {
                SetObjectRef(so, "inputConfig", inputConfig);
                SetFloat(so, "minSwipeDistance", 60f);
            });

            // 3. CoreServices container (m_IsActive: 0)
            GameObject coreContainer = CreateInactiveContainer(tempRoot.transform, "CoreServices");
            BuildCoreServicesContainer(
                coreContainer,
                economyConfig,
                campaignDatabase,
                cosmeticDatabase,
                shopDatabase,
                blindBoxLootPack);

            // 4. AdsAndAnalytics container (m_IsActive: 0)
            GameObject adsContainer = CreateInactiveContainer(tempRoot.transform, "AdsAndAnalytics");
            BuildAdsAndAnalyticsContainer(adsContainer);

            ApplySerializedProperties(rootComponent, so =>
            {
                SetObjectRef(so, "audioSystemsContainer", audioContainer);
                SetObjectRef(so, "inputContainer", inputContainer);
                SetObjectRef(so, "coreServicesContainer", coreContainer);
                SetObjectRef(so, "adsAndAnalyticsContainer", adsContainer);
            });

            bool saved = false;
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempRoot, PersistentRoot.DefaultPrefabAssetPath, out saved);
            if (!saved || savedPrefab == null)
                throw new InvalidOperationException($"Failed to save PersistentRoot prefab at '{PersistentRoot.DefaultPrefabAssetPath}'.");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return AssetDatabase.LoadAssetAtPath<GameObject>(PersistentRoot.DefaultPrefabAssetPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(tempRoot);
        }
    }

    private static void BuildAudioContainer(
        GameObject audioContainer,
        SoundConfig soundConfig,
        AudioMixer audioMixer,
        AudioMixerGroup sfxMixerGroup,
        AudioMixerGroup musicMixerGroup,
        AudioClip menuMusicClip,
        AudioClip gameplayMusicClip,
        AudioClip gameplayAmbientClip)
    {
        const int poolSize = 10;
        GameObject sfxPoolGo = new GameObject("SFXPool");
        sfxPoolGo.transform.SetParent(audioContainer.transform, false);

        var pooledSources = new AudioSource[poolSize];
        for (int i = 0; i < poolSize; i++)
        {
            GameObject voiceGo = new GameObject($"SFXVoice_{i:00}");
            voiceGo.transform.SetParent(sfxPoolGo.transform, false);
            AudioSource voiceSource = ConfigureAudioSource(voiceGo.AddComponent<AudioSource>(), sfxMixerGroup, loop: false);
            pooledSources[i] = voiceSource;
        }

        GameObject musicSourceGo = new GameObject("MusicSource");
        musicSourceGo.transform.SetParent(audioContainer.transform, false);
        AudioSource musicSource = ConfigureAudioSource(musicSourceGo.AddComponent<AudioSource>(), musicMixerGroup, loop: true);

        GameObject ambientSourceGo = new GameObject("AmbientSource");
        ambientSourceGo.transform.SetParent(audioContainer.transform, false);
        AudioSource ambientSource = ConfigureAudioSource(ambientSourceGo.AddComponent<AudioSource>(), musicMixerGroup, loop: true);

        SoundManager soundManager = audioContainer.AddComponent<SoundManager>();
        ApplySerializedProperties(soundManager, so =>
        {
            SetObjectRef(so, "soundConfig", soundConfig);
            SetObjectRef(so, "audioMixer", audioMixer);
            SetObjectRef(so, "sfxMixerGroup", sfxMixerGroup);
            SetString(so, "sfxVolumeParam", "SFXVolume");
            SetObjectRef(so, "poolContainer", sfxPoolGo.transform);
            SetObjectRef(so, "fallbackAudioSource", pooledSources[0]);
            SetInt(so, "initialPoolSize", poolSize);

            SerializedProperty poolProp = RequireProperty(so, "sfxPool");
            poolProp.arraySize = pooledSources.Length;
            for (int i = 0; i < pooledSources.Length; i++)
                poolProp.GetArrayElementAtIndex(i).objectReferenceValue = pooledSources[i];
        });

        MusicManager musicManager = audioContainer.AddComponent<MusicManager>();
        ApplySerializedProperties(musicManager, so =>
        {
            SetObjectRef(so, "musicSource", musicSource);
            SetObjectRef(so, "ambientSource", ambientSource);
            SetObjectRef(so, "audioMixer", audioMixer);
            SetObjectRef(so, "musicMixerGroup", musicMixerGroup);
            SetString(so, "musicVolumeParam", "MusicVolume");

            SerializedProperty entriesProp = RequireProperty(so, "sceneMusicEntries");
            entriesProp.arraySize = 3;
            SetMusicEntry(entriesProp.GetArrayElementAtIndex(0), SceneNames.Bootstrap, menuMusicClip, null, 1f);
            SetMusicEntry(entriesProp.GetArrayElementAtIndex(1), SceneNames.MainMenu, menuMusicClip, null, 1f);
            SetMusicEntry(entriesProp.GetArrayElementAtIndex(2), SceneNames.Gameplay, gameplayMusicClip, gameplayAmbientClip, 1f);
        });
    }

    private static void BuildCoreServicesContainer(
        GameObject coreContainer,
        EconomyBalanceConfig economyConfig,
        CampaignDatabase campaignDatabase,
        CosmeticDatabase cosmeticDatabase,
        ShopDatabase shopDatabase,
        LootPackDefinition blindBoxLootPack)
    {
        coreContainer.AddComponent<RewardService>();

        EconomyManager economyManager = coreContainer.AddComponent<EconomyManager>();
        ApplySerializedProperties(economyManager, so => SetObjectRef(so, "balanceConfig", economyConfig));

        ProgressionManager progressionManager = coreContainer.AddComponent<ProgressionManager>();
        ApplySerializedProperties(progressionManager, so =>
        {
            SetObjectRef(so, "campaignDatabase", campaignDatabase);
            SetObjectRef(so, "expConfigOverride", null);
        });

        CosmeticService cosmeticService = coreContainer.AddComponent<CosmeticService>();
        ApplySerializedProperties(cosmeticService, so => SetObjectRef(so, "database", cosmeticDatabase));

        IAPManager iapManager = coreContainer.AddComponent<IAPManager>();
        ApplySerializedProperties(iapManager, so => SetObjectRef(so, "catalog", shopDatabase));

        ShopManager shopManager = coreContainer.AddComponent<ShopManager>();
        ApplySerializedProperties(shopManager, so => SetObjectRef(so, "database", shopDatabase));

        coreContainer.AddComponent<CoinBonusService>();

        BlindBoxService blindBoxService = coreContainer.AddComponent<BlindBoxService>();
        ApplySerializedProperties(blindBoxService, so =>
        {
            SetObjectRef(so, "lootPack", blindBoxLootPack);

            SerializedProperty tableProp = RequireProperty(so, "rewardTable");
            tableProp.arraySize = DefaultBlindBoxFallbackTable.Length;
            for (int i = 0; i < DefaultBlindBoxFallbackTable.Length; i++)
                SetBlindBoxFallbackEntry(tableProp.GetArrayElementAtIndex(i), DefaultBlindBoxFallbackTable[i]);
        });
    }

    private static void BuildAdsAndAnalyticsContainer(GameObject adsContainer)
    {
        adsContainer.AddComponent<AnalyticsService>();

        GoogleMobileAdsConsentController consentController = adsContainer.AddComponent<GoogleMobileAdsConsentController>();
        ApplySerializedProperties(consentController, so =>
        {
            SetObjectRef(so, "_privacyButton", null);
            SetObjectRef(so, "_errorPopup", null);
            SetObjectRef(so, "_errorText", null);
        });

        GoogleMobileAdsController adsController = adsContainer.AddComponent<GoogleMobileAdsController>();
        ApplySerializedProperties(adsController, so => SetObjectRef(so, "_consentController", consentController));

        GoogleMobileAdsRewardedService rewardedService = adsContainer.AddComponent<GoogleMobileAdsRewardedService>();
        ApplySerializedProperties(rewardedService, so =>
        {
            SetString(so, "androidAdUnitId", "ca-app-pub-3940256099942544/5224354917");
            SetString(so, "iosAdUnitId", "ca-app-pub-3940256099942544/1712485313");
            SetFloat(so, "loadRetryDelay", 10f);
        });

        GoogleMobileAdsInterstitialService interstitialService = adsContainer.AddComponent<GoogleMobileAdsInterstitialService>();
        ApplySerializedProperties(interstitialService, so =>
        {
            SetString(so, "androidAdUnitId", "ca-app-pub-3940256099942544/1033173712");
            SetString(so, "iosAdUnitId", "ca-app-pub-3940256099942544/4411468910");
            SetBool(so, "showOnReturnToMap", false);
            SetBool(so, "showAfterRandomLevelCount", true);
            SetBool(so, "bypassCooldownForLevelCounter", true);
            SetFloat(so, "minIntervalSeconds", 120f);
            SetFloat(so, "loadRetryDelay", 10f);
        });

        adsContainer.AddComponent<AdRewardService>();
        adsContainer.AddComponent<AnalyticsEventObserver>();
    }

    private static GameObject CreateInactiveContainer(Transform parent, string containerName)
    {
        GameObject container = new GameObject(containerName);
        container.SetActive(false);
        container.transform.SetParent(parent, false);
        return container;
    }

    private static AudioSource ConfigureAudioSource(AudioSource source, AudioMixerGroup mixerGroup, bool loop)
    {
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f;
        source.outputAudioMixerGroup = mixerGroup;
        return source;
    }

    private static void SetMusicEntry(
        SerializedProperty element,
        string sceneName,
        AudioClip musicClip,
        AudioClip ambientClip,
        float fadeDuration)
    {
        element.FindPropertyRelative("sceneName").stringValue = sceneName;
        element.FindPropertyRelative("musicClip").objectReferenceValue = musicClip;
        element.FindPropertyRelative("ambientClip").objectReferenceValue = ambientClip;
        element.FindPropertyRelative("fadeDuration").floatValue = fadeDuration;
    }

    private static void SetBlindBoxFallbackEntry(SerializedProperty element, BlindBoxFallbackSpec spec)
    {
        SerializedProperty typeProp = element.FindPropertyRelative("type");
        if (typeProp.propertyType == SerializedPropertyType.Enum)
            typeProp.enumValueIndex = spec.TypeValue;
        else
            typeProp.intValue = spec.TypeValue;

        element.FindPropertyRelative("itemId").stringValue = spec.ItemId;
        element.FindPropertyRelative("minAmount").intValue = spec.MinAmount;
        element.FindPropertyRelative("maxAmount").intValue = spec.MaxAmount;

        SerializedProperty weightProp = element.FindPropertyRelative("weight");
        if (weightProp.propertyType == SerializedPropertyType.Float)
            weightProp.floatValue = spec.Weight;
        else
            weightProp.intValue = spec.Weight;

        element.FindPropertyRelative("displayName").stringValue = spec.DisplayName;
    }

    private static void ApplySerializedProperties(UnityEngine.Object target, Action<SerializedObject> apply)
    {
        var so = new SerializedObject(target);
        apply(so);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static SerializedProperty RequireProperty(SerializedObject so, string propertyName)
    {
        SerializedProperty prop = so.FindProperty(propertyName);
        if (prop == null)
            throw new MissingFieldException(so.targetObject.GetType().FullName, propertyName);
        return prop;
    }

    private static void SetObjectRef(SerializedObject so, string propertyName, UnityEngine.Object value)
    {
        RequireProperty(so, propertyName).objectReferenceValue = value;
    }

    private static void SetString(SerializedObject so, string propertyName, string value)
    {
        RequireProperty(so, propertyName).stringValue = value;
    }

    private static void SetInt(SerializedObject so, string propertyName, int value)
    {
        RequireProperty(so, propertyName).intValue = value;
    }

    private static void SetFloat(SerializedObject so, string propertyName, float value)
    {
        RequireProperty(so, propertyName).floatValue = value;
    }

    private static void SetBool(SerializedObject so, string propertyName, bool value)
    {
        RequireProperty(so, propertyName).boolValue = value;
    }

    private static T LoadRequiredAsset<T>(string assetPath) where T : UnityEngine.Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
        if (asset == null)
            throw new FileNotFoundException($"Required asset for PersistentRoot.prefab not found at '{assetPath}'.", assetPath);
        return asset;
    }

    private static AudioMixerGroup LoadRequiredMixerGroup(AudioMixer mixer, string groupName)
    {
        AudioMixerGroup[] matches = mixer.FindMatchingGroups(groupName);
        if (matches == null || matches.Length == 0 || matches[0] == null)
            throw new InvalidOperationException($"AudioMixer '{mixer.name}' is missing group '{groupName}'.");
        return matches[0];
    }

    private static void EnsureFolderRecursive(string assetFolderPath)
    {
        if (AssetDatabase.IsValidFolder(assetFolderPath))
            return;

        string[] segments = assetFolderPath.Split('/');
        string current = segments[0];
        for (int i = 1; i < segments.Length; i++)
        {
            string next = $"{current}/{segments[i]}";
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, segments[i]);
            current = next;
        }
    }
}
