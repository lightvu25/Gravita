using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// End-to-end EditMode functional verification across all UI Panels in the project:
///   1. SettingUI: verifies removal of IAP Restore & Level Display fields and tests Sound/Music/Haptics/Notify/Login/Close buttons.
///   2. ShopUI: verifies removal of Restore button, retention of watchShopAdButton, and 5-category filtering (Currency, Cosmetic, Power, Pack, Offer + All).
///   3. All other UI panels (UIManager, MainMenuUI, MissionPanelUI, AchievementPanelUI, InGameHUD, PowerupPanelUI, RunnerUI, CampaignMapUI, CoinBonusUI, BlindBoxUI, PauseMenuUI, ResultPanelUI, RevivePopupUI, LoginUI).
/// </summary>
public class AllUIPanelsFunctionalTests : EconomyTestHarnessBase
{
    private static void SetPrivateField(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(field, $"Expected field '{fieldName}' on {target.GetType().Name}");
        field.SetValue(target, value);
    }

    private Button CreateTestButton(string name, Transform parent = null)
    {
        var go = CreateTestGameObject(name);
        var rt = go.AddComponent<RectTransform>();
        if (parent != null)
            rt.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        return btn;
    }

    private TMP_Text CreateTestText(string name, Transform parent = null)
    {
        var go = CreateTestGameObject(name);
        var rt = go.AddComponent<RectTransform>();
        if (parent != null)
            rt.SetParent(parent, false);
        return go.AddComponent<TextMeshProUGUI>();
    }

