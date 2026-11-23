using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// EditMode functional verification suite for:
///   1. Bootstrapped Live-Ops Event ScriptableObject assets (`Assets/Data/Events/`).
///   2. MainMenuUI bottom tab swap (`EventTabBtn` -> `UIPanelType.Event` Screen layer without GlitchBackdrop).
///   3. EventPanelUI Banner feed (`Image`, `Title`, `Description`, `Days Left` via `LocalClock`) and Banner click opening `EventDetailPopupUI`.
///   4. EventDetailPopupUI task claims via `RewardService`, idempotency, slider progress, and CTA navigation.
///   5. Merged `MissionCategory.Achievement` tab inside `MissionPanelUI` switching top header progress cleanly and claiming lifetime achievements.
/// </summary>
public class EventAndAchievementMergeTests : EconomyTestHarnessBase
{
    [OneTimeSetUp]
    public void OneTimeBootstrapEvents()
    {
        EventAssetBootstrap.EnsureEventAssetsExist(forceRebuild: false);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    [TearDown]
    public override void BaseTearDown()
    {
        Time.timeScale = 1f;
        PlayGamesConfig.SetActiveConfig(null);
        base.BaseTearDown();
    }

    [Test]
    public void BootstrapEventAssets_ExistAndValidateCleanly()
    {
        EventDatabase db = AssetDatabase.LoadAssetAtPath<EventDatabase>(EventAssetBootstrap.EventDatabaseAssetPath);
        GameEventDefinition neonRush = AssetDatabase.LoadAssetAtPath<GameEventDefinition>(EventAssetBootstrap.NeonMazeRushAssetPath);
        GameEventDefinition starHunt = AssetDatabase.LoadAssetAtPath<GameEventDefinition>(EventAssetBootstrap.SectorStarHuntAssetPath);
        GameEventDefinition gravityTower = AssetDatabase.LoadAssetAtPath<GameEventDefinition>(EventAssetBootstrap.GravityTowerClimbAssetPath);

        Assert.IsNotNull(db, "EventDatabase_Main.asset should be generated.");
        Assert.IsNotNull(neonRush, "Event_NeonMazeRush.asset should be generated.");
        Assert.IsNotNull(starHunt, "Event_SectorStarHunt.asset should be generated.");
        Assert.IsNotNull(gravityTower, "Event_GravityTowerClimb.asset should be generated.");
        Assert.GreaterOrEqual(db.Events.Count, 3);
        Assert.GreaterOrEqual(neonRush.Tasks.Count, 3);
        Assert.GreaterOrEqual(starHunt.Tasks.Count, 3);
        Assert.AreEqual(EventGameplayMode.LevelClimb, gravityTower.GameplayMode);
        Assert.AreEqual(EventProgressMode.ProgressBarWithMilestones, gravityTower.ProgressMode);
        Assert.IsTrue(gravityTower.EnableLeaderboard);
        Assert.AreEqual(PlayGamesConfig.LeaderboardEventGravityTower, gravityTower.LeaderboardKey);
        Assert.AreEqual(2, gravityTower.Milestones.Count);
        Assert.GreaterOrEqual(gravityTower.EventLevels.Count, 3);
    }

    [Test]
    public void MainMenuEventTab_OpensEventOverlay_RendersBannersAndDaysLeft_AndOpensEventDetailPopup()
    {
        var clock = new FixedLocalClockProvider(new DateTime(2026, 11, 16, 0, 0, 0));
        LocalClock.Provider = clock;

        // UIManager + GlitchBackdrop + Panels
        GameObject uiMgrGo = CreateTestGameObject("UIManager");
        UIManager uiMgr = uiMgrGo.AddComponent<UIManager>();
        GameObject backdropGo = CreateTestGameObject("GlitchBackdrop");
        backdropGo.AddComponent<RectTransform>();
        backdropGo.SetActive(false);
        SetPrivateField(uiMgr, "glitchBackdrop", backdropGo.GetComponent<RectTransform>());

        GameObject mapGo = CreateTestGameObject("CampaignMapOverlay");
        mapGo.AddComponent<RectTransform>();
        mapGo.AddComponent<CampaignMapUI>();

        GameObject mainMenuGo = CreateTestGameObject("MainMenuScreen");
        mainMenuGo.AddComponent<RectTransform>();
        MainMenuUI mainMenu = mainMenuGo.AddComponent<MainMenuUI>();
        Button mapTabBtn = CreateTestButton("MapTabBtn", mainMenuGo.transform);
        Button eventTabBtn = CreateTestButton("EventTabBtn", mainMenuGo.transform);
        SetPrivateField(mainMenu, "mapTabButton", mapTabBtn);
        SetPrivateField(mainMenu, "eventsTabButton", eventTabBtn);

        // EventOverlay (EventPanelUI) + BannerCard Prefab
        GameObject eventGo = CreateTestGameObject("EventOverlay");
        eventGo.AddComponent<RectTransform>();
        EventPanelUI eventPanel = eventGo.AddComponent<EventPanelUI>();
        GameObject bannerContainer = CreateTestGameObject("BannerContainer", eventGo.transform);
        bannerContainer.AddComponent<RectTransform>();

        EventBannerCardWidget bannerTemplate = CreateBannerTemplate("BannerTemplate", null);

        Sprite bgSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
        Sprite iconSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
        Sprite rewardSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
        TrackAsset(bgSprite);
        TrackAsset(iconSprite);
        TrackAsset(rewardSprite);

        EventDatabase db = TrackAsset(ScriptableObject.CreateInstance<EventDatabase>());
        GameEventDefinition ev1 = TrackAsset(ScriptableObject.CreateInstance<GameEventDefinition>());
        ev1.Configure(
            id: "ev_rolling_7d",
            displayTitle: "NEON RUSH",
            rulesText: "Clear stitched runner rooms to earn event coins.",
            fixedDateSchedule: false,
            isoStartDate: string.Empty,
            daysDuration: 7,
            hideExpired: false,
            bannerClickAction: EventBannerActionType.OpenEventDetailPopup,
            detailCtaLabel: "GO TO MAP",
            detailCtaAction: EventBannerActionType.JumpToPanel,
            detailCtaPanel: UIPanelType.Map,
            detailCtaRunnerMode: RunnerModeKind.Endless,
            eventTasks: new[]
            {
                new GameEventTaskEntry
                {
                    taskId = "t_coins",
                    title = "Collect 50 Coins",
                    objectiveKind = EventObjectiveKind.MissionTypeStat,
                    missionType = MissionService.MissionType.CollectCoins,
                    target = 50,
                    rewardType = MissionRewardType.Coins,
                    rewardAmount = 150,
                },
                new GameEventTaskEntry
                {
                    taskId = "t_runner",
                    title = "Best Room 4",
                    objectiveKind = EventObjectiveKind.RunnerBestRooms,
                    missionType = MissionService.MissionType.CompleteLevels,
                    target = 4,
                    rewardType = MissionRewardType.Coins,
                    rewardAmount = 200,
                }
            },
            highlightRewardAmount: 350,
            highlightRewardIcon: rewardSprite,
            cardBackground: bgSprite,
            cardIcon: iconSprite);

        GameEventDefinition ev2ExpiredHidden = TrackAsset(ScriptableObject.CreateInstance<GameEventDefinition>());
        ev2ExpiredHidden.Configure(
            id: "ev_expired_hidden",
            displayTitle: "OLD EVENT",
            rulesText: "Expired",
            fixedDateSchedule: true,
            isoStartDate: "2026-10-01",
            daysDuration: 5,
            hideExpired: true,
            bannerClickAction: EventBannerActionType.OpenEventDetailPopup,
            detailCtaLabel: "PLAY",
            detailCtaAction: EventBannerActionType.JumpToPanel,
            detailCtaPanel: UIPanelType.Map,
            detailCtaRunnerMode: RunnerModeKind.Endless,
            eventTasks: null);

        db.SetEvents(new[] { ev1, ev2ExpiredHidden });

        // EventDetailPopupUI (nested under EventOverlay just like GameScene.unity)
        GameObject detailGo = CreateTestGameObject("EventDetailPopup", eventGo.transform);
        detailGo.AddComponent<RectTransform>();
        EventDetailPopupUI detailPopup = detailGo.AddComponent<EventDetailPopupUI>();
        TMP_Text detailTitle = CreateTestText("DetailTitle", detailGo.transform);
        TMP_Text detailRules = CreateTestText("DetailRules", detailGo.transform);
        TMP_Text detailDaysLeft = CreateTestText("DetailDaysLeft", detailGo.transform);
        Slider detailSlider = CreateTestSlider("DetailSlider", detailGo.transform);
        TMP_Text detailProgText = CreateTestText("DetailProgText", detailGo.transform);
        GameObject taskContainer = CreateTestGameObject("TaskContainer", detailGo.transform);
        taskContainer.AddComponent<RectTransform>();
        MissionRowWidget taskRowPrefab = CreateRowPrefab("EventTaskRowPrefab", null, out _);
        Button ctaBtn = CreateTestButton("CtaBtn", detailGo.transform);
        TMP_Text ctaLabel = CreateTestText("CtaLabel", ctaBtn.transform);
        Button detailCloseBtn = CreateTestButton("DetailCloseBtn", detailGo.transform);

        SetPrivateField(detailPopup, "titleText", detailTitle);
        SetPrivateField(detailPopup, "rulesDescriptionText", detailRules);
        SetPrivateField(detailPopup, "daysLeftText", detailDaysLeft);
        SetPrivateField(detailPopup, "eventProgressSlider", detailSlider);
        SetPrivateField(detailPopup, "eventProgressText", detailProgText);
        SetPrivateField(detailPopup, "taskRowContainer", taskContainer.transform);
        SetPrivateField(detailPopup, "taskRowPrefab", taskRowPrefab.gameObject);
        SetPrivateField(detailPopup, "ctaActionButton", ctaBtn);
        SetPrivateField(detailPopup, "ctaActionLabel", ctaLabel);
        SetPrivateField(detailPopup, "closeButton", detailCloseBtn);
        InvokeLifecycleIfPresent(detailPopup, "Awake");

        SetPrivateField(eventPanel, "eventDatabase", db);
        SetPrivateField(eventPanel, "bannerContainer", bannerContainer.transform);
        SetPrivateField(eventPanel, "bannerCardPrefab", bannerTemplate.gameObject);
        SetPrivateField(eventPanel, "eventDetailPopup", detailPopup);
        SetPrivateField(eventPanel, "closeButton", detailCloseBtn);
        InvokeLifecycleIfPresent(eventPanel, "Awake");

        var mappings = new List<UIManager.UIPanelMapping>
        {
            new UIManager.UIPanelMapping { panelType = UIPanelType.MainMenu, panelObject = mainMenuGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Map, panelObject = mapGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Event, panelObject = eventGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.EventDetail, panelObject = detailGo, layer = UILayer.Popup },
        };
        SetPrivateField(uiMgr, "panelMappings", mappings);
        InvokeLifecycleIfPresent(uiMgr, "Awake");

        InvokeLifecycleIfPresent(mainMenu, "Awake");
        InvokeLifecycleIfPresent(mainMenu, "Start");

        // Verify unneeded fields are removed from EventBannerCardWidget
        BindingFlags allInstance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        Assert.IsNull(typeof(EventBannerCardWidget).GetField("descriptionText", allInstance));
        Assert.IsNull(typeof(EventBannerCardWidget).GetField("claimableBadge", allInstance));
        Assert.IsNull(typeof(EventBannerCardWidget).GetField("optionalCustomTargetPanel", allInstance));

        // Grant enough coins stat so t_coins is ready to claim
        ProfileData profile = SaveManager.loadProfile();
        profile.lifetimeCoinsCollected = 75;
        SaveManager.TrySaveProfile(profile);

        // 1. Click Event tab on MainMenu bottom bar
        eventTabBtn.onClick.Invoke();
        Assert.AreEqual(UIPanelType.Event, uiMgr.CurrentScreen);
        Assert.IsTrue(eventGo.activeSelf);
        Assert.IsFalse(backdropGo.activeSelf, "Event tab is a Screen overlay and must not trigger GlitchBackdrop.");
        Assert.AreEqual(1, eventPanel.SpawnedCards.Count, "Expired hidden events must be filtered out.");

        EventBannerCardWidget card = eventPanel.SpawnedCards[0];
        Image cardBg = GetPrivateField<Image>(card, "backgroundImage");
        Image cardIcon = GetPrivateField<Image>(card, "iconImage");
        TMP_Text cardTitle = GetPrivateField<TMP_Text>(card, "titleText");
        TMP_Text cardDate = GetPrivateField<TMP_Text>(card, "dateText");
        TMP_Text cardRewardNumber = GetPrivateField<TMP_Text>(card, "rewardNumberText");
        Image cardRewardIcon = GetPrivateField<Image>(card, "rewardIconImage");

        Assert.AreSame(bgSprite, cardBg.sprite);
        Assert.AreSame(iconSprite, cardIcon.sprite);
        Assert.AreEqual("NEON RUSH", cardTitle.text);
        Assert.AreEqual("7d 0h 0m", cardDate.text);
        Assert.AreEqual("350", cardRewardNumber.text);
        Assert.AreSame(rewardSprite, cardRewardIcon.sprite);

        // 2. Advance clock by 4d 12h 25m and verify live countdown updates cleanly
        clock.Current = clock.Current.AddDays(4).AddHours(12).AddMinutes(25);
        eventPanel.RefreshBanners();
        card = eventPanel.SpawnedCards[0];
        cardDate = GetPrivateField<TMP_Text>(card, "dateText");
        Assert.AreEqual("2d 11h 35m", cardDate.text);

        // 3. Click banner -> pushes EventDetailPopup & binds tasks
        card.BannerButton.onClick.Invoke();
        Assert.IsTrue(uiMgr.IsPanelOpen(UIPanelType.EventDetail));
        Assert.IsTrue(detailGo.activeSelf);
        Assert.IsTrue(backdropGo.activeSelf, "EventDetailPopup is a modal Popup and must activate GlitchBackdrop.");
        Assert.AreEqual("NEON RUSH", detailTitle.text);
        Assert.AreEqual("2D 11H LEFT", detailDaysLeft.text);
        Assert.AreEqual("0/2", detailProgText.text);
        Assert.AreEqual(2, detailPopup.SpawnedRows.Count);
        Assert.AreEqual("GO TO MAP", ctaLabel.text);

        // 4. Claim completed task row atomically via RewardService
        MissionRowWidget coinRow = detailPopup.SpawnedRows[0];
        Assert.AreEqual("t_coins", coinRow.EventTaskId);
        Assert.IsTrue(coinRow.ClaimButton.interactable);

        coinRow.ClaimButton.onClick.Invoke();
        Assert.AreEqual(150, SaveManager.loadProfile().coins, "Event claim must grant 150 coins atomically.");
        Assert.IsTrue(EventService.IsTaskClaimed(ev1, ev1.Tasks[0]));
        Assert.AreEqual("1/2", detailProgText.text);
        Assert.AreEqual(1f, detailSlider.value, 0.01f);
        Assert.IsFalse(EventService.TryClaimTask(ev1, ev1.Tasks[0]), "Duplicate claim must fail idempotently.");

        // 4.5 Clicking X on EventDetailPopup closes only the detail popup and stays on the Event main screen
        detailCloseBtn.onClick.Invoke();
        Assert.IsFalse(uiMgr.IsPanelOpen(UIPanelType.EventDetail));
        Assert.IsFalse(detailGo.activeSelf);
        Assert.AreEqual(UIPanelType.Event, uiMgr.CurrentScreen, "Closing EventDetailPopup must return to the main Event screen, not MainMenu/Map.");
        Assert.IsTrue(eventGo.activeSelf);

        // Re-open detail popup to verify primary CTA navigation
        eventPanel.SpawnedCards[0].BannerButton.onClick.Invoke();
        Assert.IsTrue(uiMgr.IsPanelOpen(UIPanelType.EventDetail));

        // 5. Clicking CTA jumps cleanly to target panel (UIPanelType.Map)
        ctaBtn.onClick.Invoke();
        Assert.IsFalse(uiMgr.IsPanelOpen(UIPanelType.EventDetail));
        Assert.AreEqual(UIPanelType.Map, uiMgr.CurrentScreen);

        // 6. Advancing clock past 7 days marks event ENDED / 0d 0h 0m and blocks late claims
        clock.Current = new DateTime(2026, 11, 25, 0, 0, 0);
        Assert.IsFalse(EventService.IsEventActive(ev1));
        Assert.AreEqual("ENDED", EventService.FormatRemainingTime(ev1));
        Assert.AreEqual("0d 0h 0m", EventService.FormatBannerCountdown(ev1));
        profile = SaveManager.loadProfile();
        profile.bestRunnerEndlessRooms = 10;
        SaveManager.TrySaveProfile(profile);
        Assert.IsFalse(EventService.TryClaimTask(ev1, ev1.Tasks[1]), "Expired events must block late task claims.");
    }

    [Test]
    public void StandaloneAchievementPanel_UpdatesSummaryHeader_ClaimsSkillUnlock_AndMissionPanelStaysDedicated()
    {
        AchievementDatabase achDb = AssetDatabase.LoadAssetAtPath<AchievementDatabase>("Assets/Data/Achievements/AchievementDatabase_Main.asset");
        MissionDatabase missionDb = AssetDatabase.LoadAssetAtPath<MissionDatabase>("Assets/Data/Missions/MissionDatabase_Main.asset");
        Assert.IsNotNull(achDb);
        Assert.IsNotNull(missionDb);

        // Standalone AchievementPanelUI setup
        GameObject achGo = CreateTestGameObject("AchievementOverlay");
        achGo.AddComponent<RectTransform>();
        AchievementPanelUI achPanel = achGo.AddComponent<AchievementPanelUI>();

        Slider topSlider = CreateTestSlider("AchSlider", achGo.transform);
        TMP_Text topProgressText = CreateTestText("AchProgressText", achGo.transform);
        GameObject achContainer = CreateTestGameObject("AchRowContainer", achGo.transform);
        achContainer.AddComponent<RectTransform>();
        achContainer.AddComponent<VerticalLayoutGroup>();

        AchievementRowWidget achRowPrefab = CreateAchievementRowPrefab("AchRowPrefab", null);

        SetPrivateField(achPanel, "achievementDatabase", achDb);
        SetPrivateField(achPanel, "totalCompletionSlider", topSlider);
        SetPrivateField(achPanel, "totalCompletionText", topProgressText);
        SetPrivateField(achPanel, "rowContainer", achContainer.transform);
        SetPrivateField(achPanel, "rowPrefab", achRowPrefab.gameObject);

        // Dedicated MissionPanelUI keeps Weekly & Daily without Achievement merging
        GameObject panelGo = CreateTestGameObject("MissionOverlay");
        panelGo.AddComponent<RectTransform>();
        MissionPanelUI missionPanel = panelGo.AddComponent<MissionPanelUI>();

        Slider missionSlider = CreateTestSlider("WeeklySlider", panelGo.transform);
        TMP_Text missionProgressText = CreateTestText("WeeklyProgressText", panelGo.transform);
        TMP_Text resetTimeText = CreateTestText("TimeText", panelGo.transform);
        Button chestBtn = CreateTestButton("ChestBtn", panelGo.transform);
        GameObject milestoneGo = CreateTestGameObject("Milestone1", panelGo.transform);
        milestoneGo.AddComponent<RectTransform>();
        MissionMilestoneWidget milestoneWidget = milestoneGo.AddComponent<MissionMilestoneWidget>();

        Button weeklyTabBtn = CreateTestButton("Tab_Weekly", panelGo.transform);
        TMP_Text weeklyTabLabel = CreateTestText("WeeklyLabel", weeklyTabBtn.transform);
        Button dailyTabBtn = CreateTestButton("Tab_Daily", panelGo.transform);
        TMP_Text dailyTabLabel = CreateTestText("DailyLabel", dailyTabBtn.transform);

        var tabs = new List<MissionCategoryTabUI>
        {
            new MissionCategoryTabUI { category = MissionCategory.Weekly, button = weeklyTabBtn, categoryLabel = weeklyTabLabel },
            new MissionCategoryTabUI { category = MissionCategory.Daily, button = dailyTabBtn, categoryLabel = dailyTabLabel },
        };

        GameObject rowContainer = CreateTestGameObject("RowContainer", panelGo.transform);
        rowContainer.AddComponent<RectTransform>();
        rowContainer.AddComponent<VerticalLayoutGroup>();
        MissionRowWidget rowPrefab = CreateRowPrefab("MissionRowPrefab", null, out _);

        SetPrivateField(missionPanel, "missionDatabase", missionDb);
        SetPrivateField(missionPanel, "categoryTabs", tabs);
        SetPrivateField(missionPanel, "weeklyProgressSlider", missionSlider);
        SetPrivateField(missionPanel, "weeklyProgressText", missionProgressText);
        SetPrivateField(missionPanel, "weeklyResetTimeText", resetTimeText);
        SetPrivateField(missionPanel, "topRewardChestButton", chestBtn);
        SetPrivateField(missionPanel, "milestoneWidgets", new List<MissionMilestoneWidget> { milestoneWidget });
        SetPrivateField(missionPanel, "rowContainer", rowContainer.transform);
        SetPrivateField(missionPanel, "rowPrefab", rowPrefab.gameObject);

        // Make Sector-1 achievements complete (15 valid clears -> Achievement_03 unlocks Shield!)
        ProfileData profile = SaveManager.loadProfile();
        profile.coins = 0;
        profile.completedLevelIDs.Add("Level_001");
        profile.lifetimeValidLevelClears = 15;
        SaveManager.TrySaveProfile(profile);

        InvokeLifecycleIfPresent(achPanel, "Awake");
        achPanel.Show();

        int eligibleTotal = 0;
        for (int i = 0; i < achDb.Achievements.Count; i++)
        {
            if (AchievementService.IsEligibleForCurrentProgression(achDb.Achievements[i]))
                eligibleTotal++;
        }
        Assert.Greater(eligibleTotal, 0);
        Assert.AreEqual($"0/{eligibleTotal}", topProgressText.text);

        AchievementRowWidget ach03Row = null;
        for (int i = 0; i < achPanel.SpawnedRows.Count; i++)
        {
            AchievementRowWidget r = achPanel.SpawnedRows[i];
            if (r == null || r.AchievementDefinition == null)
                continue;

            TMP_Text rowRewardText = GetPrivateField<TMP_Text>(r, "rewardText");
            Assert.AreEqual(r.AchievementDefinition.RewardAmount.ToString(), rowRewardText.text, "Achievement row reward text must display numeric amount only.");

            if (r.AchievementDefinition.AchievementId == "ach_03")
                ach03Row = r;
        }
        Assert.IsNotNull(ach03Row, "Expected Achievement_03 row in standalone AchievementPanelUI.");
        Assert.IsTrue(ach03Row.ClaimButton.interactable);
        ach03Row.ClaimButton.onClick.Invoke();

        Assert.IsTrue(AchievementService.IsClaimed(ach03Row.AchievementDefinition));
        Assert.IsTrue(SaveManager.loadProfile().HasSkill(PowerUpIds.Shield), "Claiming Achievement_03 must unlock Inertia Core ('shield').");
        Assert.AreEqual($"1/{eligibleTotal}", topProgressText.text);
        Assert.AreEqual(1f, topSlider.value, 0.01f);

        // Verify MissionPanelUI stays Weekly/Daily dedicated with top bar decorations intact
        InvokeLifecycleIfPresent(missionPanel, "Awake");
        missionPanel.Show();
        Assert.AreEqual(MissionCategory.Weekly, missionPanel.SelectedCategory);
        Assert.IsTrue(resetTimeText.gameObject.activeSelf);
        Assert.IsTrue(chestBtn.gameObject.activeSelf);
        Assert.IsTrue(milestoneWidget.gameObject.activeSelf);
    }

    [Test]
    public void LevelClimbEvent_WithProgressBarMilestones_AndLeaderboard_AdvancesStagesIsolatedFromCampaign_ClaimsMilestones_AndReportsToPlayGames()
    {
        LocalClock.Provider = new FixedLocalClockProvider(new DateTime(2026, 11, 16, 0, 0, 0));

        EconomyManager economy = SpawnSingleton<EconomyManager>("Economy");
        SpawnSingleton<RewardService>("RewardService");
        SpawnSingleton<ProgressionManager>("Progression");
        PlayGamesService pgService = SpawnSingleton<PlayGamesService>("PlayGames");

        PlayGamesConfig pgConfig = TrackAsset(ScriptableObject.CreateInstance<PlayGamesConfig>());
        pgConfig.ConfigureForTesting(
            enabled: true,
            autoSignIn: false,
            enableCloudSync: false,
            syncAchs: false,
            syncBoards: true,
            achievements: null,
            leaderboards: new[]
            {
                new PlayGamesLeaderboardMap
                {
                    leaderboardKey = PlayGamesConfig.LeaderboardEventGravityTower,
                    gpgsLeaderboardId = "CgkI_event_tower_test"
                }
            });
        PlayGamesConfig.SetActiveConfig(pgConfig);

        var fakeBackend = new TestEventPlayGamesBackend();
        pgService.SetBackendForTesting(fakeBackend);
        AuthResult authResult = pgService.SignInAsync(interactive: false).GetAwaiter().GetResult();
        Assert.IsTrue(authResult.Success);

        LevelData stage0 = CreateSyntheticEventStage("ev_tower_s1", "Tower Floor 1");
        LevelData stage1 = CreateSyntheticEventStage("ev_tower_s2", "Tower Floor 2");

        Sprite incompleteSprite = CreateDummySprite();
        Sprite completeSprite = CreateDummySprite();
        Sprite claimedSprite = CreateDummySprite();
        Sprite rivalSprite = CreateDummySprite();

        fakeBackend.MockLeaderboardEntries.Add(new PlayGamesLeaderboardEntry
        {
            userId = "rival_1",
            displayName = "RivalBot",
            score = 1,
            rank = 1,
            avatarSprite = rivalSprite
        });

        GameEventDefinition climbEvent = TrackAsset(ScriptableObject.CreateInstance<GameEventDefinition>());
        climbEvent.ConfigureLevelClimb(
            id: "ev_tower_test",
            displayTitle: "GRAVITY TOWER",
            rulesText: "Climb isolated event floors!",
            fixedDateSchedule: false,
            isoStartDate: string.Empty,
            daysDuration: 7,
            hideExpired: false,
            eventProgressMode: EventProgressMode.ProgressBarWithMilestones,
            stageLevels: new[] { stage0, stage1 },
            firstClearCoinsPerStage: 25,
            allowReplay: true,
            milestoneEntries: new[]
            {
                new EventMilestoneEntry
                {
                    milestoneId = "m1",
                    requiredProgress = 1,
                    reward = new EventRewardSpec { rewardType = MissionRewardType.Coins, rewardAmount = 100 },
                    incompleteSprite = incompleteSprite,
                    completeSprite = completeSprite,
                    claimedSprite = claimedSprite
                },
                new EventMilestoneEntry
                {
                    milestoneId = "m2",
                    requiredProgress = 2,
                    reward = new EventRewardSpec { rewardType = MissionRewardType.Gems, rewardAmount = 20 },
                    incompleteSprite = incompleteSprite,
                    completeSprite = completeSprite,
                    claimedSprite = claimedSprite
                }
            },
            finalCompletionReward: default,
            withLeaderboard: true,
            metric: EventLeaderboardMetric.HighestStageCleared,
            pgLeaderboardKey: PlayGamesConfig.LeaderboardEventGravityTower,
            detailCtaLabel: "CLIMB TOWER");

        EventDatabase db = TrackAsset(ScriptableObject.CreateInstance<EventDatabase>());
        db.SetEvents(new[] { climbEvent });

        GameObject flowGo = CreateTestGameObject("LevelFlow");
        LevelFlowController flow = flowGo.AddComponent<LevelFlowController>();
        SetPrivateField(flow, "levelLoader", flowGo.AddComponent<LevelLoader>());
        SetPrivateField(flow, "objectiveSystem", flowGo.AddComponent<ObjectiveSystem>());
        InvokeLifecycleIfPresent(flow, "Awake");

        GameObject uiMgrGo = CreateTestGameObject("UIManager");
        UIManager uiMgr = uiMgrGo.AddComponent<UIManager>();

        GameObject mainMenuGo = CreateTestGameObject("MainMenuScreen");
        mainMenuGo.SetActive(false);
        mainMenuGo.AddComponent<RectTransform>();
        MainMenuUI mainMenu = mainMenuGo.AddComponent<MainMenuUI>();
        SetPrivateField(mainMenu, "flowController", flow);
        InvokeLifecycleIfPresent(mainMenu, "Awake");

        GameObject hudGo = CreateTestGameObject("GameplayScreen");
        hudGo.SetActive(false);
        hudGo.AddComponent<RectTransform>();
        InGameHUD hudUI = hudGo.AddComponent<InGameHUD>();
        SetPrivateField(hudUI, "flowController", flow);
        InvokeLifecycleIfPresent(hudUI, "Awake");

        GameObject mapGo = CreateTestGameObject("CampaignMapOverlay");
        mapGo.SetActive(false);
        mapGo.AddComponent<RectTransform>();
        CampaignMapUI mapUI = mapGo.AddComponent<CampaignMapUI>();
        GameObject worldMapPanel = CreateTestGameObject("WorldMapPanel", mapGo.transform);
        GameObject levelSelectPanel = CreateTestGameObject("LevelSelectPanel", mapGo.transform);
        SetPrivateField(mapUI, "worldMapPanel", worldMapPanel);
        SetPrivateField(mapUI, "levelSelectPanel", levelSelectPanel);
        SetPrivateField(mapUI, "flowController", flow);
        InvokeLifecycleIfPresent(mapUI, "Awake");

        GameObject eventGo = CreateTestGameObject("EventOverlay");
        eventGo.SetActive(false);
        eventGo.AddComponent<RectTransform>();
        EventPanelUI eventPanel = eventGo.AddComponent<EventPanelUI>();
        GameObject bannerContainer = CreateTestGameObject("BannerContainer", eventGo.transform);
        bannerContainer.AddComponent<RectTransform>();
        EventBannerCardWidget bannerTemplate = CreateBannerTemplate("BannerTemplate", null);

        GameObject detailGo = CreateTestGameObject("EventDetailPopup", eventGo.transform);
        detailGo.SetActive(false);
        detailGo.AddComponent<RectTransform>();
        EventDetailPopupUI detailPopup = detailGo.AddComponent<EventDetailPopupUI>();
        TMP_Text detailTitle = CreateTestText("DetailTitle", detailGo.transform);
        TMP_Text detailRules = CreateTestText("DetailRules", detailGo.transform);
        TMP_Text detailDaysLeft = CreateTestText("DetailDaysLeft", detailGo.transform);
        GameObject progressSection = CreateTestGameObject("ProgressSection", detailGo.transform);
        progressSection.AddComponent<RectTransform>();
        Slider detailSlider = CreateTestSlider("DetailSlider", progressSection.transform);
        TMP_Text detailProgText = CreateTestText("DetailProgText", progressSection.transform);
        Button topChestBtn = CreateTestButton("TopChestBtn", progressSection.transform);
        Image topChestImg = topChestBtn.GetComponent<Image>();
        MissionMilestoneWidget milestone1Widget = CreateMilestoneWidget("Milestone1", progressSection.transform, out Button m1Btn);
        MissionMilestoneWidget milestone2Widget = CreateMilestoneWidget("Milestone2", progressSection.transform, out Button _);
        TMP_Text stageStatus = CreateTestText("StageStatus", detailGo.transform);
        GameObject taskListSection = CreateTestGameObject("TaskListSection", detailGo.transform);
        taskListSection.AddComponent<RectTransform>();
        GameObject taskContainer = CreateTestGameObject("TaskContainer", taskListSection.transform);
        taskContainer.AddComponent<RectTransform>();
        MissionRowWidget taskRowPrefab = CreateRowPrefab("EventTaskRowPrefab", null, out _);
        Button ctaBtn = CreateTestButton("CtaBtn", detailGo.transform);
        TMP_Text ctaLabel = CreateTestText("CtaLabel", ctaBtn.transform);
        GameObject leaderboardSection = CreateTestGameObject("LeaderboardSection", detailGo.transform);
        leaderboardSection.AddComponent<RectTransform>();
        GameObject leaderboardContainer = CreateTestGameObject("LeaderboardContainer", leaderboardSection.transform);
        leaderboardContainer.AddComponent<RectTransform>();
        EventLeaderboardRowWidget leaderboardRowPrefab = CreateLeaderboardRowPrefab("EventLeaderboardRowPrefab", null);
        GameObject emptyLeaderboardState = CreateTestGameObject("EmptyLeaderboardState", leaderboardSection.transform);
        Button detailCloseBtn = CreateTestButton("DetailCloseBtn", detailGo.transform);

        SetPrivateField(detailPopup, "titleText", detailTitle);
        SetPrivateField(detailPopup, "rulesDescriptionText", detailRules);
        SetPrivateField(detailPopup, "daysLeftText", detailDaysLeft);
        SetPrivateField(detailPopup, "progressSectionRoot", progressSection);
        SetPrivateField(detailPopup, "eventProgressSlider", detailSlider);
        SetPrivateField(detailPopup, "eventProgressText", detailProgText);
        SetPrivateField(detailPopup, "topRewardChestButton", topChestBtn);
        SetPrivateField(detailPopup, "topRewardChestImage", topChestImg);
        SetPrivateField(detailPopup, "milestoneWidgets", new List<MissionMilestoneWidget> { milestone1Widget, milestone2Widget });
        SetPrivateField(detailPopup, "stageStatusText", stageStatus);
        SetPrivateField(detailPopup, "taskListSectionRoot", taskListSection);
        SetPrivateField(detailPopup, "taskRowContainer", taskContainer.transform);
        SetPrivateField(detailPopup, "taskRowPrefab", taskRowPrefab.gameObject);
        SetPrivateField(detailPopup, "ctaActionButton", ctaBtn);
        SetPrivateField(detailPopup, "ctaActionLabel", ctaLabel);
        SetPrivateField(detailPopup, "leaderboardSectionRoot", leaderboardSection);
        SetPrivateField(detailPopup, "leaderboardRowContainer", leaderboardContainer.transform);
        SetPrivateField(detailPopup, "leaderboardRowPrefab", leaderboardRowPrefab.gameObject);
        SetPrivateField(detailPopup, "emptyLeaderboardStateRoot", emptyLeaderboardState);
        SetPrivateField(detailPopup, "closeButton", detailCloseBtn);
        InvokeLifecycleIfPresent(detailPopup, "Awake");

        SetPrivateField(eventPanel, "eventDatabase", db);
        SetPrivateField(eventPanel, "bannerContainer", bannerContainer.transform);
        SetPrivateField(eventPanel, "bannerCardPrefab", bannerTemplate.gameObject);
        SetPrivateField(eventPanel, "eventDetailPopup", detailPopup);
        InvokeLifecycleIfPresent(eventPanel, "Awake");

        GameObject resultGo = CreateTestGameObject("ResultOverlay");
        resultGo.SetActive(false);
        resultGo.AddComponent<RectTransform>();
        ResultPanelUI resultUI = resultGo.AddComponent<ResultPanelUI>();
        GameObject compPanel = CreateTestGameObject("LevelCompletedPanel", resultGo.transform);
        compPanel.AddComponent<RectTransform>();
        TMP_Text compTitle = CreateTestText("CompletionTitle", compPanel.transform);
        TMP_Text compCoins = CreateTestText("CoinsEarned", compPanel.transform);
        Button nextBtn = CreateTestButton("NextBtn", compPanel.transform);
        Button compMapBtn = CreateTestButton("CompMapBtn", compPanel.transform);
        GameObject failPanel = CreateTestGameObject("LevelFailedPanel", resultGo.transform);
        failPanel.AddComponent<RectTransform>();
        Button failMapBtn = CreateTestButton("FailMapBtn", failPanel.transform);

        SetPrivateField(resultUI, "flowController", flow);
        SetPrivateField(resultUI, "completionPanel", compPanel);
        SetPrivateField(resultUI, "completionTitleText", compTitle);
        SetPrivateField(resultUI, "coinsEarnedText", compCoins);
        SetPrivateField(resultUI, "nextLevelButton", nextBtn);
        SetPrivateField(resultUI, "completionMapButton", compMapBtn);
        SetPrivateField(resultUI, "failurePanel", failPanel);
        SetPrivateField(resultUI, "failureMapButton", failMapBtn);
        InvokeLifecycleIfPresent(resultUI, "Awake");

        SetPrivateField(uiMgr, "panelMappings", new List<UIManager.UIPanelMapping>
        {
            new UIManager.UIPanelMapping { panelType = UIPanelType.MainMenu, panelObject = mainMenuGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.GameplayHUD, panelObject = hudGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Map, panelObject = mapGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Event, panelObject = eventGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.EventDetail, panelObject = detailGo, layer = UILayer.Popup },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Result, panelObject = resultGo, layer = UILayer.Popup, freezeTime = true },
        });
        InvokeLifecycleIfPresent(uiMgr, "Awake");

        // Verify old external button / single-text fields were replaced cleanly with the embedded Leaderboard section
        BindingFlags allInstance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        Assert.IsNull(typeof(EventDetailPopupUI).GetField("leaderboardButton", allInstance));
        Assert.IsNull(typeof(EventDetailPopupUI).GetField("leaderboardBestText", allInstance));

        // 1. Open Event screen & click Event banner
        uiMgr.ShowScreen(UIPanelType.Event);
        Assert.AreEqual(1, eventPanel.SpawnedCards.Count);
        eventPanel.SpawnedCards[0].BannerButton.onClick.Invoke();

        Assert.IsTrue(uiMgr.IsPanelOpen(UIPanelType.EventDetail));
        Assert.IsFalse(taskListSection.activeSelf, "LevelClimb events must hide the TaskChecklist section.");
        Assert.IsTrue(progressSection.activeSelf);
        Assert.AreEqual("0/2", detailProgText.text);
        Assert.AreEqual("STAGE 1/2", stageStatus.text);
        Assert.AreEqual("STAGE 1", ctaLabel.text);
        Assert.IsTrue(leaderboardSection.activeSelf);
        Assert.AreEqual("CgkI_event_tower_test", fakeBackend.LastLoadedLeaderboardId);
        Assert.AreEqual(1, detailPopup.SpawnedLeaderboardRows.Count);
        Assert.AreEqual("1", detailPopup.SpawnedLeaderboardRows[0].RankText.text);
        Assert.AreEqual("RivalBot", detailPopup.SpawnedLeaderboardRows[0].NameText.text);
        Assert.AreEqual("1", detailPopup.SpawnedLeaderboardRows[0].ScoreText.text);
        Assert.AreSame(rivalSprite, detailPopup.SpawnedLeaderboardRows[0].IconImage.sprite);
        Assert.IsFalse(emptyLeaderboardState.activeSelf);

        // 2. Click CTA to launch isolated Event Stage 0
        ctaBtn.onClick.Invoke();
        Assert.IsTrue(flow.IsEventLevelRunActive);
        Assert.AreEqual(0, flow.ActiveEventStageIndex);
        Assert.IsTrue(flow.HasNextEventLevel);

        MethodInfo handleObjectiveCompleted = typeof(LevelFlowController).GetMethod(
            "HandleObjectiveCompleted",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(handleObjectiveCompleted);

        // 3. Complete Stage 0 -> Event clears isolated from Campaign + leaderboard upload
        handleObjectiveCompleted.Invoke(flow, null);
        Assert.IsFalse(SaveManager.loadProfile().completedLevelIDs.Contains("ev_tower_s1"), "Event stage clears must NOT pollute Campaign completedLevelIDs.");
        Assert.AreEqual(1, EventService.GetClearedStageCount(climbEvent));
        Assert.AreEqual(25, economy.Coins);
        Assert.IsTrue(uiMgr.IsPanelOpen(UIPanelType.Result));
        Assert.AreEqual("EVENT STAGE 1/2", compTitle.text);
        Assert.IsTrue(nextBtn.gameObject.activeSelf);
        Assert.AreEqual("CgkI_event_tower_test", fakeBackend.LastReportedLeaderboardId);
        Assert.AreEqual(1L, fakeBackend.LastReportedScore);

        // 4. Advance via Next button -> Event Stage 1
        nextBtn.onClick.Invoke();
        Assert.AreEqual(1, flow.ActiveEventStageIndex);
        Assert.IsFalse(flow.HasNextEventLevel);

        // 5. Complete Stage 1
        handleObjectiveCompleted.Invoke(flow, null);
        Assert.IsTrue(EventService.IsEventAllStagesCleared(climbEvent));
        Assert.AreEqual(50, economy.Coins);
        Assert.AreEqual("EVENT COMPLETE!", compTitle.text);
        Assert.IsFalse(nextBtn.gameObject.activeSelf);
        Assert.AreEqual(2L, fakeBackend.LastReportedScore);

        // 6. Return to Map button from Event Result routes back directly to Event + EventDetail
        compMapBtn.onClick.Invoke();
        Assert.AreEqual(UIPanelType.Event, uiMgr.CurrentScreen);
        Assert.IsTrue(uiMgr.IsPanelOpen(UIPanelType.EventDetail));
        Assert.AreEqual("2/2", detailProgText.text);
        Assert.AreEqual("ALL 2 STAGES CLEARED!", stageStatus.text);
        Assert.AreEqual("REPLAY", ctaLabel.text);
        Assert.AreEqual(2, detailPopup.SpawnedLeaderboardRows.Count);
        Assert.AreEqual("1", detailPopup.SpawnedLeaderboardRows[0].RankText.text);
        Assert.AreEqual("EventTestPlayer", detailPopup.SpawnedLeaderboardRows[0].NameText.text);
        Assert.AreEqual("2", detailPopup.SpawnedLeaderboardRows[0].ScoreText.text);
        Assert.AreEqual("2", detailPopup.SpawnedLeaderboardRows[1].RankText.text);
        Assert.AreEqual("RivalBot", detailPopup.SpawnedLeaderboardRows[1].NameText.text);
        Assert.AreEqual("1", detailPopup.SpawnedLeaderboardRows[1].ScoreText.text);

        // 7. Claim milestone 1 via milestone widget button and milestone 2 via chest button
        m1Btn.onClick.Invoke();
        Assert.AreEqual(150, economy.Coins);
        Assert.IsTrue(EventService.IsMilestoneClaimed(climbEvent, climbEvent.Milestones[0]));

        topChestBtn.onClick.Invoke();
        Assert.AreEqual(20, economy.Gems);
        Assert.IsTrue(EventService.IsMilestoneClaimed(climbEvent, climbEvent.Milestones[1]));
        Assert.IsFalse(EventService.TryClaimMilestone(climbEvent, climbEvent.Milestones[1]), "Duplicate milestone claim must fail.");
    }

    [Test]
    public void LevelClimbEvent_ClearAllOnlyMode_HidesProgressBarAndLeaderboard_AndAutoGrantsCompletionRewardOnFinalStage()
    {
        LocalClock.Provider = new FixedLocalClockProvider(new DateTime(2026, 11, 16, 0, 0, 0));

        EconomyManager economy = SpawnSingleton<EconomyManager>("Economy");
        SpawnSingleton<RewardService>("RewardService");

        LevelData stage0 = CreateSyntheticEventStage("ev_clear_s1", "Clear Stage 1");
        LevelData stage1 = CreateSyntheticEventStage("ev_clear_s2", "Clear Stage 2");

        GameEventDefinition clearAllEvent = TrackAsset(ScriptableObject.CreateInstance<GameEventDefinition>());
        clearAllEvent.ConfigureLevelClimb(
            id: "ev_clear_all_only",
            displayTitle: "BOSS RUSH",
            rulesText: "Clear both floors to earn Gems!",
            fixedDateSchedule: false,
            isoStartDate: string.Empty,
            daysDuration: 7,
            hideExpired: false,
            eventProgressMode: EventProgressMode.ClearAllOnly,
            stageLevels: new[] { stage0, stage1 },
            firstClearCoinsPerStage: 10,
            allowReplay: true,
            milestoneEntries: null,
            finalCompletionReward: new EventRewardSpec
            {
                rewardType = MissionRewardType.Gems,
                rewardAmount = 15
            },
            withLeaderboard: false);

        GameObject detailGo = CreateTestGameObject("EventDetailClearAll");
        detailGo.SetActive(false);
        detailGo.AddComponent<RectTransform>();
        EventDetailPopupUI detailPopup = detailGo.AddComponent<EventDetailPopupUI>();
        Slider detailSlider = CreateTestSlider("DetailSlider", detailGo.transform);
        Button topChestBtn = CreateTestButton("TopChestBtn", detailGo.transform);
        GameObject lbContainer = CreateTestGameObject("LeaderboardContainer", detailGo.transform);
        lbContainer.AddComponent<RectTransform>();
        EventLeaderboardRowWidget lbRowPrefab = CreateLeaderboardRowPrefab("ClearAllLbRowPrefab", null);
        TMP_Text stageStatus = CreateTestText("StageStatus", detailGo.transform);
        GameObject taskListSection = CreateTestGameObject("TaskListSection", detailGo.transform);
        Button ctaBtn = CreateTestButton("CtaBtn", detailGo.transform);
        TMP_Text ctaLabel = CreateTestText("CtaLabel", ctaBtn.transform);

        // Leave progressSectionRoot & leaderboardSectionRoot null to verify fallback hiding
        SetPrivateField(detailPopup, "eventProgressSlider", detailSlider);
        SetPrivateField(detailPopup, "topRewardChestButton", topChestBtn);
        SetPrivateField(detailPopup, "leaderboardRowContainer", lbContainer.transform);
        SetPrivateField(detailPopup, "leaderboardRowPrefab", lbRowPrefab.gameObject);
        SetPrivateField(detailPopup, "stageStatusText", stageStatus);
        SetPrivateField(detailPopup, "taskListSectionRoot", taskListSection);
        SetPrivateField(detailPopup, "ctaActionButton", ctaBtn);
        SetPrivateField(detailPopup, "ctaActionLabel", ctaLabel);
        InvokeLifecycleIfPresent(detailPopup, "Awake");

        detailGo.SetActive(true);
        detailPopup.BindEvent(clearAllEvent);
        detailPopup.Show();

        Assert.IsFalse(detailSlider.gameObject.activeSelf);
        Assert.IsFalse(topChestBtn.gameObject.activeSelf);
        Assert.IsFalse(lbContainer.activeSelf);
        Assert.AreEqual(0, detailPopup.SpawnedLeaderboardRows.Count);
        Assert.IsFalse(taskListSection.activeSelf);
        Assert.AreEqual("STAGE 1/2", stageStatus.text);
        Assert.AreEqual("STAGE 1", ctaLabel.text);

        EventService.SettleEventStageCompletion(clearAllEvent, 0, 3, 8);
        Assert.AreEqual(10, economy.Coins);
        Assert.AreEqual(0, economy.Gems);
        Assert.IsFalse(EventService.IsEventCompletionRewardClaimed(clearAllEvent));

        EventService.SettleEventStageCompletion(clearAllEvent, 1, 3, 9);
        Assert.AreEqual(20, economy.Coins);
        Assert.AreEqual(15, economy.Gems);
        Assert.IsTrue(EventService.IsEventCompletionRewardClaimed(clearAllEvent));
        Assert.IsTrue(EventService.IsEventAllStagesCleared(clearAllEvent));

        // Replay must not duplicate coins or completion Gems
        EventService.SettleEventStageCompletion(clearAllEvent, 1, 3, 7);
        Assert.AreEqual(20, economy.Coins);
        Assert.AreEqual(15, economy.Gems);
    }

    private sealed class TestEventPlayGamesBackend : IPlayGamesBackend
    {
        public bool IsSupported => true;
        public bool IsAuthenticated { get; private set; }
        public string UserId => "event_test_player";
        public string DisplayName => "EventTestPlayer";
        public string LastReportedLeaderboardId { get; private set; }
        public long LastReportedScore { get; private set; }
        public int ShowLeaderboardCallCount { get; private set; }
        public string LastShownLeaderboardId { get; private set; }
        public string LastLoadedLeaderboardId { get; private set; }
        public readonly List<PlayGamesLeaderboardEntry> MockLeaderboardEntries = new List<PlayGamesLeaderboardEntry>();

        public void Initialize() { }

        public Task<bool> AuthenticateAsync(bool interactive)
        {
            IsAuthenticated = true;
            return Task.FromResult(true);
        }

        public Task<string> ReadSavedGameJsonAsync(string slotName) => Task.FromResult(string.Empty);
        public Task<bool> WriteSavedGameJsonAsync(string slotName, string json) => Task.FromResult(true);
        public Task<bool> UnlockAchievementAsync(string gpgsId) => Task.FromResult(true);

        public Task<bool> ReportScoreAsync(string gpgsLeaderboardId, long score)
        {
            LastReportedLeaderboardId = gpgsLeaderboardId;
            LastReportedScore = score;
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<PlayGamesLeaderboardEntry>> LoadLeaderboardEntriesAsync(string gpgsLeaderboardId, int maxCount = 20)
        {
            LastLoadedLeaderboardId = gpgsLeaderboardId;
            return Task.FromResult<IReadOnlyList<PlayGamesLeaderboardEntry>>(MockLeaderboardEntries.ToArray());
        }

        public void ShowAchievementsUI() { }

        public void ShowLeaderboardsUI(string gpgsLeaderboardId = null)
        {
            ShowLeaderboardCallCount++;
            LastShownLeaderboardId = gpgsLeaderboardId;
        }
    }

    private EventLeaderboardRowWidget CreateLeaderboardRowPrefab(string name, Transform parent)
    {
        GameObject go = CreateTestGameObject(name, parent);
        go.AddComponent<RectTransform>();
        go.SetActive(false);

        TMP_Text rankText = CreateTestText("RankText", go.transform);
        GameObject iconGo = CreateTestGameObject("Icon", go.transform);
        iconGo.AddComponent<RectTransform>();
        Image iconImg = iconGo.AddComponent<Image>();
        TMP_Text playerNameText = CreateTestText("NameText", go.transform);
        TMP_Text playerScoreText = CreateTestText("ScoreText", go.transform);

        EventLeaderboardRowWidget row = go.AddComponent<EventLeaderboardRowWidget>();
        SetPrivateField(row, "rankText", rankText);
        SetPrivateField(row, "iconImage", iconImg);
        SetPrivateField(row, "nameText", playerNameText);
        SetPrivateField(row, "scoreText", playerScoreText);
        return row;
    }

    private LevelData CreateSyntheticEventStage(string levelId, string displayName)
    {
        GameObject layoutGo = CreateTestGameObject($"LayoutPrefab_{levelId}");
        layoutGo.AddComponent<LevelRoot>();

        LevelData lvl = TrackAsset(ScriptableObject.CreateInstance<LevelData>());
        lvl.levelId = levelId;
        lvl.displayName = displayName;
        lvl.layoutPrefab = layoutGo;
        lvl.primaryObjective = new ObjectiveDefinition
        {
            objectiveType = ObjectiveType.ReachExit,
            requiredCount = 0,
            description = "Reach Exit"
        };
        return lvl;
    }

    private Sprite CreateDummySprite()
    {
        Sprite sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
        TrackAsset(sprite);
        return sprite;
    }

    private MissionMilestoneWidget CreateMilestoneWidget(string name, Transform parent, out Button button)
    {
        GameObject go = CreateTestGameObject(name, parent);
        go.SetActive(false);
        go.AddComponent<RectTransform>();
        Image img = go.AddComponent<Image>();
        button = go.AddComponent<Button>();
        button.targetGraphic = img;
        TMP_Text thresholdText = CreateTestText("Threshold", go.transform);

        MissionMilestoneWidget widget = go.AddComponent<MissionMilestoneWidget>();
        SetPrivateField(widget, "button", button);
        SetPrivateField(widget, "milestoneIconImage", img);
        SetPrivateField(widget, "thresholdText", thresholdText);
        InvokeLifecycleIfPresent(widget, "Awake");
        go.SetActive(true);
        return widget;
    }

    private AchievementRowWidget CreateAchievementRowPrefab(string name, Transform parent)
    {
        GameObject go = CreateTestGameObject(name, parent);
        var rect = go.AddComponent<RectTransform>();
        rect.sizeDelta = new Vector2(800f, 180f);
        go.SetActive(false);

        TMP_Text title = CreateTestText("Title", go.transform);
        TMP_Text desc = CreateTestText("Description", go.transform);
        TMP_Text progText = CreateTestText("ProgressText", go.transform);
        TMP_Text rewText = CreateTestText("RewardText", go.transform);
        Slider slider = CreateTestSlider("Slider", go.transform);
        Button claimBtn = CreateTestButton("ClaimBtn", go.transform);
        TMP_Text claimLabel = CreateTestText("ClaimLabel", claimBtn.transform);
        claimLabel.text = "CLAIM";

        GameObject tickGo = CreateTestGameObject("Tick", go.transform);
        tickGo.AddComponent<RectTransform>();
        Image tickImg = tickGo.AddComponent<Image>();

        AchievementRowWidget row = go.AddComponent<AchievementRowWidget>();
        SetPrivateField(row, "titleText", title);
        SetPrivateField(row, "descriptionText", desc);
        SetPrivateField(row, "progressSlider", slider);
        SetPrivateField(row, "progressText", progText);
        SetPrivateField(row, "rewardText", rewText);
        SetPrivateField(row, "claimButton", claimBtn);
        SetPrivateField(row, "claimButtonLabel", claimLabel);
        SetPrivateField(row, "claimedTickImage", tickImg);
        return row;
    }

    // ─────────────────────────────────────────────────────────────
    //  Local Test UI Builders
    // ─────────────────────────────────────────────────────────────

    private EventBannerCardWidget CreateBannerTemplate(string name, Transform parent)
    {
        GameObject go = CreateTestGameObject(name, parent);
        go.AddComponent<RectTransform>();
        go.SetActive(false);
        Image bg = go.AddComponent<Image>();
        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;

        GameObject iconGo = CreateTestGameObject("Icon", go.transform);
        iconGo.AddComponent<RectTransform>();
        Image icon = iconGo.AddComponent<Image>();

        TMP_Text title = CreateTestText("TitleText", go.transform);
        TMP_Text date = CreateTestText("Date", go.transform);
        TMP_Text rewardNumber = CreateTestText("RewardNumber", go.transform);

        GameObject rewardIconGo = CreateTestGameObject("RewardIcon", go.transform);
        rewardIconGo.AddComponent<RectTransform>();
        Image rewardIcon = rewardIconGo.AddComponent<Image>();

        EventBannerCardWidget widget = go.AddComponent<EventBannerCardWidget>();
        SetPrivateField(widget, "backgroundImage", bg);
        SetPrivateField(widget, "iconImage", icon);
        SetPrivateField(widget, "titleText", title);
        SetPrivateField(widget, "dateText", date);
        SetPrivateField(widget, "rewardNumberText", rewardNumber);
        SetPrivateField(widget, "rewardIconImage", rewardIcon);
        SetPrivateField(widget, "bannerButton", btn);
        return widget;
    }

    private MissionRowWidget CreateRowPrefab(string name, Transform parent, out Button claimBtn)
    {
        GameObject go = CreateTestGameObject(name, parent);
        var rect = go.AddComponent<RectTransform>();
        rect.sizeDelta = new Vector2(800f, 180f);
        go.SetActive(false);

        TMP_Text title = CreateTestText("Title", go.transform);
        TMP_Text progText = CreateTestText("ProgressText", go.transform);
        TMP_Text rewText = CreateTestText("RewardText", go.transform);
        Slider slider = CreateTestSlider("Slider", go.transform);
        claimBtn = CreateTestButton("ClaimBtn", go.transform);
        TMP_Text claimLabel = CreateTestText("ClaimLabel", claimBtn.transform);
        claimLabel.text = "CLAIM";

        GameObject tickGo = CreateTestGameObject("Tick", go.transform);
        tickGo.AddComponent<RectTransform>();
        Image tickImg = tickGo.AddComponent<Image>();

        MissionRowWidget row = go.AddComponent<MissionRowWidget>();
        SetPrivateField(row, "titleText", title);
        SetPrivateField(row, "progressSlider", slider);
        SetPrivateField(row, "progressText", progText);
        SetPrivateField(row, "rewardText", rewText);
        SetPrivateField(row, "claimButton", claimBtn);
        SetPrivateField(row, "claimButtonLabel", claimLabel);
        SetPrivateField(row, "claimedTickImage", tickImg);
        return row;
    }

    private GameObject CreateTestGameObject(string name, Transform parent)
    {
        GameObject go = CreateTestGameObject(name);
        if (parent != null)
            go.transform.SetParent(parent, false);
        return go;
    }

    private Button CreateTestButton(string name, Transform parent)
    {
        GameObject go = CreateTestGameObject(name, parent);
        go.AddComponent<RectTransform>();
        Image img = go.AddComponent<Image>();
        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        return btn;
    }

    private TMP_Text CreateTestText(string name, Transform parent)
    {
        GameObject go = CreateTestGameObject(name, parent);
        go.AddComponent<RectTransform>();
        return go.AddComponent<TextMeshProUGUI>();
    }

    private Slider CreateTestSlider(string name, Transform parent)
    {
        GameObject go = CreateTestGameObject(name, parent);
        go.AddComponent<RectTransform>();
        return go.AddComponent<Slider>();
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(field, $"Field '{fieldName}' not found on {target.GetType().Name}.");
        field.SetValue(target, value);
    }

    private static T GetPrivateField<T>(object target, string fieldName) where T : class
    {
        FieldInfo field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(field, $"Field '{fieldName}' not found on {target.GetType().Name}.");
        return field.GetValue(target) as T;
    }
}
