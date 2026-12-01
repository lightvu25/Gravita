using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class MainMenuUI : MonoBehaviour, IUIPanel
{
    private enum Tab { Shop, Powerups, Map, Runner, Event }

    [Header("System References")]
    [SerializeField] private RunnerUI runnerUI;
    [SerializeField] private LevelFlowController flowController;

    [Header("Header")]
    [Tooltip("Displays the current number level of the player.")]
    [SerializeField] private TMP_Text levelText;
    [Tooltip("Optional Slider for the player's EXP progression bar (0..1).")]
    [SerializeField] private Slider expProgressSlider;
    [Tooltip("Optional Filled Image for the player's EXP progression bar.")]
    [SerializeField] private Image expFillImage;
    [Tooltip("Optional text displaying current EXP / required EXP (e.g. '50 / 100').")]
    [SerializeField] private TMP_Text expText;
    [SerializeField] private TMP_Text coinsText;
    [SerializeField] private TMP_Text gemsText;

    [Header("Tab Bar")]
    // Preserves legacy AchievementTabBtn reference while moving Shop into the primary 5-tab bar.
    [FormerlySerializedAs("achievementTabButton")]
    [FormerlySerializedAs("eventTabButton")]
    [SerializeField] private Button shopTabButton;
    [SerializeField] private Button powerupsTabButton;
    [SerializeField] private Button mapTabButton;
    [SerializeField] private Button runnerTabButton;
    [FormerlySerializedAs("multiplayerTabButton")]
    [SerializeField] private Button eventsTabButton;

    [SerializeField] private float selectedTabWidth = 180f;
    [SerializeField] private float selectedTabHeight = 180f;
    [SerializeField] private float tabScaleTweenDuration = 0.2f;

    [Header("Buttons")]
    [SerializeField] private Button settingButton;
    [SerializeField] private Button missionButton;
    [SerializeField] private Button blindBoxButton;
    [SerializeField] private Button achievementButton;

    [Header("Optional Animation")]
    [SerializeField] private UIPanelAnimator panelAnimator;

    private Tab currentTab = Tab.Map;
    private readonly Dictionary<Button, Vector2> defaultTabSizes = new Dictionary<Button, Vector2>();
    private bool buttonsBound;
    private bool hasSelectedTabOnce;
    private bool economySubscribed;
    private bool progressionSubscribed;
    private bool uiManagerSubscribed;
    private bool blindBoxSubscribed;

    private UIPanelAnimator PanelAnimator => panelAnimator;

    private void Awake()
    {
        if (flowController == null)
            flowController = LevelFlowController.ResolveInstance();

        BindButtons();
        SubscribeBlindBoxState();

        if (runnerUI != null)
            runnerUI.OnRunnerClosed += HandleRunnerClosed;

        if (EconomyManager.Instance != null)
        {
            EconomyManager.Instance.OnCoinsChanged += UpdateCoins;
            EconomyManager.Instance.OnGemsChanged += UpdateGems;
            economySubscribed = true;
        }

        if (flowController != null)
            flowController.OnStateChanged += HandleStateChanged;
    }

    private void OnEnable()
    {
        SubscribeBlindBoxState();
        UpdateSideButtonsVisibility();
    }

    private void SubscribeBlindBoxState()
    {
        if (blindBoxSubscribed) return;
        BlindBoxService.OnDailyBoxStateChanged -= HandleDailyBoxStateChanged;
        BlindBoxService.OnDailyBoxStateChanged += HandleDailyBoxStateChanged;
        blindBoxSubscribed = true;
    }

    private void HandleDailyBoxStateChanged()
    {
        UpdateSideButtonsVisibility();
    }

    private void OnDestroy()
    {
        UnbindButtons();

        if (runnerUI != null)
            runnerUI.OnRunnerClosed -= HandleRunnerClosed;

        if (economySubscribed && EconomyManager.Instance != null)
        {
            EconomyManager.Instance.OnCoinsChanged -= UpdateCoins;
            EconomyManager.Instance.OnGemsChanged -= UpdateGems;
            economySubscribed = false;
        }

        if (flowController != null)
            flowController.OnStateChanged -= HandleStateChanged;

        if (progressionSubscribed && ProgressionManager.Instance != null)
        {
            ProgressionManager.Instance.OnProgressionChanged -= RefreshHeader;
            ProgressionManager.Instance.OnPlayerExpChanged -= HandleExpChanged;
            progressionSubscribed = false;
        }

        if (uiManagerSubscribed && UIManager.Instance != null)
        {
            UIManager.Instance.OnScreenChanged -= HandleScreenChanged;
            UIManager.Instance.OnPopupStackChanged -= HandlePopupStackChanged;
            uiManagerSubscribed = false;
        }

        if (blindBoxSubscribed)
        {
            BlindBoxService.OnDailyBoxStateChanged -= HandleDailyBoxStateChanged;
            blindBoxSubscribed = false;
        }
    }

    private void BindButtons()
    {
        if (buttonsBound) return;
        buttonsBound = true;

        if (shopTabButton != null) shopTabButton.onClick.AddListener(OnShopTabClicked);
        if (powerupsTabButton != null) powerupsTabButton.onClick.AddListener(OnPowerupsTabClicked);
        if (mapTabButton != null) mapTabButton.onClick.AddListener(OnMapTabClicked);
        if (runnerTabButton != null) runnerTabButton.onClick.AddListener(OnRunnerTabClicked);
        if (eventsTabButton != null) eventsTabButton.onClick.AddListener(OnEventTabClicked);
        if (settingButton != null) settingButton.onClick.AddListener(OnSettingClicked);
        if (missionButton != null) missionButton.onClick.AddListener(OnMissionClicked);
        if (blindBoxButton != null) blindBoxButton.onClick.AddListener(OnBlindBoxClicked);
        if (achievementButton != null) achievementButton.onClick.AddListener(OnAchievementClicked);
    }

    private void UnbindButtons()
    {
        if (!buttonsBound) return;
        buttonsBound = false;

        if (shopTabButton != null) shopTabButton.onClick.RemoveListener(OnShopTabClicked);
        if (powerupsTabButton != null) powerupsTabButton.onClick.RemoveListener(OnPowerupsTabClicked);
        if (mapTabButton != null) mapTabButton.onClick.RemoveListener(OnMapTabClicked);
        if (runnerTabButton != null) runnerTabButton.onClick.RemoveListener(OnRunnerTabClicked);
        if (eventsTabButton != null) eventsTabButton.onClick.RemoveListener(OnEventTabClicked);
        if (settingButton != null) settingButton.onClick.RemoveListener(OnSettingClicked);
        if (missionButton != null) missionButton.onClick.RemoveListener(OnMissionClicked);
        if (blindBoxButton != null) blindBoxButton.onClick.RemoveListener(OnBlindBoxClicked);
        if (achievementButton != null) achievementButton.onClick.RemoveListener(OnAchievementClicked);
    }

    public void Show()
    {
        if (PanelAnimator != null) PanelAnimator.PlayIn();
        else gameObject.SetActive(true);

        if (flowController == null || flowController.CurrentState == LevelState.Idle)
        {
            if (UIManager.Instance != null && UIManager.Instance.IsPanelRegistered(UIPanelType.GameplayHUD))
                UIManager.Instance.GetPanel<InGameHUD>(UIPanelType.GameplayHUD)?.Hide();
            SelectTab(currentTab);
        }
        else
            RefreshHeader();
    }

    public void ReturnToMapTab() => SelectTab(Tab.Map);

    public void Hide()
    {
        if (flowController != null && flowController.CurrentState == LevelState.Idle)
            return;

        if (UIManager.Instance != null)
        {
            UIManager.Instance.CloseAllPopups();
            UIManager.Instance.CloseActiveScreen();
        }

        if (PanelAnimator != null && gameObject.activeInHierarchy) PanelAnimator.PlayOut(FinishHide);
        else FinishHide();
    }

    private void FinishHide()
    {
        hasSelectedTabOnce = false;
        gameObject.SetActive(false);
    }

    private void Start()
    {
        bool showMenu = flowController == null || flowController.CurrentState == LevelState.Idle;
        if (!economySubscribed && EconomyManager.Instance != null)
        {
            EconomyManager.Instance.OnCoinsChanged += UpdateCoins;
            EconomyManager.Instance.OnGemsChanged += UpdateGems;
            economySubscribed = true;
        }
        if (!progressionSubscribed && ProgressionManager.Instance != null)
        {
            ProgressionManager.Instance.OnProgressionChanged += RefreshHeader;
            ProgressionManager.Instance.OnPlayerExpChanged += HandleExpChanged;
            progressionSubscribed = true;
        }
        if (!uiManagerSubscribed && UIManager.Instance != null)
        {
            UIManager.Instance.OnScreenChanged += HandleScreenChanged;
            UIManager.Instance.OnPopupStackChanged += HandlePopupStackChanged;
            uiManagerSubscribed = true;
        }

        gameObject.SetActive(showMenu);
        if (showMenu)
        {
            if (!ConsumePendingMenuReturnIfAny())
                SelectTab(currentTab);
        }

        UpdateSideButtonsVisibility();
        RefreshHeader();

        if (showMenu)
            BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.M3_MainMenuInteractive);
    }

    public bool ConsumePendingMenuReturnIfAny()
    {
        if (!GameplaySessionContext.TryConsumeMenuReturn(out MenuReturnRequest returnReq))
            return false;

        switch (returnReq.Destination)
        {
            case MenuReturnDestination.Runner:
                SelectTab(Tab.Runner);
                break;

            case MenuReturnDestination.EventDetail:
                SelectTab(Tab.Event);
                GameEventDefinition targetEvent = ResolveReturningEvent(returnReq);
                if (targetEvent != null && EventService.IsEventActive(targetEvent))
                {
                    EventDetailPopupUI detailPopup = UIManager.Instance?.GetPanel<EventDetailPopupUI>(UIPanelType.EventDetail);
                    detailPopup?.BindEvent(targetEvent);
                    if (UIManager.Instance != null && UIManager.Instance.IsPanelRegistered(UIPanelType.EventDetail))
                        UIManager.Instance.PushPopup(UIPanelType.EventDetail);
                    else
                        detailPopup?.Show();
                }
                else
                {
                    UIManager.Instance?.GetPanel<EventPanelUI>(UIPanelType.Event)?.RefreshBanners();
                }

                if (returnReq.PendingEventCompletionBonus != null && !returnReq.PendingEventCompletionBonus.IsEmpty)
                    CoinUI.TryShowRewardPopup(returnReq.PendingEventCompletionBonus, alreadyGrantedBase: true);
                break;

            default:
                SelectTab(Tab.Map);
                break;
        }

        UpdateSideButtonsVisibility();
        return true;
    }

    private static GameEventDefinition ResolveReturningEvent(in MenuReturnRequest returnReq)
    {
        if (returnReq.ReturningEvent != null)
            return returnReq.ReturningEvent;

        if (string.IsNullOrEmpty(returnReq.ReturningEventId))
            return null;

        EventPanelUI eventPanel = UIManager.Instance?.GetPanel<EventPanelUI>(UIPanelType.Event);
        EventDatabase eventDb = eventPanel != null ? eventPanel.EventDatabase : null;
        if (eventDb == null || eventDb.Events == null)
            return null;

        for (int i = 0; i < eventDb.Events.Count; i++)
        {
            GameEventDefinition candidate = eventDb.Events[i];
            if (candidate != null && string.Equals(candidate.EventId, returnReq.ReturningEventId, System.StringComparison.Ordinal))
                return candidate;
        }

        return null;
    }

    // ─────────────────────────────────────────────────────────────
    //  Tab selection (Screen Layer)
    // ─────────────────────────────────────────────────────────────

    private void OnMapTabClicked() => OnBottomTabClicked(Tab.Map);

    private void OnRunnerTabClicked() => OnBottomTabClicked(Tab.Runner);

    private void OnPowerupsTabClicked() => OnBottomTabClicked(Tab.Powerups);

    private void OnShopTabClicked() => OnBottomTabClicked(Tab.Shop);

    private void OnEventTabClicked() => OnBottomTabClicked(Tab.Event);

    private void OnBottomTabClicked(Tab tab)
    {
        if (IsAlreadyOnActiveTab(tab))
            return;

        GameHaptics.Play(HapticEvent.UISelect);
        SelectTab(tab, playSound: true);
    }

    private bool IsAlreadyOnActiveTab(Tab tab)
    {
        if (!hasSelectedTabOnce || currentTab != tab || !gameObject.activeInHierarchy)
            return false;

        if (UIManager.Instance != null)
        {
            if (UIManager.Instance.IsAnyPopupOpen)
                return false;

            UIPanelType targetPanel = TabToPanelType(tab);
            if (targetPanel != UIPanelType.None && UIManager.Instance.IsPanelRegistered(targetPanel))
            {
                if (UIManager.Instance.CurrentScreen != targetPanel)
                    return false;

                IUIPanel panel = UIManager.Instance.GetPanel<IUIPanel>(targetPanel);
                if (panel is Component comp && comp != null && !comp.gameObject.activeInHierarchy)
                    return false;
            }
        }

        return true;
    }

    private void SelectTab(Tab tab, bool playSound = false)
    {
        currentTab = tab;
        hasSelectedTabOnce = true;

        if (playSound)
            UIAudio.Play(UISoundType.TabSwitch);

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        if (UIManager.Instance != null)
        {
            if (!uiManagerSubscribed)
            {
                UIManager.Instance.OnScreenChanged += HandleScreenChanged;
                UIManager.Instance.OnPopupStackChanged += HandlePopupStackChanged;
                uiManagerSubscribed = true;
            }

            UIPanelType targetPanel = TabToPanelType(tab);
            if (targetPanel != UIPanelType.None && UIManager.Instance.IsPanelRegistered(targetPanel))
            {
                UIManager.Instance.OpenPanel(targetPanel);
            }
        }

        UpdateTabVisuals();
        UpdateSideButtonsVisibility();
        RefreshHeader();
    }

    private void HandleScreenChanged(UIPanelType screenType)
    {
        if (TryPanelTypeToTab(screenType, out Tab mappedTab) && currentTab != mappedTab)
        {
            currentTab = mappedTab;
            UpdateTabVisuals();
        }

        UpdateSideButtonsVisibility();
    }

    private void HandlePopupStackChanged()
    {
        if (UIManager.Instance != null && !UIManager.Instance.IsAnyPopupOpen)
        {
            if (!TryPanelTypeToTab(UIManager.Instance.CurrentScreen, out Tab activeScreenTab))
                activeScreenTab = Tab.Map;

            if (currentTab != activeScreenTab)
            {
                currentTab = activeScreenTab;
                UpdateTabVisuals();
            }
        }

        UpdateSideButtonsVisibility();
    }

    private void UpdateSideButtonsVisibility()
    {
        bool showSideButtons = UIManager.Instance == null || !UIManager.Instance.IsAnyPopupOpen;

        if (missionButton != null && missionButton != settingButton)
            missionButton.gameObject.SetActive(showSideButtons);

        if (achievementButton != null)
            achievementButton.gameObject.SetActive(showSideButtons);

        if (blindBoxButton != null && blindBoxButton != settingButton)
            blindBoxButton.gameObject.SetActive(showSideButtons && BlindBoxService.CanClaimDailyBox());
    }

    private static UIPanelType TabToPanelType(Tab tab)
    {
        switch (tab)
        {
            case Tab.Shop: return UIPanelType.Shop;
            case Tab.Powerups: return UIPanelType.Powerups;
            case Tab.Map: return UIPanelType.Map;
            case Tab.Runner: return UIPanelType.Runner;
            case Tab.Event: return UIPanelType.Event;
            default: return UIPanelType.None;
        }
    }

    private static bool TryPanelTypeToTab(UIPanelType type, out Tab tab)
    {
        switch (type)
        {
            case UIPanelType.Shop:
                tab = Tab.Shop;
                return true;
            case UIPanelType.Powerups:
                tab = Tab.Powerups;
                return true;
            case UIPanelType.Map:
                tab = Tab.Map;
                return true;
            case UIPanelType.Runner:
                tab = Tab.Runner;
                return true;
            case UIPanelType.Event:
                tab = Tab.Event;
                return true;
            default:
                tab = Tab.Map;
                return false;
        }
    }

    private void UpdateTabVisuals()
    {
        ResizeTab(shopTabButton, currentTab == Tab.Shop);
        ResizeTab(powerupsTabButton, currentTab == Tab.Powerups);
        ResizeTab(mapTabButton, currentTab == Tab.Map);
        ResizeTab(runnerTabButton, currentTab == Tab.Runner);
        ResizeTab(eventsTabButton, currentTab == Tab.Event);
    }

    private void ResizeTab(Button button, bool selected)
    {
        if (button == null) return;
        if (!(button.transform is RectTransform rectTransform)) return;

        if (!defaultTabSizes.TryGetValue(button, out Vector2 defaultSize))
        {
            defaultSize = rectTransform.sizeDelta;
            defaultTabSizes[button] = defaultSize;
        }

        Vector2 targetSize = selected
            ? new Vector2(selectedTabWidth, selectedTabHeight)
            : defaultSize;

        rectTransform.DOKill();
        rectTransform
            .DOSizeDelta(targetSize, tabScaleTweenDuration)
            .SetEase(selected ? Ease.OutBack : Ease.OutQuad)
            .SetUpdate(true)
            .SetLink(button.gameObject);
    }

    // ─────────────────────────────────────────────────────────────
    //  Header (Player Level & EXP Progression Bar)
    // ─────────────────────────────────────────────────────────────

    private void HandleExpChanged(int totalExp, int delta) => RefreshHeader();

    private void RefreshHeader()
    {
        if (EconomyManager.Instance != null)
        {
            UpdateCoins(EconomyManager.Instance.Coins, 0);
            UpdateGems(EconomyManager.Instance.Gems, 0);
        }

        int playerLevel = 1;
        int currentExp = 0;
        int expToNext = PlayerExpConfig.DefaultBaseExpPerLevel;
        float progress = 0f;

        if (ProgressionManager.Instance != null)
        {
            ProgressionManager.Instance.EvaluatePlayerExpState(
                out playerLevel,
                out currentExp,
                out expToNext,
                out progress);
        }

        if (levelText != null)
            levelText.text = playerLevel.ToString();

        if (expProgressSlider != null)
        {
            expProgressSlider.minValue = 0f;
            expProgressSlider.maxValue = 1f;
            expProgressSlider.value = progress;
        }

        if (expFillImage != null)
            expFillImage.fillAmount = progress;

        if (expText != null)
            expText.text = $"{currentExp}/{expToNext}";
    }

    private void UpdateCoins(int newBalance, int delta)
    {
        if (coinsText != null) coinsText.text = newBalance.ToString();
    }

    private void UpdateGems(int newBalance, int delta)
    {
        if (gemsText != null) gemsText.text = newBalance.ToString();
    }

    // ─────────────────────────────────────────────────────────────
    //  Side buttons (Popup Layer) + state transitions
    // ─────────────────────────────────────────────────────────────

    private void OnSettingClicked()
    {
        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);
        if (UIManager.Instance != null)
            UIManager.Instance.OpenPanel(UIPanelType.Setting);
    }

    private void OnMissionClicked()
    {
        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);
        if (UIManager.Instance != null)
        {
            UIManager.Instance.PushPopup(UIPanelType.Mission);
            MissionPanelUI missionPanel = UIManager.Instance.GetPanel<MissionPanelUI>(UIPanelType.Mission);
            if (missionPanel != null)
                missionPanel.SelectCategory(MissionCategory.Weekly, playSound: false);
        }
    }

    private void OnDailyRewardClicked()
    {
        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);
        if (UIManager.Instance != null)
        {
            UIManager.Instance.PushPopup(UIPanelType.Mission);
            MissionPanelUI missionPanel = UIManager.Instance.GetPanel<MissionPanelUI>(UIPanelType.Mission);
            if (missionPanel != null)
                missionPanel.SelectCategory(MissionCategory.Weekly, playSound: false);
        }
    }

    private void OnBonusClicked()
    {
        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);
        if (UIManager.Instance != null)
            UIManager.Instance.PushPopup(UIPanelType.Reward);
    }

    private void OnBlindBoxClicked()
    {
        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);
        if (UIManager.Instance != null)
            UIManager.Instance.PushPopup(UIPanelType.BlindBox);
    }

    private void OnAchievementClicked()
    {
        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);
        if (UIManager.Instance != null)
            UIManager.Instance.PushPopup(UIPanelType.Achievement);
    }

    private void HandleRunnerClosed()
    {
        if (currentTab == Tab.Runner && (flowController == null || flowController.CurrentState == LevelState.Idle))
            SelectTab(Tab.Map);
    }

    private void HandleStateChanged(LevelState state)
    {
        if (state == LevelState.Playing)
        {
            if (UIManager.Instance != null)
            {
                if (UIManager.Instance.IsPanelRegistered(UIPanelType.GameplayHUD))
                {
                    UIManager.Instance.OpenPanel(UIPanelType.GameplayHUD);
                }
                else
                {
                    UIManager.Instance.CloseAllPopups();
                    UIManager.Instance.CloseActiveScreen();
                }
            }
            gameObject.SetActive(false);
        }
        else if (state == LevelState.Idle)
        {
            if (UIManager.Instance != null && UIManager.Instance.IsPanelRegistered(UIPanelType.GameplayHUD))
            {
                UIManager.Instance.GetPanel<InGameHUD>(UIPanelType.GameplayHUD)?.Hide();
            }
            gameObject.SetActive(true);
            SelectTab(currentTab == Tab.Runner ? Tab.Map : currentTab);
        }
    }
}
