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

    [Header("Optional Animation (Leave Empty for No Panel Animation)")]
    [SerializeField] private UIPanelAnimator panelAnimator;

    private struct RewardDisplayStep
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
    private readonly List<RewardDisplayStep> directSteps = new List<RewardDisplayStep>();
    private int currentDirectStepIndex;
    private Color initialCoinIconColor = Color.white;
    private bool initialIconColorCaptured;

    public bool IsDirectRewardMode => isDirectRewardMode;
    public bool HasDoubledInCurrentSession => hasDoubledInCurrentSession;
    public int DisplayedCoinValue => displayedCoinValue;
    public int RemainingDirectStepCount =>
        isDirectRewardMode && directSteps.Count > 0
            ? Mathf.Max(0, directSteps.Count - 1 - currentDirectStepIndex)
            : 0;

    private void Awake()
    {
        CaptureInitialIconColor();
        ResolveReferences();
        BindButtons();
    }

    private void CaptureInitialIconColor()
    {
        if (!initialIconColorCaptured && rewardIconImage != null)
        {
            initialCoinIconColor = rewardIconImage.color;
            initialIconColorCaptured = true;
        }
    }

    private void OnEnable()
    {
        CaptureInitialIconColor();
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
        if (rewardIconImage == null)
            return;

        Transform target = rewardIconImage.transform.parent != null
            ? rewardIconImage.transform.parent
            : rewardIconImage.transform;
        target.DOKill();
        target.localScale = Vector3.one;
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
    /// Opens the <see cref="CoinUI"/> popup (<see cref="UIPanelType.CoinBonus"/>) to display any
    /// reward bundle sequentially and invokes <paramref name="onClosedCallback"/> when finished.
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
    /// Opens <see cref="CoinUI"/> immediately after a Shop purchase with sequential steps and Ad-double disabled.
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
        CaptureInitialIconColor();
        isDirectRewardMode = true;
        directRewardBundle = CloneBundle(bundle);
        directRewardBaseCoins = directRewardBundle != null ? directRewardBundle.CoinCount : 0;
        pendingOnClosedCallback = onClosedCallback;
        directRewardBaseAlreadyGranted = alreadyGrantedBase;
        allowDirectRewardAdDouble = allowAdDouble;
        hasDoubledInCurrentSession = false;
        displayedCoinValue = 0;
        isWaitingForAd = false;
        currentDirectStepIndex = 0;
        BuildDirectSteps(directRewardBundle, sourceShopItem);
    }

    public void OpenCoinBonus()
    {
        CaptureInitialIconColor();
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
        directSteps.Clear();
        currentDirectStepIndex = 0;
        allowDirectRewardAdDouble = true;
        hasDoubledInCurrentSession = false;

        if (panelAnimator != null && gameObject.activeInHierarchy)
            panelAnimator.PlayOut(FinishCloseCoinBonus);
        else
            FinishCloseCoinBonus();
    }

    private void FinishCloseCoinBonus()
    {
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

            if (isDirectRewardMode && currentDirectStepIndex + 1 < directSteps.Count)
            {
                currentDirectStepIndex++;
                UIAudio.Play(UISoundType.RewardClaim);
                RefreshUI(animateCurrency: true);
                PlayStepTransitionPunch();
                return;
            }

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

    private void BuildDirectSteps(RewardBundle bundle, ShopItemDefinition sourceShopItem)
    {
        directSteps.Clear();

        if (bundle != null && !bundle.IsEmpty)
        {
            IReadOnlyList<RewardItem> items = bundle.Items;
            int totalCoins = 0;
            int totalGems = 0;
            int coinStepIdx = -1;
            int gemStepIdx = -1;
            var powerStepIdxById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var addedCosmetics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < items.Count; i++)
            {
                RewardItem item = items[i];
                switch (item.Type)
                {
                    case RewardType.Coins:
                        if (item.Amount <= 0) break;
                        totalCoins += item.Amount;
                        if (coinStepIdx < 0)
                        {
                            coinStepIdx = directSteps.Count;
                            directSteps.Add(new RewardDisplayStep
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
                            RewardDisplayStep updated = directSteps[coinStepIdx];
                            updated.BaseAmount = totalCoins;
                            directSteps[coinStepIdx] = updated;
                        }
                        break;

                    case RewardType.Gems:
                        if (item.Amount <= 0) break;
                        totalGems += item.Amount;
                        if (gemStepIdx < 0)
                        {
                            gemStepIdx = directSteps.Count;
                            directSteps.Add(new RewardDisplayStep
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
                            RewardDisplayStep updated = directSteps[gemStepIdx];
                            updated.BaseAmount = totalGems;
                            directSteps[gemStepIdx] = updated;
                        }
                        break;

                    case RewardType.PowerUp:
                        if (item.Amount <= 0 || string.IsNullOrEmpty(item.ItemId)) break;
                        if (powerStepIdxById.TryGetValue(item.ItemId, out int existingPowerIdx))
                        {
                            RewardDisplayStep updated = directSteps[existingPowerIdx];
                            updated.BaseAmount += item.Amount;
                            directSteps[existingPowerIdx] = updated;
                        }
                        else
                        {
                            ResolvePowerUpVisuals(item.ItemId, out _, out Sprite powerIcon);
                            powerStepIdxById[item.ItemId] = directSteps.Count;
                            directSteps.Add(new RewardDisplayStep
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
                        directSteps.Add(new RewardDisplayStep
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

        if (directSteps.Count == 0 && sourceShopItem != null && sourceShopItem.Icon != null)
        {
            directSteps.Add(new RewardDisplayStep
            {
                Type = RewardType.Coins,
                BaseAmount = 0,
                ItemId = sourceShopItem.ItemId,
                Sprite = sourceShopItem.Icon,
                Tint = Color.white,
                ShowNumber = false
            });
        }
        else if (directSteps.Count == 0 && directRewardBaseCoins > 0)
        {
            directSteps.Add(new RewardDisplayStep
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
        int factor = hasDoubledInCurrentSession ? 2 : 1;

        if (directSteps.Count > 0)
        {
            int safeIndex = Mathf.Clamp(currentDirectStepIndex, 0, directSteps.Count - 1);
            RewardDisplayStep step = directSteps[safeIndex];

            ApplyRewardIcon(step.Sprite, step.Tint);

            if (coinsText != null)
                coinsText.gameObject.SetActive(step.ShowNumber);

            if (step.ShowNumber)
            {
                int displayValue = step.BaseAmount * factor;
                displayedCoinValue = displayValue;

                if (step.Type == RewardType.Coins)
                {
                    CurrencyUI.Set(coinsText, displayValue, animateCurrency);
                }
                else if (coinsText != null)
                {
                    coinsText.text = displayValue.ToString();
                }
            }
            else
            {
                displayedCoinValue = 0;
                if (coinsText != null)
                    coinsText.text = string.Empty;
            }

            RebuildRewardResultLayout();
            return;
        }

        if (coinsText != null)
            coinsText.gameObject.SetActive(true);
        ApplyRewardIcon(coinRewardSprite, initialCoinIconColor);
        SetDisplayedCoins(directRewardBaseCoins * factor, animateCurrency);
        RebuildRewardResultLayout();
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
        if (rewardIconImage != null && rewardIconImage.transform.parent is RectTransform layoutParent)
            LayoutRebuilder.ForceRebuildLayoutImmediate(layoutParent);
    }

    private void PlayStepTransitionPunch()
    {
        if (!Application.isPlaying || rewardIconImage == null)
            return;

        Transform target = rewardIconImage.transform.parent != null
            ? rewardIconImage.transform.parent
            : rewardIconImage.transform;

        target.DOKill();
        target.localScale = Vector3.one;
        target.DOPunchScale(Vector3.one * 0.12f, 0.18f, 6, 0.8f)
            .SetUpdate(true)
            .SetLink(target.gameObject);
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