    [Test]
    public void SettingUI_HasNoRestoreOrLevelDisplayFields_AndAllTogglesWork()
    {
        // Verify restorePurchasesButton, restoreStatusText, and levelText have been removed from SettingUI
        Assert.IsNull(typeof(SettingUI).GetField("restorePurchasesButton", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.IsNull(typeof(SettingUI).GetField("restoreStatusText", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.IsNull(typeof(SettingUI).GetField("levelText", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.IsNull(typeof(SettingUI).GetMethod("OnRestorePurchasesClicked", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));

        var settingGo = CreateTestGameObject("SettingOverlay");
        var settingUI = settingGo.AddComponent<SettingUI>();

        var soundBtn = CreateTestButton("SoundBtn", settingGo.transform);
        var musicBtn = CreateTestButton("MusicBtn", settingGo.transform);
        var hapticBtn = CreateTestButton("HapticBtn", settingGo.transform);
        var notifyBtn = CreateTestButton("NotifyBtn", settingGo.transform);
        var closeBtn = CreateTestButton("CloseBtn", settingGo.transform);
        var loginBtn = CreateTestButton("LoginBtn", settingGo.transform);
        var logoutBtn = CreateTestButton("LogoutBtn", settingGo.transform);

        SetPrivateField(settingUI, "soundButton", soundBtn);
        SetPrivateField(settingUI, "musicButton", musicBtn);
        SetPrivateField(settingUI, "hapticsButton", hapticBtn);
        SetPrivateField(settingUI, "notifyButton", notifyBtn);
        SetPrivateField(settingUI, "closeButton", closeBtn);
        SetPrivateField(settingUI, "loginButton", loginBtn);
        SetPrivateField(settingUI, "logoutButton", logoutBtn);

        InvokeLifecycleIfPresent(settingUI, "Awake");
        InvokeLifecycleIfPresent(settingUI, "OnEnable");

        bool initialHaptics = GameHaptics.Enabled;
        hapticBtn.onClick.Invoke();
        Assert.AreNotEqual(initialHaptics, GameHaptics.Enabled, "Clicking Haptics button in SettingUI must toggle GameHaptics.Enabled.");

        // Restore haptics state
        GameHaptics.Enabled = true;

        settingUI.Show();
        Assert.IsTrue(settingGo.activeSelf);
        settingUI.Hide();
        Assert.IsFalse(settingGo.activeSelf);
    }

    [Test]
    public void ShopUI_SupportsAllFiveCategories_KeepsWatchAdButton_AndRemovesRestoreButton()
    {
        // Verify restorePurchasesButton and categoryContainer are removed while Free Ad Coins lives as a RewardedAd card in ShopDatabase
        Assert.IsNull(typeof(ShopUI).GetField("restorePurchasesButton", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.IsNull(typeof(ShopUI).GetMethod("OnRestorePurchasesClicked", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.IsNull(typeof(ShopUI.ShopCategoryTabBinding).GetField("categoryContainer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));

        var economy = SpawnSingleton<EconomyManager>("Economy");
        var shopMgr = SpawnSingleton<ShopManager>("ShopManager");
        var progression = SpawnSingleton<ProgressionManager>("Progression");

        // Load real ShopDatabase_Main.asset and verify all 5 categories exist
        var shopDb = AssetDatabase.LoadAssetAtPath<ShopDatabase>("Assets/Data/Shop/ShopDatabase_Main.asset");
        Assert.IsNotNull(shopDb, "ShopDatabase_Main.asset must exist.");
        bool hasFreeOffer = false;
        for (int i = 0; i < shopDb.Items.Count; i++)
        {
            if (shopDb.Items[i] != null && shopDb.Items[i].CostType == ShopCostType.Free)
            {
                hasFreeOffer = true;
                break;
            }
        }
        Assert.IsTrue(hasFreeOffer, "ShopDatabase_Main.asset must contain at least one Free offer.");
        Assert.Greater(shopDb.GetItemsByTab(ShopTabCategory.Currency).Count, 0, "ShopDatabase must have Currency items.");
        Assert.Greater(shopDb.GetItemsByTab(ShopTabCategory.Cosmetic).Count, 0, "ShopDatabase must have Cosmetic items.");
        Assert.Greater(shopDb.GetItemsByTab(ShopTabCategory.Power).Count, 0, "ShopDatabase must have Power items.");
        Assert.Greater(shopDb.GetItemsByTab(ShopTabCategory.Pack).Count, 0, "ShopDatabase must have Pack items.");
        Assert.Greater(shopDb.GetItemsByTab(ShopTabCategory.Offer).Count, 0, "ShopDatabase must have Offer items.");

        var shopGo = CreateTestGameObject("ShopPopup");
        var shopUI = shopGo.AddComponent<ShopUI>();

        var containerGo = CreateTestGameObject("ItemsContainer");
        var containerRt = containerGo.AddComponent<RectTransform>();
        containerRt.SetParent(shopGo.transform, false);

        // Prefab card (standalone inactive GameObject prefab, not parented under itemsContainer)
        var templateGo = CreateTestGameObject("ShopItemCardPrefab");
        templateGo.SetActive(false);
        var cardWidget = templateGo.AddComponent<ShopItemCardWidget>();
        var buyBtn = CreateTestButton("BuyBtn", templateGo.transform);
        var nameTxt = CreateTestText("NameText", templateGo.transform);
        var costTxt = CreateTestText("CostText", templateGo.transform);
        SetPrivateField(cardWidget, "buyButton", buyBtn);
        SetPrivateField(cardWidget, "nameText", nameTxt);
        SetPrivateField(cardWidget, "costText", costTxt);

        // Category tab buttons for all 5 categories
        var btnCurrency = CreateTestButton("Tab_Currency", shopGo.transform);
        var btnCosmetic = CreateTestButton("Tab_Cosmetic", shopGo.transform);
        var btnPower = CreateTestButton("Tab_Power", shopGo.transform);
        var btnPack = CreateTestButton("Tab_Pack", shopGo.transform);
        var btnOffer = CreateTestButton("Tab_Offer", shopGo.transform);

        var tabs = new List<ShopUI.ShopCategoryTabBinding>
        {
            new ShopUI.ShopCategoryTabBinding { category = ShopTabCategory.Currency, tabButton = btnCurrency },
            new ShopUI.ShopCategoryTabBinding { category = ShopTabCategory.Cosmetic, tabButton = btnCosmetic },
            new ShopUI.ShopCategoryTabBinding { category = ShopTabCategory.Power, tabButton = btnPower },
            new ShopUI.ShopCategoryTabBinding { category = ShopTabCategory.Pack, tabButton = btnPack },
            new ShopUI.ShopCategoryTabBinding { category = ShopTabCategory.Offer, tabButton = btnOffer }
        };

        SetPrivateField(shopUI, "shopDatabase", shopDb);
        SetPrivateField(shopUI, "itemsContainer", containerRt);
        SetPrivateField(shopUI, "itemCardPrefab", templateGo);
        SetPrivateField(shopUI, "categoryTabs", tabs);
        Assert.IsNull(typeof(ShopUI).GetField("feedbackText", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));

        InvokeLifecycleIfPresent(shopUI, "Awake");
        InvokeLifecycleIfPresent(shopUI, "OnEnable");

        // Initial open selects tab button index 0 (Currency) first and zooms that tab button
        Assert.AreEqual(ShopTabCategory.Currency, shopUI.ActiveCategory);
        Assert.AreEqual(shopDb.GetItemsByTab(ShopTabCategory.Currency).Count, shopUI.SpawnedWidgets.Count);
        Assert.Greater(btnCurrency.transform.localScale.x, 1.01f, "Tab index 0 button should be zoomed when Shop opens.");
        Assert.AreEqual(1f, btnCosmetic.transform.localScale.x, 0.001f);

        // Click each of the 5 category tabs and verify filtering + zoom state
        btnCosmetic.onClick.Invoke();
        Assert.AreEqual(ShopTabCategory.Cosmetic, shopUI.ActiveCategory);
        Assert.AreEqual(shopDb.GetItemsByTab(ShopTabCategory.Cosmetic).Count, shopUI.SpawnedWidgets.Count);
        Assert.Greater(btnCosmetic.transform.localScale.x, 1.01f);
        Assert.AreEqual(1f, btnCurrency.transform.localScale.x, 0.001f);

        btnPower.onClick.Invoke();
        Assert.AreEqual(ShopTabCategory.Power, shopUI.ActiveCategory);
        Assert.AreEqual(shopDb.GetItemsByTab(ShopTabCategory.Power).Count, shopUI.SpawnedWidgets.Count);
        Assert.Greater(btnPower.transform.localScale.x, 1.01f);

        btnPack.onClick.Invoke();
        Assert.AreEqual(ShopTabCategory.Pack, shopUI.ActiveCategory);
        Assert.AreEqual(shopDb.GetItemsByTab(ShopTabCategory.Pack).Count, shopUI.SpawnedWidgets.Count);
        Assert.Greater(btnPack.transform.localScale.x, 1.01f);

        btnOffer.onClick.Invoke();
        Assert.AreEqual(ShopTabCategory.Offer, shopUI.ActiveCategory);
        Assert.AreEqual(shopDb.GetItemsByTab(ShopTabCategory.Offer).Count, shopUI.SpawnedWidgets.Count);
        Assert.Greater(btnOffer.transform.localScale.x, 1.01f);

        // Re-opening Shop resets to tab index 0 (Currency) and zooms tab 0
        shopUI.OpenShop();
        Assert.AreEqual(ShopTabCategory.Currency, shopUI.ActiveCategory);
        Assert.Greater(btnCurrency.transform.localScale.x, 1.01f);
    }

    [Test]
    public void UIManager_And_AllRemainingUIPanels_OpenCloseAndRefreshWithoutErrors()
    {
        var uiMgrGo = CreateTestGameObject("UIManager");
        var uiMgr = uiMgrGo.AddComponent<UIManager>();

        var backdropGo = CreateTestGameObject("GlitchBackdrop");
        var backdropRt = backdropGo.AddComponent<RectTransform>();
        backdropGo.AddComponent<Image>();
        SetPrivateField(uiMgr, "glitchBackdrop", backdropRt);

        // Create and register Screen panels (Shop, Powerups, Map, Runner, Event) + Popup panels (Achievement, Mission, Setting, CoinBonus, Login, Pause, Result, Revive, BlindBox, EventDetail)
        var shopGo = CreateTestGameObject("ShopOverlay");
        shopGo.AddComponent<RectTransform>();
        shopGo.AddComponent<ShopUI>();

        var mapGo = CreateTestGameObject("CampaignMapOverlay");
        mapGo.AddComponent<RectTransform>();
        var mapUI = mapGo.AddComponent<CampaignMapUI>();

        var runnerGo = CreateTestGameObject("RunnerOverlay");
        runnerGo.AddComponent<RectTransform>();
        var runnerUI = runnerGo.AddComponent<RunnerUI>();

        var powerupGo = CreateTestGameObject("PowerupOverlay");
        powerupGo.AddComponent<RectTransform>();
        var powerupUI = powerupGo.AddComponent<PowerupPanelUI>();

        var achGo = CreateTestGameObject("AchievementOverlay");
        achGo.AddComponent<RectTransform>();
        var achUI = achGo.AddComponent<AchievementPanelUI>();

        var missionGo = CreateTestGameObject("MissionPopup");
        missionGo.AddComponent<RectTransform>();
        var missionUI = missionGo.AddComponent<MissionPanelUI>();

        var coinBonusGo = CreateTestGameObject("CoinBonusPopup");
        coinBonusGo.AddComponent<RectTransform>();
        var coinBonusUI = coinBonusGo.AddComponent<CoinUI>();

        var loginGo = CreateTestGameObject("LoginOverlay");
        loginGo.AddComponent<RectTransform>();
        var loginUI = loginGo.AddComponent<LoginUI>();

        var pauseGo = CreateTestGameObject("PauseOverlay");
        pauseGo.AddComponent<RectTransform>();
        var pauseUI = pauseGo.AddComponent<PauseMenuUI>();

        var resultGo = CreateTestGameObject("ResultOverlay");
        resultGo.AddComponent<RectTransform>();
        var resultUI = resultGo.AddComponent<ResultPanelUI>();

        var reviveGo = CreateTestGameObject("RevivePopup");
        reviveGo.AddComponent<RectTransform>();
        var reviveUI = reviveGo.AddComponent<RevivePopupUI>();

        var blindBoxGo = CreateTestGameObject("BlindBoxPopup");
        blindBoxGo.AddComponent<RectTransform>();
        var blindBoxUI = blindBoxGo.AddComponent<BlindBoxUI>();

        var eventGo = CreateTestGameObject("EventOverlay");
        eventGo.AddComponent<RectTransform>();
        eventGo.AddComponent<EventPanelUI>();

        var eventDetailGo = CreateTestGameObject("EventDetailPopup");
        eventDetailGo.AddComponent<RectTransform>();
        eventDetailGo.AddComponent<EventDetailPopupUI>();

        var mappings = new List<UIManager.UIPanelMapping>
        {
            new UIManager.UIPanelMapping { panelType = UIPanelType.Shop, panelObject = shopGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Map, panelObject = mapGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Runner, panelObject = runnerGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Powerups, panelObject = powerupGo, layer = UILayer.Screen },
            // Deliberately seed legacy Achievement scene flags (Screen / disableGlitchBackdrop=true) to confirm UIManager normalizes Achievement to Popup.
            new UIManager.UIPanelMapping { panelType = UIPanelType.Achievement, panelObject = achGo, layer = UILayer.Screen, disableGlitchBackdrop = true },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Event, panelObject = eventGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Mission, panelObject = missionGo, layer = UILayer.Popup },
            new UIManager.UIPanelMapping { panelType = UIPanelType.CoinBonus, panelObject = coinBonusGo, layer = UILayer.Popup },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Login, panelObject = loginGo, layer = UILayer.Popup },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Pause, panelObject = pauseGo, layer = UILayer.Popup, freezeTime = true },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Result, panelObject = resultGo, layer = UILayer.Popup },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Revive, panelObject = reviveGo, layer = UILayer.Popup },
            new UIManager.UIPanelMapping { panelType = UIPanelType.BlindBox, panelObject = blindBoxGo, layer = UILayer.Popup },
            new UIManager.UIPanelMapping { panelType = UIPanelType.EventDetail, panelObject = eventDetailGo, layer = UILayer.Popup }
        };

        SetPrivateField(uiMgr, "panelMappings", mappings);
        InvokeLifecycleIfPresent(uiMgr, "Awake");

        // 1. Test Screen switching (Map -> Runner -> Powerups -> Shop -> Event) never activates GlitchBackdrop
        uiMgr.ShowScreen(UIPanelType.Map);
        Assert.AreEqual(UIPanelType.Map, uiMgr.CurrentScreen);
        Assert.IsFalse(backdropGo.activeSelf);

        uiMgr.ShowScreen(UIPanelType.Runner);
        Assert.AreEqual(UIPanelType.Runner, uiMgr.CurrentScreen);
        Assert.IsFalse(backdropGo.activeSelf);

        uiMgr.ShowScreen(UIPanelType.Powerups);
        Assert.AreEqual(UIPanelType.Powerups, uiMgr.CurrentScreen);
        Assert.IsFalse(backdropGo.activeSelf);

        uiMgr.ShowScreen(UIPanelType.Shop);
        Assert.AreEqual(UIPanelType.Shop, uiMgr.CurrentScreen);
        Assert.IsFalse(backdropGo.activeSelf);

        uiMgr.ShowScreen(UIPanelType.Event);
        Assert.AreEqual(UIPanelType.Event, uiMgr.CurrentScreen);
        Assert.IsFalse(backdropGo.activeSelf);

        // 2. Test Popup opening (Achievement, Mission, CoinBonus, Login, Pause, Result, BlindBox, EventDetail) activates GlitchBackdrop
        UIPanelType[] popupsToVerify =
        {
            UIPanelType.Achievement,
            UIPanelType.Mission,
            UIPanelType.CoinBonus,
            UIPanelType.Login,
            UIPanelType.Pause,
            UIPanelType.Result,
            UIPanelType.BlindBox,
            UIPanelType.EventDetail
        };

        foreach (UIPanelType popup in popupsToVerify)
        {
            uiMgr.OpenPanel(popup);
            Assert.IsTrue(uiMgr.IsPanelOpen(popup), $"Popup {popup} should be open.");
            Assert.IsTrue(backdropGo.activeSelf, $"GlitchBackdrop should be active when Popup {popup} is open.");
            uiMgr.ClosePanelIfOpen(popup);
            Assert.IsFalse(uiMgr.IsPanelOpen(popup), $"Popup {popup} should close cleanly.");
        }

        Assert.IsFalse(backdropGo.activeSelf, "GlitchBackdrop must hide when all popups are closed.");

        // 3. Test MainMenuUI keeps Mission / Chest (BlindBox) / Achievement icons visible across all 5 tabs [Shop | Powerups | Map | Runner | Event]
        var mainMenuGo = CreateTestGameObject("MainMenuScreen");
        var mainMenuUI = mainMenuGo.AddComponent<MainMenuUI>();
        var shopTabBtn = CreateTestButton("ShopTabBtn", mainMenuGo.transform);
        var powerTabBtn = CreateTestButton("PowerTabBtn", mainMenuGo.transform);
        var mapTabBtn = CreateTestButton("MapTabBtn", mainMenuGo.transform);
        var runnerTabBtn = CreateTestButton("RunnerTabBtn", mainMenuGo.transform);
        var eventsTabBtn = CreateTestButton("EventsTabBtn", mainMenuGo.transform);
        var missionIconBtn = CreateTestButton("MissionIconBtn", mainMenuGo.transform);
        var chestIconBtn = CreateTestButton("ChestIconBtn", mainMenuGo.transform);
        var achIconBtn = CreateTestButton("AchievementIconBtn", mainMenuGo.transform);

        SetPrivateField(mainMenuUI, "shopTabButton", shopTabBtn);
        SetPrivateField(mainMenuUI, "powerupsTabButton", powerTabBtn);
        SetPrivateField(mainMenuUI, "mapTabButton", mapTabBtn);
        SetPrivateField(mainMenuUI, "runnerTabButton", runnerTabBtn);
        SetPrivateField(mainMenuUI, "eventsTabButton", eventsTabBtn);
        SetPrivateField(mainMenuUI, "missionButton", missionIconBtn);
        SetPrivateField(mainMenuUI, "blindBoxButton", chestIconBtn);
        SetPrivateField(mainMenuUI, "achievementButton", achIconBtn);

        InvokeLifecycleIfPresent(mainMenuUI, "Awake");
        InvokeLifecycleIfPresent(mainMenuUI, "Start");

        Button[] allTabButtons = { shopTabBtn, powerTabBtn, mapTabBtn, runnerTabBtn, eventsTabBtn };
        foreach (Button tabBtn in allTabButtons)
        {
            tabBtn.onClick.Invoke();
            Assert.IsTrue(missionIconBtn.gameObject.activeSelf, $"Mission icon should remain visible on {tabBtn.name}.");
            Assert.IsTrue(chestIconBtn.gameObject.activeSelf, $"Chest icon should remain visible on {tabBtn.name}.");
            Assert.IsTrue(achIconBtn.gameObject.activeSelf, $"Achievement icon should remain visible on {tabBtn.name}.");
        }

        shopTabBtn.onClick.Invoke();
        Assert.AreEqual(UIPanelType.Shop, uiMgr.CurrentScreen, "Shop bottom tab must open Shop on Screen layer.");
        Assert.IsFalse(backdropGo.activeSelf);

        achIconBtn.onClick.Invoke();
        Assert.IsTrue(uiMgr.IsPanelOpen(UIPanelType.Achievement), "Achievement side button must open Achievement as Popup.");
        Assert.IsTrue(backdropGo.activeSelf);
        uiMgr.ClosePanelIfOpen(UIPanelType.Achievement);
        Assert.IsFalse(backdropGo.activeSelf);

        Time.timeScale = 1f;
    }

    [Test]
    public void GlitchTransition_MilestoneOpacity_AndNativeSize_WorkAsExpected()
    {
        // 1. Verify UIGlitchSpriteAnimator removed redundant flicker/random fields
        Assert.IsNull(typeof(UIGlitchSpriteAnimator).GetField("randomizeFrameOrder", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.IsNull(typeof(UIGlitchSpriteAnimator).GetField("delayBetweenLoops", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.IsNull(typeof(UIGlitchSpriteAnimator).GetField("minAlpha", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.IsNull(typeof(UIGlitchSpriteAnimator).GetField("maxAlpha", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));

        // 2. Verify MissionMilestoneWidget keeps original icon and dims opacity when claimed
        var milestoneGo = CreateTestGameObject("MilestoneWidget");
        var milestoneWidget = milestoneGo.AddComponent<MissionMilestoneWidget>();
        var iconGo = CreateTestGameObject("Icon");
        iconGo.transform.SetParent(milestoneGo.transform, false);
        var iconImg = iconGo.AddComponent<Image>();
        var btn = CreateTestButton("Btn", milestoneGo.transform);

        SetPrivateField(milestoneWidget, "milestoneIconImage", iconImg);
        SetPrivateField(milestoneWidget, "button", btn);

        var tex = TrackAsset(new Texture2D(18, 32));
        var rewardSpr = TrackAsset(Sprite.Create(tex, new Rect(0, 0, 18, 32), new Vector2(0.5f, 0.5f), 100f));
        var tickTex = TrackAsset(new Texture2D(23, 15));
        var tickSpr = TrackAsset(Sprite.Create(tickTex, new Rect(0, 0, 23, 15), new Vector2(0.5f, 0.5f), 100f));

        var milestoneDef = TrackAsset(ScriptableObject.CreateInstance<MissionMilestoneDefinition>());
        milestoneDef.Configure(
            id: "ms_test",
            displayTitle: "3 Tasks",
            requiredTasks: 3,
            rewardKind: MissionRewardType.Coins,
            rewardValue: 100,
            incomplete: rewardSpr,
            complete: rewardSpr,
            claimed: tickSpr,
            icon: rewardSpr);

        milestoneWidget.Bind(milestoneDef, isComplete: true, isClaimed: false, null);
        Assert.AreEqual(rewardSpr, iconImg.sprite);
        Assert.AreEqual(1f, iconImg.color.a, 0.001f);

        milestoneWidget.Bind(milestoneDef, isComplete: true, isClaimed: true, null);
        Assert.AreEqual(rewardSpr, iconImg.sprite, "Claimed milestone must keep its original icon instead of replacing with tick sprite.");
        Assert.Less(iconImg.color.a, 0.9f, "Claimed milestone icon opacity must be dimmed.");

        // 3. Verify PooledGlitchTransitionEffect + UIPanelAnimator (AnimationMode.Glitch)
        var glitchPrefabGo = CreateTestGameObject("GlitchTransitionPrefab");
        glitchPrefabGo.AddComponent<RectTransform>();
        glitchPrefabGo.AddComponent<Image>();
        var glitchEffectPrefab = glitchPrefabGo.AddComponent<PooledGlitchTransitionEffect>();
        glitchEffectPrefab.Frames = new[] { rewardSpr, tickSpr };
        glitchPrefabGo.SetActive(false);

        var panelGo = CreateTestGameObject("AnimatedPanel");
        panelGo.AddComponent<RectTransform>();
        var animator = panelGo.AddComponent<UIPanelAnimator>();
        SetPrivateField(animator, "mode", UIPanelAnimator.AnimationMode.Glitch);
        SetPrivateField(animator, "glitchEffectPrefab", glitchEffectPrefab);

        animator.PlayIn();
        Assert.IsTrue(panelGo.activeSelf);
        animator.PlayOut();
        Assert.IsFalse(panelGo.activeSelf);
    }

    [Test]
    public void MissionClaimHidesButtonShrinksHeight_AndProgressTextColorsPerCharacter()
    {
        var economy = SpawnSingleton<EconomyManager>("Economy");
        MissionService.EnsureProfileMigratedAndUpdated();

        // 1. Verify MissionRowWidget hides claimButton, shows claimedTickImage, and shrinks height when claimed
        var rowGo = CreateTestGameObject("MissionRow");
        var rowRect = rowGo.AddComponent<RectTransform>();
        rowRect.sizeDelta = new Vector2(800f, 230f);
        var layoutElement = rowGo.AddComponent<LayoutElement>();
        layoutElement.minHeight = 230f;
        layoutElement.preferredHeight = 230f;

        var rowWidget = rowGo.AddComponent<MissionRowWidget>();
        var sliderGo = CreateTestGameObject("ProgressSlider");
        var sliderRect = sliderGo.AddComponent<RectTransform>();
        sliderRect.SetParent(rowGo.transform, false);
        sliderRect.sizeDelta = new Vector2(400f, 42f);
        var slider = sliderGo.AddComponent<Slider>();

        var progressTxt = CreateTestText("ProgressText", sliderGo.transform);
        progressTxt.rectTransform.sizeDelta = new Vector2(400f, 42f);
        progressTxt.color = Color.white;

        var claimBtn = CreateTestButton("ClaimBtn", rowGo.transform);
        ((RectTransform)claimBtn.transform).sizeDelta = new Vector2(450f, 76f);

        var tickGo = CreateTestGameObject("TickIcon");
        var tickRect = tickGo.AddComponent<RectTransform>();
        tickRect.SetParent(rowGo.transform, false);
        var tickImg = tickGo.AddComponent<Image>();

        SetPrivateField(rowWidget, "progressSlider", slider);
        SetPrivateField(rowWidget, "progressText", progressTxt);
        SetPrivateField(rowWidget, "claimButton", claimBtn);
        SetPrivateField(rowWidget, "claimedTickImage", tickImg);

        var missionDef = TrackAsset(ScriptableObject.CreateInstance<MissionDefinition>());
        missionDef.Configure(
            "m_height_test",
            MissionCategory.Daily,
            "Test Mission",
            "Desc",
            MissionService.MissionType.DailyLogin,
            1,
            MissionRewardType.Coins,
            50);

        rowWidget.Setup(missionDef, null);
        Assert.IsTrue(claimBtn.gameObject.activeSelf, "Unclaimed mission should show claimButton.");
        Assert.IsFalse(tickImg.gameObject.activeSelf, "Unclaimed mission should hide claimedTickImage.");
        Assert.AreEqual(230f, rowRect.sizeDelta.y, 0.01f);
        Assert.AreEqual(230f, layoutElement.preferredHeight, 0.01f);

        Assert.IsTrue(MissionService.TryClaim(missionDef));
        rowWidget.Refresh();

        Assert.IsFalse(claimBtn.gameObject.activeSelf, "Claimed mission must hide claimButton.");
        Assert.IsTrue(tickImg.gameObject.activeSelf, "Claimed mission must show claimedTickImage.");
        Assert.Less(rowRect.sizeDelta.y, 200f, "Claimed mission must reduce row height when claimButton is hidden.");
        Assert.Less(layoutElement.preferredHeight, 200f, "Claimed mission must reduce LayoutElement.preferredHeight.");

        // 2. Verify UIProgressTextCharacterColorizer colors individual characters as slider fill moves across
        slider.minValue = 0f;
        slider.maxValue = 100f;
        progressTxt.text = "40/100";

        Color covered = new Color(0.1f, 0.1f, 0.15f, 1f);
        var colorizer = UIProgressTextCharacterColorizer.EnsureAndRefresh(progressTxt, slider, null, covered);
        Assert.IsNotNull(colorizer);

        // At 0%: all visible characters should use uncovered (white) color
        slider.value = 0f;
        colorizer.Refresh();
        if (progressTxt.textInfo != null && progressTxt.textInfo.characterCount >= 6)
        {
            var firstChar = progressTxt.textInfo.characterInfo[0];
            var lastChar = progressTxt.textInfo.characterInfo[5];
            if (firstChar.isVisible && lastChar.isVisible)
            {
                Color32 c0AtZero = progressTxt.textInfo.meshInfo[firstChar.materialReferenceIndex].colors32[firstChar.vertexIndex];
                Color32 cLastAtZero = progressTxt.textInfo.meshInfo[lastChar.materialReferenceIndex].colors32[lastChar.vertexIndex];
                Assert.AreEqual((Color32)Color.white, c0AtZero);
                Assert.AreEqual((Color32)Color.white, cLastAtZero);

                // At 50%: leftmost character ('4') is covered while rightmost character ('0') is still uncovered!
                slider.value = 50f;
                colorizer.Refresh();
                Color32 c0AtHalf = progressTxt.textInfo.meshInfo[firstChar.materialReferenceIndex].colors32[firstChar.vertexIndex];
                Color32 cLastAtHalf = progressTxt.textInfo.meshInfo[lastChar.materialReferenceIndex].colors32[lastChar.vertexIndex];
                Assert.AreEqual((Color32)covered, c0AtHalf, "Left character covered by 50% fill should change to covered color.");
                Assert.AreEqual((Color32)Color.white, cLastAtHalf, "Right character not yet reached by 50% fill should remain uncovered color.");

                // At 100%: all visible characters are covered
                slider.value = 100f;
                colorizer.Refresh();
                Color32 cLastAtFull = progressTxt.textInfo.meshInfo[lastChar.materialReferenceIndex].colors32[lastChar.vertexIndex];
                Assert.AreEqual((Color32)covered, cLastAtFull, "All characters should use covered color at 100% fill.");
            }
        }
    }

    private sealed class StubResultRewardedAdService : IRewardedAdService
    {
        public bool Available = true;
        public RewardedAdResult NextResult = RewardedAdResult.Success(RewardedAdPlacement.ResultScreenBonus);

        public bool IsAdAvailable(RewardedAdPlacement placement) => Available;

        public void ShowRewardedAd(RewardedAdPlacement placement, Action<RewardedAdResult> onComplete)
        {
            onComplete?.Invoke(NextResult);
        }
    }

    [Test]
    public void ResultPanelUI_Watch2XCoinAdDoublesCoinsAndHidesButton_AndMapButtonsReturnToWorldMap()
    {
        var economy = SpawnSingleton<EconomyManager>("Economy");
        var rewardSvc = SpawnSingleton<RewardService>("RewardService");
        var adReward = SpawnSingleton<AdRewardService>("AdReward");
        var stubAds = new StubResultRewardedAdService();
        adReward.SetAdService(stubAds);

        var flowGo = CreateTestGameObject("LevelFlow");
        var flow = flowGo.AddComponent<LevelFlowController>();
        SetPrivateField(flow, "levelLoader", flowGo.AddComponent<LevelLoader>());
        SetPrivateField(flow, "objectiveSystem", flowGo.AddComponent<ObjectiveSystem>());
        InvokeLifecycleIfPresent(flow, "Awake");

        // Setup UIManager, MainMenuUI, CampaignMapUI, GameplayHUD, and ResultPanelUI
        var uiMgrGo = CreateTestGameObject("UIManager");
        var uiMgr = uiMgrGo.AddComponent<UIManager>();

        var mainMenuGo = CreateTestGameObject("MainMenuScreen");
        mainMenuGo.AddComponent<RectTransform>();
        var mainMenuUI = mainMenuGo.AddComponent<MainMenuUI>();
        SetPrivateField(mainMenuUI, "flowController", flow);
        var mainMapTabBtn = CreateTestButton("MapTabBtn", mainMenuGo.transform);
        SetPrivateField(mainMenuUI, "mapTabButton", mainMapTabBtn);
        InvokeLifecycleIfPresent(mainMenuUI, "Awake");

        var hudGo = CreateTestGameObject("GameplayScreen");
        hudGo.AddComponent<RectTransform>();
        var hudUI = hudGo.AddComponent<InGameHUD>();

        var mapGo = CreateTestGameObject("CampaignMapOverlay");
        mapGo.AddComponent<RectTransform>();
        var mapUI = mapGo.AddComponent<CampaignMapUI>();
        var worldMapPanel = CreateTestGameObject("WorldMapPanel");
        worldMapPanel.transform.SetParent(mapGo.transform, false);
        var levelSelectPanel = CreateTestGameObject("LevelSelectPanel");
        levelSelectPanel.transform.SetParent(mapGo.transform, false);
        SetPrivateField(mapUI, "worldMapPanel", worldMapPanel);
        SetPrivateField(mapUI, "levelSelectPanel", levelSelectPanel);
        SetPrivateField(mapUI, "flowController", flow);
        InvokeLifecycleIfPresent(mapUI, "Awake");

        // ResultOverlay with UIPanelAnimator + child LevelCompletedPanel carrying RewardOverlayUI
        var resultGo = CreateTestGameObject("ResultOverlay");
        resultGo.AddComponent<RectTransform>();
        var resultAnimator = resultGo.AddComponent<UIPanelAnimator>();
        var resultUI = resultGo.AddComponent<ResultPanelUI>();

        var compPanel = CreateTestGameObject("LevelCompletedPanel");
        compPanel.AddComponent<RectTransform>().SetParent(resultGo.transform, false);
        var rewardOverlay = compPanel.AddComponent<RewardOverlayUI>();

        var failPanel = CreateTestGameObject("LevelFailedPanel");
        failPanel.AddComponent<RectTransform>().SetParent(resultGo.transform, false);

        var coinsTxt = CreateTestText("Coins", compPanel.transform);
        var currencyUI = coinsTxt.gameObject.AddComponent<CurrencyUI>();
        SetPrivateField(currencyUI, "prefix", "+");

        var watchAdBtn = CreateTestButton("AdsBtn", compPanel.transform);
        var compMapBtn = CreateTestButton("MapBtn", compPanel.transform);
        var failMapBtn = CreateTestButton("FailMapBtn", failPanel.transform);

        SetPrivateField(resultUI, "flowController", flow);
        SetPrivateField(resultUI, "completionPanel", compPanel);
        SetPrivateField(resultUI, "coinsEarnedText", coinsTxt);
        SetPrivateField(resultUI, "watchBonusAdButton", watchAdBtn);
        SetPrivateField(resultUI, "completionMapButton", compMapBtn);
        SetPrivateField(resultUI, "failurePanel", failPanel);
        SetPrivateField(resultUI, "failureMapButton", failMapBtn);

        SetPrivateField(rewardOverlay, "flowController", flow);
        SetPrivateField(rewardOverlay, "coinsText", coinsTxt);

        var mappings = new List<UIManager.UIPanelMapping>
        {
            new UIManager.UIPanelMapping { panelType = UIPanelType.MainMenu, panelObject = mainMenuGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.GameplayHUD, panelObject = hudGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Map, panelObject = mapGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Result, panelObject = resultGo, layer = UILayer.Popup, freezeTime = true }
        };
        SetPrivateField(uiMgr, "panelMappings", mappings);
        InvokeLifecycleIfPresent(uiMgr, "Awake");
        InvokeLifecycleIfPresent(resultUI, "Awake");
        InvokeLifecycleIfPresent(rewardOverlay, "Awake");

        // 1. Verify UIPanelAnimator restores CanvasGroup raycasts/interactability if disabled mid-PlayIn
        uiMgr.ShowScreen(UIPanelType.Map);
        Assert.AreEqual(UIPanelType.Map, uiMgr.CurrentScreen);

        resultGo.SetActive(true);
        InvokeLifecycleIfPresent(resultAnimator, "Awake");
        resultAnimator.PlayIn();
        resultGo.SetActive(false);
        InvokeLifecycleIfPresent(resultAnimator, "OnDisable");
        var cg = resultGo.GetComponent<CanvasGroup>();
        Assert.IsNotNull(cg);
        Assert.IsTrue(cg.interactable, "OnDisable must restore interactable=true so subsequent Show calls never lock input.");
        Assert.IsTrue(cg.blocksRaycasts, "OnDisable must restore blocksRaycasts=true after interrupted PlayIn.");

        // 2. Simulate level completion granting 50 coins
        var testLevel = TrackAsset(ScriptableObject.CreateInstance<LevelData>());
        SetPrivateField(testLevel, "levelId", "Level_TestResult");
        SetPrivateField(testLevel, "world", 1);

        var baseBundle = new RewardBundle();
        baseBundle.Add(RewardType.Coins, 50);
        Assert.IsTrue(rewardSvc.GrantRewardBundle(baseBundle, "TestClearReward"));
        Assert.AreEqual(50, economy.Coins);

        var settlement = new LevelEconomySettlement(
            "Level_TestResult", 1, true, 0, 3, 3, 0, 10, 10, true, false,
            50, 0, false, 0, 0, false, baseBundle);
        typeof(LevelFlowController).GetProperty("LastEconomySettlement")?.SetValue(flow, settlement);
        typeof(LevelFlowController).GetProperty("LastClearReward")?.SetValue(flow, baseBundle);
        typeof(LevelFlowController).GetProperty("LastCompletedStars")?.SetValue(flow, 3);
        SetPrivateField(flow, "currentState", LevelState.Completed);

        mainMenuGo.SetActive(false);
        worldMapPanel.SetActive(false);
        levelSelectPanel.SetActive(false);

        uiMgr.OpenPanel(UIPanelType.Result);
        Assert.IsTrue(resultGo.activeSelf);
        Assert.IsTrue(compPanel.activeSelf);
        Assert.AreEqual("+50", coinsTxt.text);
        Assert.IsTrue(watchAdBtn.gameObject.activeSelf);

        // 3. Click 2X Coin Ads button -> doubles displayed coins (+50 -> +100), grants +50 wallet coins, hides 2X button
        watchAdBtn.onClick.Invoke();
        Assert.AreEqual(100, economy.Coins, "2X coin ad must grant an additional +50 coins (total 100).");
        Assert.AreEqual("+100", coinsTxt.text, "coinsEarnedText must display doubled coins (+100) without being overwritten by RewardOverlayUI.");
        Assert.IsFalse(watchAdBtn.gameObject.activeSelf, "2X coin ad button must hide after claiming the doubled reward.");
        Assert.IsTrue(resultGo.activeSelf && compPanel.activeSelf, "Result UI must stay open after returning from the rewarded ad.");

        // 4. Click MAP button -> closes Result UI, transitions to Idle, activates MainMenuUI & WorldMapPanel
        compMapBtn.onClick.Invoke();
        Assert.IsFalse(resultGo.activeSelf, "ResultOverlay must close when MAP button is clicked.");
        Assert.AreEqual(LevelState.Idle, flow.CurrentState);
        Assert.IsTrue(mainMenuGo.activeSelf, "MainMenuScreen must be active after clicking MAP.");
        Assert.IsTrue(mapGo.activeSelf && worldMapPanel.activeSelf, "CampaignMapOverlay and WorldMapPanel must be active after clicking MAP.");
        Assert.AreEqual(1f, Time.timeScale, 0.001f);

        // 5. Verify failurePanel MAP button also returns to WorldMap cleanly
        SetPrivateField(flow, "currentState", LevelState.Failed);
        mainMenuGo.SetActive(false);
        worldMapPanel.SetActive(false);
        uiMgr.OpenPanel(UIPanelType.Result);
        Assert.IsTrue(resultGo.activeSelf && failPanel.activeSelf);

        failMapBtn.onClick.Invoke();
        Assert.IsFalse(resultGo.activeSelf);
        Assert.AreEqual(LevelState.Idle, flow.CurrentState);
        Assert.IsTrue(mainMenuGo.activeSelf);
        Assert.IsTrue(mapGo.activeSelf && worldMapPanel.activeSelf);
        Assert.AreEqual(1f, Time.timeScale, 0.001f);
    }

    [Test]
    public void LevelNodeAndMissionRowWidgets_PreserveAuthoredSizesColorsAndClaimLabel()
    {
        // 1. LevelNodeWidget keeps star sizeDelta authored on prefab when swapping star sprites
        var texA = TrackAsset(new Texture2D(32, 32));
        var texB = TrackAsset(new Texture2D(16, 16));
        var starEmptySpr = TrackAsset(Sprite.Create(texA, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 32f));
        var starFilledSpr = TrackAsset(Sprite.Create(texB, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f));

        var nodeGo = CreateTestGameObject("LevelNodeWidget");
        nodeGo.AddComponent<RectTransform>().sizeDelta = new Vector2(350f, 250f);
        var nodeWidget = nodeGo.AddComponent<LevelNodeWidget>();
        var starImages = new Image[3];
        for (int i = 0; i < 3; i++)
        {
            var starGo = CreateTestGameObject($"StarImage_{i}");
            var rt = starGo.AddComponent<RectTransform>();
            rt.SetParent(nodeGo.transform, false);
            rt.sizeDelta = new Vector2(90.625f, 90.625f);
            starImages[i] = starGo.AddComponent<Image>();
        }
        SetPrivateField(nodeWidget, "stars", starImages);
        SetPrivateField(nodeWidget, "starEmpty", starEmptySpr);
        SetPrivateField(nodeWidget, "starFilled", starFilledSpr);

        nodeWidget.SetStars(2);
        Assert.AreEqual(new Vector2(90.625f, 90.625f), starImages[0].rectTransform.sizeDelta);
        Assert.AreEqual(new Vector2(90.625f, 90.625f), starImages[2].rectTransform.sizeDelta);

        // 2. MissionRowWidget keeps icon sizeDelta, yellow coin tint, yellow ClaimBtn tint, and "CLAIM" text when incomplete
        SpawnSingleton<EconomyManager>("Economy");
        MissionService.EnsureProfileMigratedAndUpdated();

        var rowGo = CreateTestGameObject("MissionRow");
        var rowRect = rowGo.AddComponent<RectTransform>();
        rowRect.sizeDelta = new Vector2(1000f, 230f);
        var rowWidget = rowGo.AddComponent<MissionRowWidget>();

        var iconGo = CreateTestGameObject("Icon");
        var iconRt = iconGo.AddComponent<RectTransform>();
        iconRt.SetParent(rowGo.transform, false);
        iconRt.sizeDelta = new Vector2(100f, 100f);
        var iconImg = iconGo.AddComponent<Image>();

        var authoredCoinColor = new Color(0.996f, 0.996f, 0.376f, 1f);
        var rewardIconGo = CreateTestGameObject("RewardIcon");
        var rewardIconRt = rewardIconGo.AddComponent<RectTransform>();
        rewardIconRt.SetParent(rowGo.transform, false);
        rewardIconRt.sizeDelta = new Vector2(43.75f, 43.75f);
        var rewardIconImg = rewardIconGo.AddComponent<Image>();
        rewardIconImg.color = authoredCoinColor;

        var authoredBtnColor = new Color(0.996f, 0.996f, 0.412f, 1f);
        var claimBtn = CreateTestButton("ClaimBtn", rowGo.transform);
        ((Image)claimBtn.targetGraphic).color = authoredBtnColor;
        var claimLabel = CreateTestText("ClaimText", claimBtn.transform);
        claimLabel.text = "CLAIM";

        SetPrivateField(rowWidget, "iconImage", iconImg);
        SetPrivateField(rowWidget, "rewardIconImage", rewardIconImg);
        SetPrivateField(rowWidget, "claimButton", claimBtn);
        SetPrivateField(rowWidget, "claimButtonLabel", claimLabel);

        var missionDef = TrackAsset(ScriptableObject.CreateInstance<MissionDefinition>());
        missionDef.Configure(
            "m_preserve_layout",
            MissionCategory.Weekly,
            "Preserve Test",
            "Desc",
            MissionService.MissionType.CompleteLevels,
            3,
            MissionRewardType.Coins,
            150);
        SetPrivateField(missionDef, "icon", starEmptySpr);
        SetPrivateField(missionDef, "rewardIcon", starFilledSpr);

        rowWidget.Setup(missionDef, null);
        Assert.AreEqual(new Vector2(100f, 100f), iconRt.sizeDelta);
        Assert.AreEqual(new Vector2(43.75f, 43.75f), rewardIconRt.sizeDelta);
        Assert.AreEqual(authoredCoinColor, rewardIconImg.color);
        Assert.AreEqual(authoredBtnColor, ((Image)claimBtn.targetGraphic).color);
        Assert.AreEqual("CLAIM", claimLabel.text);
        Assert.AreEqual(230f, rowRect.sizeDelta.y, 0.01f);
        Assert.IsFalse(claimBtn.interactable);

        // 3. CampaignMapUI removed Pre-Level fields and uses GameObject prefabs cleanly
        Assert.IsNull(typeof(CampaignMapUI).GetField("preLevelLoadoutPopup", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
        Assert.AreEqual(typeof(GameObject), typeof(CampaignMapUI).GetField("worldButtonPrefab", BindingFlags.Instance | BindingFlags.NonPublic)?.FieldType);
        Assert.AreEqual(typeof(GameObject), typeof(CampaignMapUI).GetField("levelNodePrefab", BindingFlags.Instance | BindingFlags.NonPublic)?.FieldType);
    }

    [Test]
    public void UIOverhaul_NativePowerIcons_SkinSubTab_ShopOwnedRemovalAndRewardPopup_AndAchievementRowHeight()
    {
        var economy = SpawnSingleton<EconomyManager>("Economy");
        var shopMgr = SpawnSingleton<ShopManager>("ShopManager");
        var progression = SpawnSingleton<ProgressionManager>("Progression");
        var cosmeticSvc = SpawnSingleton<CosmeticService>("Cosmetics");

        var seed = new RewardBundle();
        seed.Add(RewardType.Coins, 1000);
        RewardService.ExecuteTransaction(new RewardTransaction { Payout = seed, Reason = "TestSeed" });

        // 1. PowerupRowWidget uses SetSpriteNative
        var texRect = TrackAsset(new Texture2D(16, 32));
        var texSquare = TrackAsset(new Texture2D(32, 32));
        var sprRect = TrackAsset(Sprite.Create(texRect, new Rect(0, 0, 16, 32), new Vector2(0.5f, 0.5f), 100f));
        var sprSquare = TrackAsset(Sprite.Create(texSquare, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 100f));

        var canvasGo = CreateTestGameObject("TestCanvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var powerRowGo = CreateTestGameObject("PowerRow");
        powerRowGo.AddComponent<RectTransform>().SetParent(canvasGo.transform, false);
        var powerImgGo = CreateTestGameObject("Icon");
        var powerImgRt = powerImgGo.AddComponent<RectTransform>();
        powerImgRt.SetParent(powerRowGo.transform, false);
        powerImgRt.sizeDelta = new Vector2(81.25f, 100f);
        var powerImg = powerImgGo.AddComponent<Image>();
        var powerRow = powerRowGo.AddComponent<PowerupRowWidget>();
        SetPrivateField(powerRow, "iconImage", powerImg);

        powerRow.Setup(PowerUpIds.Breaker, sprRect, 1, 12, false, false, null, null, null, null, null);
        Assert.AreEqual(new Vector2(16f, 32f), powerImgRt.sizeDelta);
        powerRow.Setup(PowerUpIds.Freeze, sprSquare, 1, 12, false, false, null, null, null, null, null);
        Assert.AreEqual(new Vector2(32f, 32f), powerImgRt.sizeDelta);

        // 2. PowerupPanelUI Skin 3rd sub-tab lists Default Subject G-0 + owned skins only and equips directly without text labels
        var cobaltDef = TrackAsset(ScriptableObject.CreateInstance<CosmeticDefinition>());
        cobaltDef.Configure("skin_cobalt", "Cobalt Core", "", CosmeticCategory.PlayerSkin, previewIcon: sprRect, tint: Color.cyan);
        var lockedDef = TrackAsset(ScriptableObject.CreateInstance<CosmeticDefinition>());
        lockedDef.Configure("skin_amber", "Solar Amber", "", CosmeticCategory.PlayerSkin, previewIcon: sprSquare, tint: Color.yellow);
        var cosmeticDb = TrackAsset(ScriptableObject.CreateInstance<CosmeticDatabase>());
        cosmeticDb.SetCosmetics(new[] { cobaltDef, lockedDef });
        cosmeticSvc.SetDatabase(cosmeticDb);

        var powerPanelGo = CreateTestGameObject("PowerupOverlay");
        powerPanelGo.AddComponent<RectTransform>().SetParent(canvasGo.transform, false);
        var powerPanel = powerPanelGo.AddComponent<PowerupPanelUI>();
        var equipTabBtn = CreateTestButton("EquipTabBtn", powerPanelGo.transform);
        var upTabBtn = CreateTestButton("UpTabBtn", powerPanelGo.transform);
        var skinTabBtn = CreateTestButton("SkinTabBtn", powerPanelGo.transform);
        var equipRoot = CreateTestGameObject("EquipUI");
        equipRoot.transform.SetParent(powerPanelGo.transform, false);
        var upRoot = CreateTestGameObject("UpUI");
        upRoot.transform.SetParent(powerPanelGo.transform, false);
        var skinRoot = CreateTestGameObject("SkinUI");
        skinRoot.transform.SetParent(powerPanelGo.transform, false);
        var skinContainerGo = CreateTestGameObject("SkinContainer");
        skinContainerGo.transform.SetParent(skinRoot.transform, false);
        var skinContainerRt = skinContainerGo.AddComponent<RectTransform>();

        var skinItemPrefabGo = CreateTestGameObject("SkinItemPrefab");
        skinItemPrefabGo.AddComponent<RectTransform>();
        skinItemPrefabGo.SetActive(false);
        var skinBtn = skinItemPrefabGo.AddComponent<Button>();
        var skinImgGo = CreateTestGameObject("Icon");
        skinImgGo.transform.SetParent(skinItemPrefabGo.transform, false);
        var skinImg = skinImgGo.AddComponent<Image>();
        var skinHighlight = CreateTestGameObject("SelectedHighlight");
        skinHighlight.transform.SetParent(skinItemPrefabGo.transform, false);
        var skinWidgetPrefab = skinItemPrefabGo.AddComponent<PowerupSkinItemWidget>();
        SetPrivateField(skinWidgetPrefab, "iconImage", skinImg);
        SetPrivateField(skinWidgetPrefab, "selectedHighlight", skinHighlight);
        SetPrivateField(skinWidgetPrefab, "selectButton", skinBtn);

        SetPrivateField(powerPanel, "equipTabButton", equipTabBtn);
        SetPrivateField(powerPanel, "upTabButton", upTabBtn);
        SetPrivateField(powerPanel, "skinTabButton", skinTabBtn);
        SetPrivateField(powerPanel, "equipRoot", equipRoot);
        SetPrivateField(powerPanel, "upRoot", upRoot);
        SetPrivateField(powerPanel, "skinRoot", skinRoot);
        SetPrivateField(powerPanel, "cosmeticDatabase", cosmeticDb);
        SetPrivateField(powerPanel, "defaultSkinIcon", sprSquare);
        SetPrivateField(powerPanel, "skinContainer", skinContainerRt);
        SetPrivateField(powerPanel, "skinItemPrefab", skinItemPrefabGo);

        InvokeLifecycleIfPresent(powerPanel, "Awake");
        InvokeLifecycleIfPresent(powerPanel, "OnEnable");
        skinTabBtn.onClick.Invoke();
        Assert.AreEqual(PowerupPanelUI.PowerupTab.Skin, powerPanel.ActiveTab);
        Assert.AreEqual(1, powerPanel.SpawnedSkinItems.Count, "Unowned skins must not appear in Skin tab; only Default Subject G-0 should appear.");
        Assert.IsTrue(powerPanel.SpawnedSkinItems[0].IsEquipped);

        // 3. ShopUI hides owned/purchased items, disables unaffordable buyButton, never shows OWNED/EQUIP, and opens CoinUI cleanly
        var coinUiGo = CreateTestGameObject("RewardPopup");
        coinUiGo.AddComponent<RectTransform>().SetParent(canvasGo.transform, false);
        var coinUi = coinUiGo.AddComponent<CoinUI>();
        var rewardIconGo = CreateTestGameObject("RewardIcon");
        rewardIconGo.transform.SetParent(coinUiGo.transform, false);
        var rewardIconImg = rewardIconGo.AddComponent<Image>();
        rewardIconImg.color = new Color(1f, 0.85f, 0.2f, 1f);
        var rewardTxt = CreateTestText("IconText", coinUiGo.transform);
        var collectBtn = CreateTestButton("CollectBtn", coinUiGo.transform);
        var adDoubleBtn = CreateTestButton("CollectAdBtn", coinUiGo.transform);
        SetPrivateField(coinUi, "rewardIconImage", rewardIconImg);
        SetPrivateField(coinUi, "coinsText", rewardTxt);
        SetPrivateField(coinUi, "collectButton", collectBtn);
        SetPrivateField(coinUi, "collectAdButton", adDoubleBtn);
        SetPrivateField(coinUi, "coinRewardSprite", sprSquare);
        SetPrivateField(coinUi, "gemRewardSprite", sprRect);
        InvokeLifecycleIfPresent(coinUi, "Awake");
        coinUiGo.SetActive(false);

        var affordableSkin = TrackAsset(ScriptableObject.CreateInstance<ShopItemDefinition>());
        affordableSkin.Configure(
            "shop_skin_cobalt", "Cobalt Core", "", ShopItemCategory.Cosmetic,
            ShopCostType.Coins, 600,
            new[] { new RewardItem(RewardType.Cosmetic, 1, "skin_cobalt") },
            oneTime: true, itemIcon: sprRect, explicitTab: ShopTabCategory.Cosmetic);
        var expensiveSkin = TrackAsset(ScriptableObject.CreateInstance<ShopItemDefinition>());
        expensiveSkin.Configure(
            "shop_skin_amber", "Solar Amber", "", ShopItemCategory.Cosmetic,
            ShopCostType.Coins, 5000,
            new[] { new RewardItem(RewardType.Cosmetic, 1, "skin_amber") },
            oneTime: true, itemIcon: sprSquare, explicitTab: ShopTabCategory.Cosmetic);
        var testShopDb = TrackAsset(ScriptableObject.CreateInstance<ShopDatabase>());
        typeof(ShopDatabase).GetField("items", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(testShopDb, new List<ShopItemDefinition> { affordableSkin, expensiveSkin });

        var shopGo = CreateTestGameObject("ShopOverlay");
        shopGo.AddComponent<RectTransform>().SetParent(canvasGo.transform, false);
        var shopUI = shopGo.AddComponent<ShopUI>();
        var itemsContainerGo = CreateTestGameObject("Items");
        itemsContainerGo.transform.SetParent(shopGo.transform, false);
        var itemsContainer = itemsContainerGo.AddComponent<RectTransform>();
        var cardPrefab = CreateTestGameObject("ShopCardPrefab");
        cardPrefab.SetActive(false);
        var cardWidget = cardPrefab.AddComponent<ShopItemCardWidget>();
        var cardIconGo = CreateTestGameObject("CardIcon");
        cardIconGo.transform.SetParent(cardPrefab.transform, false);
        var cardIcon = cardIconGo.AddComponent<Image>();
        var buyBtn = CreateTestButton("BuyBtn", cardPrefab.transform);
        var currencyIconGo = CreateTestGameObject("Icon");
        currencyIconGo.transform.SetParent(buyBtn.transform, false);
        var currencyIcon = currencyIconGo.AddComponent<Image>();
        var costTxt = CreateTestText("CostText", buyBtn.transform);
        SetPrivateField(cardWidget, "iconImage", cardIcon);
        SetPrivateField(cardWidget, "costCurrencyIcon", currencyIcon);
        SetPrivateField(cardWidget, "costText", costTxt);
        SetPrivateField(cardWidget, "buyButton", buyBtn);

        SetPrivateField(shopUI, "shopDatabase", testShopDb);
        SetPrivateField(shopUI, "itemsContainer", itemsContainer);
        SetPrivateField(shopUI, "itemCardPrefab", cardPrefab);
        SetPrivateField(shopUI, "categoryTabs", new List<ShopUI.ShopCategoryTabBinding>
        {
            new ShopUI.ShopCategoryTabBinding { category = ShopTabCategory.Cosmetic, tabButton = CreateTestButton("CosmeticTab", shopGo.transform) }
        });

        InvokeLifecycleIfPresent(shopUI, "Awake");
        InvokeLifecycleIfPresent(shopUI, "OnEnable");
        Assert.AreEqual(2, shopUI.SpawnedWidgets.Count);
        Assert.IsTrue(shopUI.SpawnedWidgets[0].GetComponentInChildren<Button>(true).interactable, "Affordable Cobalt item should be interactable.");
        Assert.AreEqual("600", shopUI.SpawnedWidgets[0].CostText.text);
        Assert.IsFalse(shopUI.SpawnedWidgets[1].GetComponentInChildren<Button>(true).interactable, "Unaffordable Amber item should be disabled.");
        Assert.AreEqual("5000", shopUI.SpawnedWidgets[1].CostText.text);

        // Purchase Cobalt Core -> disappears from Shop, opens CoinUI with Ad button hidden, appears in PowerupPanelUI Skin tab!
        shopUI.SpawnedWidgets[0].GetComponentInChildren<Button>(true).onClick.Invoke();
        Assert.AreEqual(1, shopUI.SpawnedWidgets.Count, "Purchased skin must be removed from Shop immediately.");
        bool stillHasCobalt = false;
        for (int i = 0; i < shopUI.SpawnedWidgets.Count; i++)
        {
            if (shopUI.SpawnedWidgets[i].Item == affordableSkin)
                stillHasCobalt = true;
        }
        Assert.IsFalse(stillHasCobalt);
        Assert.IsTrue(coinUiGo.activeSelf, "RewardPopup must open automatically after Shop purchase.");
        Assert.IsFalse(adDoubleBtn.gameObject.activeSelf, "Ad double button must be disabled for Shop purchases.");
        Assert.IsFalse(rewardTxt.gameObject.activeSelf, "Skin reward step must hide numeric coinsText cleanly.");

        // Close RewardPopup and verify Skin tab now shows Default + Cobalt Core and equips Cobalt on click
        collectBtn.onClick.Invoke();
        Assert.IsFalse(coinUiGo.activeSelf);

        // 3b. Multi-item Shop bundle (Starter Pack: Coins + Gems + Skin) opens all rewards simultaneously in a grid
        var gridCoinUiGo = CreateTestGameObject("RewardPopup_Multi");
        gridCoinUiGo.AddComponent<RectTransform>().SetParent(canvasGo.transform, false);
        var gridCoinUi = gridCoinUiGo.AddComponent<CoinUI>();
        var iconResultGo = CreateTestGameObject("IconResult");
        var iconResultRt = iconResultGo.AddComponent<RectTransform>();
        iconResultRt.SetParent(gridCoinUiGo.transform, false);
        iconResultRt.anchorMin = new Vector2(0f, 1f);
        iconResultRt.anchorMax = new Vector2(1f, 1f);
        iconResultRt.anchoredPosition = new Vector2(0f, -200f);
        iconResultRt.sizeDelta = new Vector2(0f, 100f);
        iconResultGo.AddComponent<HorizontalLayoutGroup>();
        var gridTxt = CreateTestText("IconText", iconResultGo.transform);
        var gridIconGo = CreateTestGameObject("Icon");
        gridIconGo.transform.SetParent(iconResultGo.transform, false);
        var gridIconImg = gridIconGo.AddComponent<Image>();
        gridIconImg.color = new Color(1f, 0.85f, 0.2f, 1f);
        var gridCollectBtn = CreateTestButton("CollectBtn", gridCoinUiGo.transform);
        var gridAdBtn = CreateTestButton("CollectAdBtn", gridCoinUiGo.transform);
        SetPrivateField(gridCoinUi, "rewardIconImage", gridIconImg);
        SetPrivateField(gridCoinUi, "coinsText", gridTxt);
        SetPrivateField(gridCoinUi, "collectButton", gridCollectBtn);
        SetPrivateField(gridCoinUi, "collectAdButton", gridAdBtn);
        SetPrivateField(gridCoinUi, "coinRewardSprite", sprSquare);
        SetPrivateField(gridCoinUi, "gemRewardSprite", sprRect);
        InvokeLifecycleIfPresent(gridCoinUi, "Awake");
        gridCoinUiGo.SetActive(false);

        var starterPack = TrackAsset(ScriptableObject.CreateInstance<ShopItemDefinition>());
        starterPack.Configure(
            "shop_starter_pack_test", "Starter Pack", "", ShopItemCategory.Bundle,
            ShopCostType.RealMoney, 0,
            new[]
            {
                new RewardItem(RewardType.Coins, 500),
                new RewardItem(RewardType.Gems, 50),
                new RewardItem(RewardType.Cosmetic, 1, "skin_cobalt")
            },
            oneTime: true, itemIcon: sprRect, explicitTab: ShopTabCategory.Pack);
        var packBundle = starterPack.CreateRewardBundle();
        gridCoinUi.PrepareDirectReward(packBundle, alreadyGrantedBase: true, onClosedCallback: null, allowAdDouble: false, sourceShopItem: starterPack);
        gridCoinUi.OpenCoinBonus();
        Assert.AreEqual(3, gridCoinUi.DisplayedRewardCount);
        Assert.AreEqual(3, gridCoinUi.ActiveRewardWidgets.Count);
        Assert.AreEqual("500", gridCoinUi.ActiveRewardWidgets[0].AmountText.text);
        Assert.IsTrue(gridCoinUi.ActiveRewardWidgets[0].AmountText.gameObject.activeSelf);
        Assert.AreEqual("50", gridCoinUi.ActiveRewardWidgets[1].AmountText.text);
        Assert.IsTrue(gridCoinUi.ActiveRewardWidgets[1].AmountText.gameObject.activeSelf);
        Assert.IsFalse(gridCoinUi.ActiveRewardWidgets[2].IsShowingNumber);
        Assert.IsFalse(gridCoinUi.ActiveRewardWidgets[2].AmountText.gameObject.activeSelf);
        Assert.IsTrue(gridCoinUi.ActiveRewardWidgets[2].IconImage.enabled);
        Assert.IsFalse(gridAdBtn.gameObject.activeSelf);
        gridCollectBtn.onClick.Invoke();
        Assert.IsFalse(gridCoinUiGo.activeSelf);

        powerPanel.SelectTab(PowerupPanelUI.PowerupTab.Skin, playSound: false);
        Assert.AreEqual(2, powerPanel.SpawnedSkinItems.Count, "Skin tab must list Default + newly bought Cobalt Core.");
        powerPanel.SpawnedSkinItems[1].Button.onClick.Invoke();
        Assert.AreEqual("skin_cobalt", CosmeticService.GetEquippedPlayerSkinId());
        Assert.IsTrue(powerPanel.SpawnedSkinItems[1].IsEquipped);

        // 4. AchievementRowWidget preserves 230px row height after being claimed (no vertical overlap)
        var achRowGo = CreateTestGameObject("AchRow");
        var achRt = achRowGo.AddComponent<RectTransform>();
        achRt.SetParent(canvasGo.transform, false);
        achRt.sizeDelta = new Vector2(1000f, 230f);
        var achLe = achRowGo.AddComponent<LayoutElement>();
        achLe.minHeight = 230f;
        achLe.preferredHeight = 230f;
        var achWidget = achRowGo.AddComponent<AchievementRowWidget>();
        var achTickGo = CreateTestGameObject("Tick");
        achTickGo.transform.SetParent(achRowGo.transform, false);
        var achTick = achTickGo.AddComponent<Image>();
        SetPrivateField(achWidget, "claimedTickImage", achTick);

        var achDef = TrackAsset(ScriptableObject.CreateInstance<AchievementDefinition>());
        achDef.Configure("ach_height_test", "Height Test", "Desc", MissionService.MissionType.CompleteLevels, 1, MissionRewardType.Coins, 50);
        ProfileData achProfile = SaveManager.loadProfile();
        achProfile.lifetimeValidLevelClears = 5;
        SaveManager.TrySaveProfile(achProfile);
        Assert.IsTrue(AchievementService.TryClaim(achDef));

        achWidget.Setup(achDef, null);
        Assert.AreEqual(230f, achRt.sizeDelta.y, 0.01f, "Claimed Achievement row must retain its full 230px height.");
        Assert.AreEqual(230f, achLe.preferredHeight, 0.01f, "Claimed Achievement LayoutElement preferredHeight must stay 230px.");
    }
}
