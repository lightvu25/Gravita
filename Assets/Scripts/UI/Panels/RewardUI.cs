using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CoinUI : MonoBehaviour, IUIPanel
{
    public event Action OnCoinBonusClosed;

    [Header("Coin Display")]
    [Tooltip("Displays the coin amount granted or doubled.")]
    [SerializeField] private TMP_Text coinsText;

    [Header("Actions")]
    [SerializeField] private Button collectButton;
    [SerializeField] private TMP_Text collectButtonLabel;
    [SerializeField] private Button collectAdButton;

    [Header("Optional Multi-Reward Visuals")]
    [Tooltip("Optional image updated for Coin, Gem, or Power-Up reward popups.")]
    [SerializeField] private Image rewardIconImage;
    [SerializeField] private Sprite coinRewardSprite;
    [SerializeField] private Sprite gemRewardSprite;
    [SerializeField] private PowerUpData[] powerUpAssets;

    [Header("Multi-Reward List (Optional)")]
    [Tooltip("Optional container (Horizontal/Vertical/GridLayoutGroup or ScrollView Content) for spawning all rewards at once. Leave empty to auto-clone IconResult into a centered grid.")]
    [SerializeField] private Transform rewardListContainer;
    [Tooltip("Optional prefab with RewardItemWidget (or Image + TMP_Text) spawned inside rewardListContainer.")]
    [SerializeField] private GameObject rewardItemPrefab;
    [SerializeField, Min(120f)] private float fallbackColumnSpacing = 360f;
    [SerializeField, Min(60f)] private float fallbackRowSpacing = 120f;
    [SerializeField, Min(1)] private int fallbackMaxColumns = 2;

    [Header("Optional Animation (Leave Empty for No Panel Animation)")]
    [SerializeField] private UIPanelAnimator panelAnimator;

    private struct RewardDisplayEntry
    {
        public RewardType Type;
        public int BaseAmount;
        public string ItemId;
        public Sprite Sprite;
        public Color Tint;
        public bool ShowNumber;
    }

    private CoinBonusService bonusService;
    private AdRewardService adService;
    private bool buttonsBound;
    private bool subscribed;
    private bool isWaitingForAd;

    private bool isDirectRewardMode;
    private int directRewardBaseCoins;
    private RewardBundle directRewardBundle;
    private Action pendingOnClosedCallback;
    private bool directRewardBaseAlreadyGranted;
    private bool hasDoubledInCurrentSession;
    private int displayedCoinValue;
    private bool allowDirectRewardAdDouble = true;

    private readonly List<RewardDisplayEntry> directEntries = new List<RewardDisplayEntry>();
    private readonly List<RewardItemWidget> customListPool = new List<RewardItemWidget>();
    private readonly List<RewardItemWidget> fallbackClonePool = new List<RewardItemWidget>();
    private readonly List<RewardItemWidget> activeDisplayedItems = new List<RewardItemWidget>();
    private int displayedEntryCount;

    private Color initialCoinIconColor = Color.white;
    private bool initialIconColorCaptured;
    private RectTransform legacyTemplateRow;
    private bool legacyTemplateCaptured;
    private Vector2 legacyAnchorMin;
    private Vector2 legacyAnchorMax;
    private Vector2 legacyPivot;
    private Vector2 legacyAnchoredPos;
    private Vector2 legacySizeDelta;

    public bool IsDirectRewardMode => isDirectRewardMode;
    public bool HasDoubledInCurrentSession => hasDoubledInCurrentSession;
    public int DisplayedCoinValue => displayedCoinValue;
    public int DisplayedRewardCount => Mathf.Max(activeDisplayedItems.Count, displayedEntryCount);
    public IReadOnlyList<RewardItemWidget> ActiveRewardWidgets => activeDisplayedItems;

    private void Awake()
    {
        CaptureInitialVisualState();
        ResolveReferences();
        BindButtons();
    }

    private void CaptureInitialVisualState()
    {
        if (!initialIconColorCaptured && rewardIconImage != null)
        {
            initialCoinIconColor = rewardIconImage.color;
            initialIconColorCaptured = true;
        }

        if (legacyTemplateCaptured)
            return;

        RectTransform candidate = null;
        if (rewardIconImage != null && coinsText != null
            && rewardIconImage.transform.parent == coinsText.transform.parent
            && rewardIconImage.transform.parent != transform)
        {
            candidate = rewardIconImage.transform.parent as RectTransform;
        }
        else if (rewardIconImage != null && rewardIconImage.transform.parent != null && rewardIconImage.transform.parent != transform)
        {
            candidate = rewardIconImage.transform.parent as RectTransform;
        }
        else if (coinsText != null && coinsText.transform.parent != null && coinsText.transform.parent != transform)
        {
            candidate = coinsText.transform.parent as RectTransform;
        }

        if (candidate != null)
        {
            legacyTemplateRow = candidate;
            legacyAnchorMin = candidate.anchorMin;
            legacyAnchorMax = candidate.anchorMax;
            legacyPivot = candidate.pivot;
            legacyAnchoredPos = candidate.anchoredPosition;
            legacySizeDelta = candidate.sizeDelta;
            legacyTemplateCaptured = true;
        }
    }

    private void RestoreLegacyTemplateRow()
    {
        if (!legacyTemplateCaptured || legacyTemplateRow == null)
            return;

        legacyTemplateRow.DOKill();
        legacyTemplateRow.anchorMin = legacyAnchorMin;
        legacyTemplateRow.anchorMax = legacyAnchorMax;
        legacyTemplateRow.pivot = legacyPivot;
        legacyTemplateRow.anchoredPosition = legacyAnchoredPos;
        legacyTemplateRow.sizeDelta = legacySizeDelta;
        legacyTemplateRow.localScale = Vector3.one;
    }

    private void OnEnable()
    {
        CaptureInitialVisualState();
        ResolveReferences();
        BindButtons();
        Subscribe();
        isWaitingForAd = false;
        RefreshUI();
    }

    private void OnDisable()
    {
        KillPopupTweens();
        Unsubscribe();
        isWaitingForAd = false;
    }

    private void OnDestroy()
    {
        KillPopupTweens();
        Unsubscribe();
        UnbindButtons();
    }

    private void KillPopupTweens()
    {
        if (legacyTemplateRow != null)
        {
            legacyTemplateRow.DOKill();
            legacyTemplateRow.localScale = Vector3.one;
        }
        else if (rewardIconImage != null)
        {
            Transform target = rewardIconImage.transform.parent != null
                ? rewardIconImage.transform.parent
                : rewardIconImage.transform;
            target.DOKill();
            target.localScale = Vector3.one;
        }

        for (int i = 0; i < customListPool.Count; i++)
        {
            if (customListPool[i] != null)
                customListPool[i].KillTweens();
        }

        for (int i = 0; i < fallbackClonePool.Count; i++)
        {
            if (fallbackClonePool[i] != null)
                fallbackClonePool[i].KillTweens();
        }

        for (int i = 0; i < activeDisplayedItems.Count; i++)
        {
            if (activeDisplayedItems[i] != null)
                activeDisplayedItems[i].KillTweens();
        }
    }

    public void Show() => OpenCoinBonus();
    public void Hide() => CloseCoinBonus();

    /// <summary>
    /// Opens the <see cref="CoinUI"/> popup (<see cref="UIPanelType.CoinBonus"/>) for a chest coin reward.
    /// </summary>
    public static bool TryShowCoinRewardPopup(int coinAmount, bool alreadyGrantedBase = true)
    {
        if (coinAmount <= 0)
            return false;

        var bundle = new RewardBundle();
        bundle.Add(RewardType.Coins, coinAmount);
        return TryShowRewardPopup(bundle, alreadyGrantedBase, null, allowAdDouble: true);
    }

    /// <summary>
    /// Opens the <see cref="CoinUI"/> popup (<see cref="UIPanelType.CoinBonus"/>) to display all
    /// reward entries simultaneously and invokes <paramref name="onClosedCallback"/> when finished.
    /// </summary>
    public static bool TryShowRewardPopup(
        RewardBundle bundle,
        bool alreadyGrantedBase = true,
        Action onClosedCallback = null,
        bool allowAdDouble = true)
    {
        if (bundle == null || bundle.IsEmpty)
            return false;

        CoinUI coinPanel = ResolveCoinPanel();
        if (coinPanel == null)
            return false;

        coinPanel.PrepareDirectReward(bundle, alreadyGrantedBase, onClosedCallback, allowAdDouble, null);
        PresentCoinPanel(coinPanel);
        return true;
    }

    /// <summary>
    /// Opens <see cref="CoinUI"/> immediately after a Shop purchase showing all rewards simultaneously with Ad-double disabled.
    /// </summary>
    public static bool TryShowShopPurchaseReward(
        ShopItemDefinition shopItem,
        RewardBundle grantedBundle,
        Action onClosedCallback = null)
    {
        RewardBundle effectiveBundle = (grantedBundle != null && !grantedBundle.IsEmpty)
            ? grantedBundle
            : (shopItem != null ? shopItem.CreateRewardBundle() : null);

        bool hasSpecialItemVisual = shopItem != null && (shopItem.GrantsRemoveInterstitialAds || shopItem.Icon != null);
        if ((effectiveBundle == null || effectiveBundle.IsEmpty) && !hasSpecialItemVisual)
            return false;

        CoinUI coinPanel = ResolveCoinPanel();
        if (coinPanel == null)
            return false;

        coinPanel.PrepareDirectReward(
            effectiveBundle,
            alreadyGrantedBase: true,
            onClosedCallback: onClosedCallback,
            allowAdDouble: false,
            sourceShopItem: shopItem);
        PresentCoinPanel(coinPanel);
        return true;
    }

    private static CoinUI ResolveCoinPanel()
    {
        CoinUI coinPanel = null;
        if (UIManager.Instance != null)
            coinPanel = UIManager.Instance.GetPanel<CoinUI>(UIPanelType.CoinBonus);

        if (coinPanel == null)
            coinPanel = FindAnyObjectByType<CoinUI>(FindObjectsInactive.Include);

        return coinPanel;
    }

    private static void PresentCoinPanel(CoinUI coinPanel)
    {
        if (coinPanel == null)
            return;

        if (UIManager.Instance != null && UIManager.Instance.IsPanelRegistered(UIPanelType.CoinBonus))
        {
            if (!UIManager.Instance.IsPanelOpen(UIPanelType.CoinBonus))
                UIManager.Instance.PushPopup(UIPanelType.CoinBonus);
            else
                coinPanel.OpenCoinBonus();
        }
        else
        {
            coinPanel.OpenCoinBonus();
        }
    }

    public void PrepareDirectCoinReward(int coinAmount, bool alreadyGrantedBase = true)
    {
        var bundle = new RewardBundle();
        if (coinAmount > 0)
            bundle.Add(RewardType.Coins, coinAmount);
        PrepareDirectReward(bundle, alreadyGrantedBase, null, allowAdDouble: true, sourceShopItem: null);
    }

    public void PrepareDirectReward(
        RewardBundle bundle,
        bool alreadyGrantedBase = true,
        Action onClosedCallback = null,
        bool allowAdDouble = true,
        ShopItemDefinition sourceShopItem = null)
    {
        CaptureInitialVisualState();
        isDirectRewardMode = true;
        directRewardBundle = CloneBundle(bundle);
        directRewardBaseCoins = directRewardBundle != null ? directRewardBundle.CoinCount : 0;
        pendingOnClosedCallback = onClosedCallback;
        directRewardBaseAlreadyGranted = alreadyGrantedBase;
        allowDirectRewardAdDouble = allowAdDouble;
        hasDoubledInCurrentSession = false;
        displayedCoinValue = 0;
        isWaitingForAd = false;
        BuildDirectEntries(directRewardBundle, sourceShopItem);
    }

    public void OpenCoinBonus()
    {
        CaptureInitialVisualState();
        ResolveReferences();
        BindButtons();
        isWaitingForAd = false;

        if (panelAnimator != null)
            panelAnimator.PlayIn();
        else
            gameObject.SetActive(true);

        RefreshUI(animateCurrency: true);
    }

    public void CloseCoinBonus()
    {
        KillPopupTweens();
        isWaitingForAd = false;
        isDirectRewardMode = false;
        directRewardBundle = null;
        directEntries.Clear();
        displayedEntryCount = 0;
        allowDirectRewardAdDouble = true;
        hasDoubledInCurrentSession = false;

        if (panelAnimator != null && gameObject.activeInHierarchy)
            panelAnimator.PlayOut(FinishCloseCoinBonus);
        else
            FinishCloseCoinBonus();
    }

    private void FinishCloseCoinBonus()
    {
        DeactivatePool(customListPool);
        DeactivatePool(fallbackClonePool);
        activeDisplayedItems.Clear();
        RestoreLegacyTemplateRow();

        gameObject.SetActive(false);
        Action callback = pendingOnClosedCallback;
        pendingOnClosedCallback = null;
        callback?.Invoke();
        OnCoinBonusClosed?.Invoke();
    }

    private void ResolveReferences()
    {
        if (bonusService == null)
            bonusService = CoinBonusService.Instance ?? FindAnyObjectByType<CoinBonusService>();

        if (adService == null)
            adService = AdRewardService.Instance ?? FindAnyObjectByType<AdRewardService>();
    }

    private void BindButtons()
    {
        if (buttonsBound) return;
        buttonsBound = true;

        if (collectButton != null)
            collectButton.onClick.AddListener(OnCollectClicked);

        if (collectAdButton != null)
            collectAdButton.onClick.AddListener(OnCollectAdClicked);
    }

    private void UnbindButtons()
    {
        if (!buttonsBound) return;
        buttonsBound = false;

        if (collectButton != null)
            collectButton.onClick.RemoveListener(OnCollectClicked);

        if (collectAdButton != null)
            collectAdButton.onClick.RemoveListener(OnCollectAdClicked);
    }

    private void Subscribe()
    {
        if (subscribed) return;
        subscribed = true;

        if (bonusService != null)
            bonusService.OnCoinBonusClaimed += HandleBonusClaimed;
    }

    private void Unsubscribe()
    {
        if (!subscribed) return;
        subscribed = false;

        if (bonusService != null)
            bonusService.OnCoinBonusClaimed -= HandleBonusClaimed;
    }

    public void RefreshUI() => RefreshUI(animateCurrency: false);

    public void RefreshUI(bool animateCurrency)
    {
        CaptureInitialVisualState();
        ResolveReferences();

        if (isDirectRewardMode)
        {
            RefreshDirectRewardDisplay(animateCurrency);

            if (collectButton != null)
            {
                collectButton.gameObject.SetActive(true);
                collectButton.interactable = !isWaitingForAd;
            }

            if (collectButtonLabel != null)
                collectButtonLabel.text = "COLLECT";

            if (collectAdButton != null)
            {
                bool showAdBtn = CanDoubleDirectRewardViaAd();
                collectAdButton.gameObject.SetActive(showAdBtn);
                collectAdButton.interactable = showAdBtn && !isWaitingForAd;
            }
            return;
        }

        // Daily Coin Bonus mode: show single Coin row
        DeactivatePool(customListPool);
        DeactivatePool(fallbackClonePool);
        activeDisplayedItems.Clear();
        displayedEntryCount = 1;

        if (rewardListContainer != null && rewardListContainer != legacyTemplateRow)
            rewardListContainer.gameObject.SetActive(false);

        if (legacyTemplateRow != null)
        {
            legacyTemplateRow.gameObject.SetActive(true);
            RestoreLegacyTemplateRow();
        }

        if (coinsText != null)
            coinsText.gameObject.SetActive(true);

        ApplyRewardIcon(coinRewardSprite, initialCoinIconColor);

        if (hasDoubledInCurrentSession)
        {
            SetDisplayedCoins(displayedCoinValue, animateCurrency);

            if (collectButton != null)
            {
                collectButton.gameObject.SetActive(true);
                collectButton.interactable = true;
            }

            if (collectButtonLabel != null)
                collectButtonLabel.text = "COLLECT";

            if (collectAdButton != null)
                collectAdButton.gameObject.SetActive(false);

            RebuildRewardResultLayout();
            return;
        }

        if (bonusService == null)
        {
            SetDisplayedCoins(0, false);
            if (collectButton != null)
                collectButton.interactable = false;
            if (collectButtonLabel != null)
                collectButtonLabel.text = "UNAVAILABLE";
            if (collectAdButton != null)
                collectAdButton.gameObject.SetActive(false);
            RebuildRewardResultLayout();
            return;
        }

        int bonus = bonusService.CalculateBonusAmount();
        SetDisplayedCoins(bonus, animateCurrency);

        bool canCollect = bonusService.CanCollectBonus();
        if (canCollect)
        {
            if (collectButton != null)
                collectButton.interactable = !isWaitingForAd;
            if (collectButtonLabel != null)
                collectButtonLabel.text = "COLLECT";
        }
        else
        {
            TimeSpan remaining = bonusService.GetTimeUntilNextBonus();
            int hours = Mathf.Max(0, (int)remaining.TotalHours);
            int minutes = Mathf.Max(0, remaining.Minutes);

            if (collectButton != null)
                collectButton.interactable = false;
            if (collectButtonLabel != null)
                collectButtonLabel.text = $"{hours}H {minutes:D2}M";
        }

        if (collectAdButton != null)
        {
            bool adAvailable = canCollect
                               && !hasDoubledInCurrentSession
                               && adService != null
                               && adService.IsAdAvailable(RewardedAdPlacement.CoinBonusMultiplier);
            collectAdButton.gameObject.SetActive(adAvailable);
            collectAdButton.interactable = adAvailable && !isWaitingForAd;
        }

        RebuildRewardResultLayout();
    }

    private void SetDisplayedCoins(int targetCoins, bool animate)
    {
        displayedCoinValue = Mathf.Max(0, targetCoins);
        if (coinsText == null)
            return;

        CurrencyUI.Set(coinsText, displayedCoinValue, animate);
    }

    private void OnCollectClicked()
    {
        if (isWaitingForAd) return;

        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);

        if (isDirectRewardMode || hasDoubledInCurrentSession)
        {
            EnsurePendingDirectBaseRewardGranted();
            UIAudio.Play(UISoundType.RewardClaim);
            CloseThroughManagerOrSelf();
            return;
        }

        if (bonusService == null) return;

        bonusService.CollectBonus(false, success =>
        {
            if (this == null) return;
            RefreshUI();
            if (success)
            {
                UIAudio.Play(UISoundType.RewardClaim);
                CloseThroughManagerOrSelf();
            }
        });
    }

    private void OnCollectAdClicked()
    {
        if (isWaitingForAd || hasDoubledInCurrentSession) return;

        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);

        if (isDirectRewardMode)
        {
            bool hasCoinsOnly = directRewardBundle == null ||
                                (directRewardBundle.CoinCount > 0 && directRewardBundle.GemCount == 0 && !directRewardBundle.HasType(RewardType.PowerUp));
            if (directRewardBaseCoins <= 0 && (directRewardBundle == null || directRewardBundle.IsEmpty))
                return;

            int multiplier = directRewardBaseAlreadyGranted ? 1 : 2;
            RewardBundle grantBundle = BuildDirectRewardBundle(multiplier);
            int extraCoins = directRewardBaseAlreadyGranted ? directRewardBaseCoins : (directRewardBaseCoins * 2);

            isWaitingForAd = true;
            RefreshUI(animateCurrency: false);

            ResolveReferences();
            if (adService != null)
            {
                if (hasCoinsOnly && extraCoins > 0)
                {
                    RewardedAdPlacement placement = adService.IsAdAvailable(RewardedAdPlacement.CoinBonusMultiplier)
                        ? RewardedAdPlacement.CoinBonusMultiplier
                        : RewardedAdPlacement.LevelClearCoinDoubler;

                    adService.WatchAdForReward(placement, extraCoins, success =>
                    {
                        isWaitingForAd = false;
                        if (this == null) return;

                        if (success)
                        {
                            directRewardBaseAlreadyGranted = true;
                            hasDoubledInCurrentSession = true;
                            UIAudio.Play(UISoundType.RewardClaim);
                            RefreshUI(animateCurrency: true);
                            PlayAllItemsPunchScale();
                        }
                        else
                        {
                            UIAudio.Play(UISoundType.ErrorOrLocked);
                            RefreshUI(animateCurrency: false);
                        }
                    });
                }
                else
                {
                    adService.WatchAdForReward(RewardedAdPlacement.BlindBoxDoubler, 0, success =>
                    {
                        isWaitingForAd = false;
                        if (this == null) return;

                        if (success)
                        {
                            GrantDirectBundle(grantBundle, "CoinUI_AdDouble");
                            directRewardBaseAlreadyGranted = true;
                            hasDoubledInCurrentSession = true;
                            UIAudio.Play(UISoundType.RewardClaim);
                            RefreshUI(animateCurrency: true);
                            PlayAllItemsPunchScale();
                        }
                        else
                        {
                            UIAudio.Play(UISoundType.ErrorOrLocked);
                            RefreshUI(animateCurrency: false);
                        }
                    });
                }
            }
            else
            {
                GrantDirectBundle(grantBundle, "CoinUI_AdDouble");
                directRewardBaseAlreadyGranted = true;
                isWaitingForAd = false;
                hasDoubledInCurrentSession = true;
                UIAudio.Play(UISoundType.RewardClaim);
                RefreshUI(animateCurrency: true);
                PlayAllItemsPunchScale();
            }
            return;
        }

        if (bonusService == null || !bonusService.CanCollectBonus()) return;

        int baseBonus = bonusService.CalculateBonusAmount();
        isWaitingForAd = true;
        RefreshUI(animateCurrency: false);

        bonusService.CollectBonus(true, success =>
        {
            isWaitingForAd = false;
            if (this == null) return;

            if (success)
            {
                hasDoubledInCurrentSession = true;
                displayedCoinValue = baseBonus * 2;
                UIAudio.Play(UISoundType.RewardClaim);
                RefreshUI(animateCurrency: true);
                PlayAllItemsPunchScale();
            }
            else
            {
                RefreshUI(animateCurrency: false);
            }
        });
    }

    private void EnsurePendingDirectBaseRewardGranted()
    {
        if (!isDirectRewardMode || directRewardBaseAlreadyGranted)
            return;

        RewardBundle baseBundle = BuildDirectRewardBundle(1);
        if (baseBundle.IsEmpty)
            return;

        GrantDirectBundle(baseBundle, "CoinUI_Collect");
        directRewardBaseAlreadyGranted = true;
    }

    private RewardBundle BuildDirectRewardBundle(int multiplier)
    {
        int factor = Mathf.Max(1, multiplier);
        var bundle = new RewardBundle();

        if (directRewardBundle != null && !directRewardBundle.IsEmpty)
        {
            IReadOnlyList<RewardItem> items = directRewardBundle.Items;
            for (int i = 0; i < items.Count; i++)
            {
                RewardItem item = items[i];
                if (item.Type == RewardType.Cosmetic)
                    bundle.Add(item);
                else if (item.Amount > 0)
                    bundle.Add(item.Type, item.Amount * factor, item.ItemId);
            }
        }
        else if (directRewardBaseCoins > 0)
        {
            bundle.Add(RewardType.Coins, directRewardBaseCoins * factor);
        }

        return bundle;
    }

    private static RewardBundle CloneBundle(RewardBundle source)
    {
        if (source == null || source.IsEmpty)
            return null;
        return new RewardBundle(source.Items);
    }

    private bool CanDoubleDirectRewardViaAd()
    {
        if (!allowDirectRewardAdDouble || hasDoubledInCurrentSession)
            return false;

        if (directRewardBundle != null && directRewardBundle.GemCount > 0)
            return false;

        bool hasCoins = directRewardBaseCoins > 0;
        bool hasPowerUp = directRewardBundle != null && directRewardBundle.HasType(RewardType.PowerUp);
        if (!hasCoins && !hasPowerUp)
            return false;

        if (adService == null)
            return true;

        if (hasPowerUp)
            return adService.IsAdAvailable(RewardedAdPlacement.BlindBoxDoubler);

        return adService.IsAdAvailable(RewardedAdPlacement.CoinBonusMultiplier)
               || adService.IsAdAvailable(RewardedAdPlacement.LevelClearCoinDoubler);
    }

    private void BuildDirectEntries(RewardBundle bundle, ShopItemDefinition sourceShopItem)
    {
        directEntries.Clear();

        if (bundle != null && !bundle.IsEmpty)
        {
            IReadOnlyList<RewardItem> items = bundle.Items;
            int totalCoins = 0;
            int totalGems = 0;
            int coinEntryIdx = -1;
            int gemEntryIdx = -1;
            var powerEntryIdxById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var addedCosmetics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < items.Count; i++)
            {
                RewardItem item = items[i];
                switch (item.Type)
                {
                    case RewardType.Coins:
                        if (item.Amount <= 0) break;
                        totalCoins += item.Amount;
                        if (coinEntryIdx < 0)
                        {
                            coinEntryIdx = directEntries.Count;
                            directEntries.Add(new RewardDisplayEntry
                            {
                                Type = RewardType.Coins,
                                BaseAmount = totalCoins,
                                Sprite = coinRewardSprite,
                                Tint = initialCoinIconColor,
                                ShowNumber = true
                            });
                        }
                        else
                        {
                            RewardDisplayEntry updated = directEntries[coinEntryIdx];
                            updated.BaseAmount = totalCoins;
                            directEntries[coinEntryIdx] = updated;
                        }
                        break;

                    case RewardType.Gems:
                        if (item.Amount <= 0) break;
                        totalGems += item.Amount;
                        if (gemEntryIdx < 0)
                        {
                            gemEntryIdx = directEntries.Count;
                            directEntries.Add(new RewardDisplayEntry
                            {
                                Type = RewardType.Gems,
                                BaseAmount = totalGems,
                                Sprite = gemRewardSprite,
                                Tint = Color.white,
                                ShowNumber = true
                            });
                        }
                        else
                        {
                            RewardDisplayEntry updated = directEntries[gemEntryIdx];
                            updated.BaseAmount = totalGems;
                            directEntries[gemEntryIdx] = updated;
                        }
                        break;

                    case RewardType.PowerUp:
                        if (item.Amount <= 0 || string.IsNullOrEmpty(item.ItemId)) break;
                        if (powerEntryIdxById.TryGetValue(item.ItemId, out int existingPowerIdx))
                        {
                            RewardDisplayEntry updated = directEntries[existingPowerIdx];
                            updated.BaseAmount += item.Amount;
                            directEntries[existingPowerIdx] = updated;
                        }
                        else
                        {
                            ResolvePowerUpVisuals(item.ItemId, out _, out Sprite powerIcon);
                            powerEntryIdxById[item.ItemId] = directEntries.Count;
                            directEntries.Add(new RewardDisplayEntry
                            {
                                Type = RewardType.PowerUp,
                                BaseAmount = item.Amount,
                                ItemId = item.ItemId,
                                Sprite = powerIcon != null ? powerIcon : (sourceShopItem != null ? sourceShopItem.Icon : null),
                                Tint = Color.white,
                                ShowNumber = true
                            });
                        }
                        break;

                    case RewardType.Cosmetic:
                        if (string.IsNullOrEmpty(item.ItemId) || !addedCosmetics.Add(item.ItemId)) break;
                        CosmeticDefinition skinDef = CosmeticService.ResolveDefinition(item.ItemId);
                        Sprite skinSprite = skinDef != null && skinDef.Icon != null
                            ? skinDef.Icon
                            : (sourceShopItem != null ? sourceShopItem.Icon : null);
                        Color skinTint = skinDef != null ? skinDef.PlayerTint : Color.white;
                        directEntries.Add(new RewardDisplayEntry
                        {
                            Type = RewardType.Cosmetic,
                            BaseAmount = 1,
                            ItemId = item.ItemId,
                            Sprite = skinSprite,
                            Tint = skinTint,
                            ShowNumber = false
                        });
                        break;
                }
            }
        }

        if (directEntries.Count == 0 && sourceShopItem != null && sourceShopItem.Icon != null)
        {
            directEntries.Add(new RewardDisplayEntry
            {
                Type = RewardType.Coins,
                BaseAmount = 0,
                ItemId = sourceShopItem.ItemId,
                Sprite = sourceShopItem.Icon,
                Tint = Color.white,
                ShowNumber = false
            });
        }
        else if (directEntries.Count == 0 && directRewardBaseCoins > 0)
        {
            directEntries.Add(new RewardDisplayEntry
            {
                Type = RewardType.Coins,
                BaseAmount = directRewardBaseCoins,
                Sprite = coinRewardSprite,
                Tint = initialCoinIconColor,
                ShowNumber = true
            });
        }
    }

    private void RefreshDirectRewardDisplay(bool animateCurrency)
    {
        activeDisplayedItems.Clear();
        int factor = hasDoubledInCurrentSession ? 2 : 1;

        if (directEntries.Count == 0 && directRewardBaseCoins > 0)
        {
            directEntries.Add(new RewardDisplayEntry
            {
                Type = RewardType.Coins,
                BaseAmount = directRewardBaseCoins,
                Sprite = coinRewardSprite,
                Tint = initialCoinIconColor,
                ShowNumber = true
            });
        }

        displayedEntryCount = directEntries.Count;

        if (rewardListContainer != null && rewardItemPrefab != null)
        {
            RenderInCustomListContainer(factor, animateCurrency);
        }
        else
        {
            RenderInFallbackLayout(factor, animateCurrency);
        }

        if (directRewardBaseCoins > 0)
            displayedCoinValue = directRewardBaseCoins * factor;
        else if (directEntries.Count > 0 && directEntries[0].ShowNumber)
            displayedCoinValue = directEntries[0].BaseAmount * factor;
        else
            displayedCoinValue = 0;
    }

    private void RenderInCustomListContainer(int factor, bool animateCurrency)
    {
        DeactivatePool(fallbackClonePool);

        if (legacyTemplateRow != null && legacyTemplateRow != rewardListContainer)
        {
            legacyTemplateRow.gameObject.SetActive(false);
        }
        else if (legacyTemplateRow == null)
        {
            if (coinsText != null && !coinsText.transform.IsChildOf(rewardListContainer))
                coinsText.gameObject.SetActive(false);
            if (rewardIconImage != null && !rewardIconImage.transform.IsChildOf(rewardListContainer))
                rewardIconImage.enabled = false;
        }

        rewardListContainer.gameObject.SetActive(true);
        DeactivateNonPooledChildren(rewardListContainer, customListPool);

        for (int i = 0; i < directEntries.Count; i++)
        {
            RewardDisplayEntry entry = directEntries[i];
            RewardItemWidget widget = GetOrCreatePooledCustomWidget(i);
            widget.gameObject.SetActive(true);
            widget.transform.SetSiblingIndex(i);
            widget.Setup(entry.Type, entry.Sprite, entry.Tint, entry.BaseAmount * factor, entry.ShowNumber, animateCurrency);
            activeDisplayedItems.Add(widget);
        }

        for (int i = directEntries.Count; i < customListPool.Count; i++)
        {
            if (customListPool[i] != null)
                customListPool[i].gameObject.SetActive(false);
        }

        if (rewardListContainer is RectTransform listRt)
            LayoutRebuilder.ForceRebuildLayoutImmediate(listRt);
    }

    private void RenderInFallbackLayout(int factor, bool animateCurrency)
    {
        DeactivatePool(customListPool);

        if (directEntries.Count == 0)
        {
            DeactivatePool(fallbackClonePool);
            if (legacyTemplateRow != null)
            {
                legacyTemplateRow.gameObject.SetActive(true);
                RestoreLegacyTemplateRow();
            }
            if (coinsText != null)
                coinsText.gameObject.SetActive(true);
            ApplyRewardIcon(coinRewardSprite, initialCoinIconColor);
            SetDisplayedCoins(0, animateCurrency);
            RebuildRewardResultLayout();
            return;
        }

        if (legacyTemplateRow != null)
        {
            legacyTemplateRow.gameObject.SetActive(true);
            if (directEntries.Count == 1)
                RestoreLegacyTemplateRow();

            RewardItemWidget primaryWidget = EnsureBoundLegacyWidget();
            RewardDisplayEntry first = directEntries[0];
            primaryWidget.Setup(first.Type, first.Sprite, first.Tint, first.BaseAmount * factor, first.ShowNumber, animateCurrency);
            activeDisplayedItems.Add(primaryWidget);

            if (directEntries.Count == 1)
            {
                DeactivatePool(fallbackClonePool);
                RebuildRewardResultLayout();
                return;
            }

            int baseSiblingIndex = legacyTemplateRow.GetSiblingIndex();
            Transform cloneParent = legacyTemplateRow.parent != null ? legacyTemplateRow.parent : transform;

            for (int i = 1; i < directEntries.Count; i++)
            {
                RewardDisplayEntry entry = directEntries[i];
                RewardItemWidget cloneWidget = GetOrCreatePooledFallbackClone(i - 1, cloneParent, fromLegacyRow: true);
                cloneWidget.gameObject.SetActive(true);
                cloneWidget.transform.SetSiblingIndex(baseSiblingIndex + i);
                cloneWidget.Setup(entry.Type, entry.Sprite, entry.Tint, entry.BaseAmount * factor, entry.ShowNumber, animateCurrency);
                activeDisplayedItems.Add(cloneWidget);
            }

            for (int i = directEntries.Count - 1; i < fallbackClonePool.Count; i++)
            {
                if (fallbackClonePool[i] != null)
                    fallbackClonePool[i].gameObject.SetActive(false);
            }

            ArrangeGridRowsCentered(activeDisplayedItems);
            return;
        }

        // Headless fallback (tests or bare hierarchies where IconText/RewardIcon sit directly on RewardPopup)
        RewardDisplayEntry head = directEntries[0];
        ApplyRewardIcon(head.Sprite, head.Tint);

        if (coinsText != null)
        {
            coinsText.gameObject.SetActive(head.ShowNumber);
            if (head.ShowNumber)
            {
                int val = head.BaseAmount * factor;
                if (head.Type == RewardType.Coins)
                    CurrencyUI.Set(coinsText, val, animateCurrency);
                else
                    coinsText.text = val.ToString();
            }
            else
            {
                coinsText.text = string.Empty;
            }
        }

        if (directEntries.Count > 1)
        {
            RewardItemWidget headWidget = EnsureHeadlessSlotZeroWidget();
            headWidget.BindReferences(rewardIconImage, coinsText);
            headWidget.Setup(head.Type, head.Sprite, head.Tint, head.BaseAmount * factor, head.ShowNumber, animateCurrency);
            activeDisplayedItems.Add(headWidget);

            for (int i = 1; i < directEntries.Count; i++)
            {
                RewardDisplayEntry entry = directEntries[i];
                RewardItemWidget extraWidget = GetOrCreatePooledFallbackClone(i - 1, transform, fromLegacyRow: false);
                extraWidget.gameObject.SetActive(true);
                extraWidget.Setup(entry.Type, entry.Sprite, entry.Tint, entry.BaseAmount * factor, entry.ShowNumber, animateCurrency);
                activeDisplayedItems.Add(extraWidget);
            }

            for (int i = directEntries.Count - 1; i < fallbackClonePool.Count; i++)
            {
                if (fallbackClonePool[i] != null)
                    fallbackClonePool[i].gameObject.SetActive(false);
            }
        }
        else
        {
            DeactivatePool(fallbackClonePool);
            RewardItemWidget headWidget = EnsureHeadlessSlotZeroWidget();
            if (headWidget != null)
            {
                headWidget.BindReferences(rewardIconImage, coinsText);
                headWidget.Setup(head.Type, head.Sprite, head.Tint, head.BaseAmount * factor, head.ShowNumber, animateCurrency);
                activeDisplayedItems.Add(headWidget);
            }
        }

        RebuildRewardResultLayout();
    }

    private void ArrangeGridRowsCentered(List<RewardItemWidget> items)
    {
        if (items == null || items.Count == 0 || !legacyTemplateCaptured)
            return;

        int count = items.Count;
        int maxCols = Mathf.Max(1, fallbackMaxColumns);
        int rowCount = Mathf.CeilToInt((float)count / maxCols);
        float rowStep = rowCount >= 3 ? Mathf.Min(fallbackRowSpacing, 105f) : fallbackRowSpacing;
        float colWidth = Mathf.Max(200f, fallbackColumnSpacing - 20f);

        for (int idx = 0; idx < count; idx++)
        {
            RewardItemWidget item = items[idx];
            if (item == null || !(item.transform is RectTransform rt))
                continue;

            int row = idx / maxCols;
            int col = idx % maxCols;
            int itemsInRow = (row == rowCount - 1) ? (count - row * maxCols) : maxCols;

            float xOffset = (col - (itemsInRow - 1) * 0.5f) * fallbackColumnSpacing;
            float yOffset = ((rowCount - 1) * 0.5f - row) * rowStep;

            rt.localScale = Vector3.one;
            rt.anchorMin = new Vector2(0.5f, legacyAnchorMin.y);
            rt.anchorMax = new Vector2(0.5f, legacyAnchorMax.y);
            rt.pivot = new Vector2(0.5f, legacyPivot.y);
            rt.sizeDelta = new Vector2(colWidth, legacySizeDelta.y);
            rt.anchoredPosition = new Vector2(legacyAnchoredPos.x + xOffset, legacyAnchoredPos.y + yOffset);
            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }
    }

    private RewardItemWidget EnsureBoundLegacyWidget()
    {
        if (!legacyTemplateRow.TryGetComponent(out RewardItemWidget widget))
            widget = legacyTemplateRow.gameObject.AddComponent<RewardItemWidget>();

        widget.BindReferences(rewardIconImage, coinsText);
        return widget;
    }

    private RewardItemWidget EnsureHeadlessSlotZeroWidget()
    {
        GameObject host = coinsText != null ? coinsText.gameObject : (rewardIconImage != null ? rewardIconImage.gameObject : null);
        if (host == null)
            return null;

        if (!host.TryGetComponent(out RewardItemWidget widget))
            widget = host.AddComponent<RewardItemWidget>();

        return widget;
    }

    private RewardItemWidget GetOrCreatePooledCustomWidget(int index)
    {
        while (customListPool.Count <= index)
        {
            GameObject go = Instantiate(rewardItemPrefab, rewardListContainer, false);
            if (!go.TryGetComponent(out RewardItemWidget widget))
                widget = go.AddComponent<RewardItemWidget>();
            widget.EnsureReferences();
            customListPool.Add(widget);
        }

        return customListPool[index];
    }

    private RewardItemWidget GetOrCreatePooledFallbackClone(int index, Transform parent, bool fromLegacyRow)
    {
        while (fallbackClonePool.Count <= index)
        {
            GameObject clone;
            Image cloneIcon;
            TMP_Text cloneText;

            if (fromLegacyRow && legacyTemplateRow != null)
            {
                clone = Instantiate(legacyTemplateRow.gameObject, parent, false);
                clone.name = $"{legacyTemplateRow.name}_Item_{index + 2}";
                cloneIcon = clone.GetComponentInChildren<Image>(true);
                cloneText = clone.GetComponentInChildren<TMP_Text>(true);
            }
            else if (coinsText != null)
            {
                clone = Instantiate(coinsText.gameObject, parent, false);
                clone.name = $"RewardItem_{index + 2}";
                cloneText = clone.GetComponent<TMP_Text>();
                cloneIcon = null;
            }
            else
            {
                clone = new GameObject($"RewardItem_{index + 2}", typeof(RectTransform));
                clone.transform.SetParent(parent, false);
                cloneIcon = null;
                cloneText = clone.AddComponent<TextMeshProUGUI>();
            }

            if (!clone.TryGetComponent(out RewardItemWidget widget))
                widget = clone.AddComponent<RewardItemWidget>();

            widget.BindReferences(cloneIcon, cloneText);
            fallbackClonePool.Add(widget);
        }

        return fallbackClonePool[index];
    }

    private static void DeactivateNonPooledChildren(Transform container, List<RewardItemWidget> pool)
    {
        if (container == null)
            return;

        for (int i = 0; i < container.childCount; i++)
        {
            Transform child = container.GetChild(i);
            bool isPooled = false;
            for (int p = 0; p < pool.Count; p++)
            {
                if (pool[p] != null && pool[p].transform == child)
                {
                    isPooled = true;
                    break;
                }
            }

            if (!isPooled && child.gameObject.activeSelf)
                child.gameObject.SetActive(false);
        }
    }

    private static void DeactivatePool(List<RewardItemWidget> pool)
    {
        for (int i = 0; i < pool.Count; i++)
        {
            if (pool[i] != null && pool[i].gameObject.activeSelf)
                pool[i].gameObject.SetActive(false);
        }
    }

    private void ApplyRewardIcon(Sprite sprite, Color tint)
    {
        if (rewardIconImage == null)
            return;

        if (sprite != null)
        {
            rewardIconImage.SetSpriteNative(sprite);
            rewardIconImage.preserveAspect = true;
            rewardIconImage.color = tint;
            rewardIconImage.enabled = true;
        }
    }

    private void RebuildRewardResultLayout()
    {
        if (legacyTemplateRow != null)
            LayoutRebuilder.ForceRebuildLayoutImmediate(legacyTemplateRow);
        else if (rewardIconImage != null && rewardIconImage.transform.parent is RectTransform layoutParent)
            LayoutRebuilder.ForceRebuildLayoutImmediate(layoutParent);
    }

    private void PlayAllItemsPunchScale()
    {
        if (!Application.isPlaying)
            return;

        for (int i = 0; i < activeDisplayedItems.Count; i++)
        {
            if (activeDisplayedItems[i] != null && activeDisplayedItems[i].gameObject.activeInHierarchy)
                activeDisplayedItems[i].PlayPunchScale();
        }
    }

    private void ResolvePowerUpVisuals(string skillId, out string displayName, out Sprite icon)
    {
        if (powerUpAssets != null && !string.IsNullOrEmpty(skillId))
        {
            for (int i = 0; i < powerUpAssets.Length; i++)
            {
                PowerUpData asset = powerUpAssets[i];
                if (asset == null) continue;
                string mappedId = PowerUpController.GetPowerUpId(asset.PowerUpType);
                if (string.Equals(asset.Id, skillId, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(mappedId, skillId, StringComparison.OrdinalIgnoreCase))
                {
                    displayName = asset.DisplayName;
                    icon = asset.Icon;
                    return;
                }
            }
        }

        PowerUpData controllerData = PowerUpController.Instance != null ? PowerUpController.Instance.GetPowerUpData(skillId) : null;
        if (controllerData != null)
        {
            displayName = controllerData.DisplayName;
            icon = controllerData.Icon;
            return;
        }

        displayName = PowerUpController.GetFallbackDisplayName(skillId);
        icon = null;
    }

    private static void GrantDirectBundle(RewardBundle bundle, string reason)
    {
        if (bundle == null || bundle.IsEmpty) return;

        RewardService.ExecuteTransaction(new RewardTransaction
        {
            RequireUniqueRewardId = false,
            RejectIfSkillCapExceeded = false,
            Payout = bundle,
            Reason = reason
        });
    }

    private void HandleBonusClaimed(int claimedAmount)
    {
        if (!isDirectRewardMode && !hasDoubledInCurrentSession)
            RefreshUI(animateCurrency: false);
    }

    private void CloseThroughManagerOrSelf()
    {
        if (UIManager.Instance != null && UIManager.Instance.IsPanelOpen(UIPanelType.CoinBonus))
            UIManager.Instance.ClosePanelIfOpen(UIPanelType.CoinBonus);
        else
            CloseCoinBonus();
    }
}
