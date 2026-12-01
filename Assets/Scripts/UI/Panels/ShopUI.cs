using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class ShopUI : MonoBehaviour, IUIPanel
{
    [Serializable]
    public class ShopCategoryTabBinding
    {
        public ShopTabCategory category = ShopTabCategory.Currency;
        public Button tabButton;
        public Image tabBackground;
    }

    [Header("Shop Data")]
    [Tooltip("ShopDatabase ScriptableObject containing all ShopItemDefinition assets. Falls back to ShopManager.Database if unassigned.")]
    [SerializeField] private ShopDatabase shopDatabase;

    [Header("Category Tabs (Currency / Cosmetic / Power / Pack / Offer)")]
    [SerializeField] private ShopTabCategory defaultCategory = ShopTabCategory.Currency;
    [SerializeField] private List<ShopCategoryTabBinding> categoryTabs = new List<ShopCategoryTabBinding>
    {
        new ShopCategoryTabBinding { category = ShopTabCategory.Currency },
        new ShopCategoryTabBinding { category = ShopTabCategory.Cosmetic },
        new ShopCategoryTabBinding { category = ShopTabCategory.Power },
        new ShopCategoryTabBinding { category = ShopTabCategory.Pack },
        new ShopCategoryTabBinding { category = ShopTabCategory.Offer }
    };
    [SerializeField] private Color selectedCategoryTabColor = new Color(0.22f, 0.68f, 0.98f, 1f);
    [SerializeField] private Color unselectedCategoryTabColor = new Color(0.18f, 0.24f, 0.36f, 1f);
    [SerializeField, Min(1f)] private float selectedTabScale = 1.2f;
    [SerializeField, Min(0.01f)] private float tabScaleTweenDuration = 0.18f;

    [Header("Item Cards")]
    [FormerlySerializedAs("acclaimText")]
    [SerializeField] private Transform itemsContainer;
    [FormerlySerializedAs("itemCardWidgetTemplate")]
    [SerializeField] private GameObject itemCardPrefab;

    [Header("Optional Animation")]
    [SerializeField] private UIPanelAnimator panelAnimator;

    public event Action OnShopClosed;
    public event Action<ShopTabCategory> OnCategoryChanged;

    private readonly List<ShopItemCardWidget> spawnedWidgets = new List<ShopItemCardWidget>();
    private readonly List<UnityEngine.Events.UnityAction> categoryTabListeners = new List<UnityEngine.Events.UnityAction>();
    private EconomyManager economy;
    private ShopManager shopManager;
    private IAPManager iapManager;
    private ProgressionManager progression;
    private ShopTabCategory activeCategory = ShopTabCategory.All;
    private bool categoryInitialized;
    private bool hasBuiltCurrentCategory;
    private bool buttonsBound;
    private bool subscribed;
    private bool isProcessingDirectPurchase;

    public ShopTabCategory ActiveCategory => activeCategory;
    public IReadOnlyList<ShopItemCardWidget> SpawnedWidgets => spawnedWidgets;
    public IReadOnlyList<ShopCategoryTabBinding> CategoryTabs => categoryTabs;

    private UIPanelAnimator PanelAnimator => panelAnimator;

    private void OnValidate()
    {
        if (categoryTabs == null || categoryTabs.Count == 0)
        {
            categoryTabs = new List<ShopCategoryTabBinding>
            {
                new ShopCategoryTabBinding { category = ShopTabCategory.Currency },
                new ShopCategoryTabBinding { category = ShopTabCategory.Cosmetic },
                new ShopCategoryTabBinding { category = ShopTabCategory.Power },
                new ShopCategoryTabBinding { category = ShopTabCategory.Pack },
                new ShopCategoryTabBinding { category = ShopTabCategory.Offer }
            };
        }
    }

    private ShopTabCategory ResolveInitialTabCategory()
    {
        if (categoryTabs != null && categoryTabs.Count > 0 && categoryTabs[0] != null)
            return categoryTabs[0].category;

        return defaultCategory != ShopTabCategory.All ? defaultCategory : ShopTabCategory.Currency;
    }

    private void Awake()
    {
        if (!categoryInitialized)
        {
            activeCategory = ResolveInitialTabCategory();
            categoryInitialized = true;
        }

        BindButtons();
    }

    private void OnEnable()
    {
        if (!categoryInitialized)
        {
            activeCategory = ResolveInitialTabCategory();
            categoryInitialized = true;
        }

        ResolveReferences();
        BindButtons();

        if (shopManager != null && shopDatabase != null)
            shopManager.SetDatabaseIfNull(shopDatabase);

        Subscribe();
        RefreshAll();
    }

    private void OnDisable()
    {
        hasBuiltCurrentCategory = false;
        Unsubscribe();
        if (categoryTabs != null)
        {
            for (int i = 0; i < categoryTabs.Count; i++)
            {
                if (categoryTabs[i]?.tabButton != null)
                    categoryTabs[i].tabButton.transform.DOKill();
            }
        }
    }

    private void OnDestroy()
    {
        Unsubscribe();
        UnbindButtons();
    }

    private void ResolveReferences()
    {
        if (shopManager == null) shopManager = ShopManager.Instance ?? FindAnyObjectByType<ShopManager>();
        if (economy == null) economy = EconomyManager.Instance ?? FindAnyObjectByType<EconomyManager>();
        if (iapManager == null) iapManager = IAPManager.Instance ?? FindAnyObjectByType<IAPManager>();
        if (progression == null) progression = ProgressionManager.Instance ?? FindAnyObjectByType<ProgressionManager>();
    }

    private void BindButtons()
    {
        if (buttonsBound) return;
        buttonsBound = true;

        categoryTabListeners.Clear();
        if (categoryTabs != null)
        {
            for (int i = 0; i < categoryTabs.Count; i++)
            {
                ShopCategoryTabBinding binding = categoryTabs[i];
                if (binding == null || binding.tabButton == null)
                {
                    categoryTabListeners.Add(null);
                    continue;
                }

                ShopTabCategory capturedCategory = binding.category;
                UnityEngine.Events.UnityAction action = () => OnCategoryTabClicked(capturedCategory);
                categoryTabListeners.Add(action);
                binding.tabButton.onClick.AddListener(action);
            }
        }
    }

    private void UnbindButtons()
    {
        if (!buttonsBound) return;
        buttonsBound = false;

        if (categoryTabs != null)
        {
            for (int i = 0; i < categoryTabs.Count && i < categoryTabListeners.Count; i++)
            {
                if (categoryTabs[i]?.tabButton != null && categoryTabListeners[i] != null)
                    categoryTabs[i].tabButton.onClick.RemoveListener(categoryTabListeners[i]);
            }
        }
        categoryTabListeners.Clear();
    }

    private void Subscribe()
    {
        if (subscribed) return;
        subscribed = true;

        if (progression != null)
            progression.OnProgressionChanged += HandleProgressionChanged;
        if (shopManager != null)
            shopManager.OnItemPurchased += HandleItemPurchased;

        CosmeticService.OnCosmeticsChanged += HandleCosmeticsChanged;
    }

    private void Unsubscribe()
    {
        if (!subscribed) return;
        subscribed = false;

        if (progression != null)
            progression.OnProgressionChanged -= HandleProgressionChanged;
        if (shopManager != null)
            shopManager.OnItemPurchased -= HandleItemPurchased;

        CosmeticService.OnCosmeticsChanged -= HandleCosmeticsChanged;
    }

    // ─────────────────────────────────────────────────────────────
    //  Open / Close
    // ─────────────────────────────────────────────────────────────

    public void OpenShop()
    {
        activeCategory = ResolveInitialTabCategory();
        categoryInitialized = true;
        hasBuiltCurrentCategory = false;

        BindButtons();
        if (PanelAnimator != null) PanelAnimator.PlayIn();
        else gameObject.SetActive(true);

        RefreshAll();
        AnalyticsService.Track(AnalyticsEvents.ShopOpened);
    }

    public void CloseShop()
    {
        if (PanelAnimator != null) PanelAnimator.PlayOut(FinishCloseShop);
        else FinishCloseShop();
    }

    private void FinishCloseShop()
    {
        gameObject.SetActive(false);
        OnShopClosed?.Invoke();
    }

    private void OnBackClicked()
    {
        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);

        if (UIManager.Instance != null)
        {
            if (UIManager.Instance.CurrentScreen == UIPanelType.Shop)
                UIManager.Instance.ShowScreen(UIPanelType.Map);
            else if (UIManager.Instance.IsPanelOpen(UIPanelType.Shop))
                UIManager.Instance.ClosePanelIfOpen(UIPanelType.Shop);
            else
                CloseShop();
        }
        else
        {
            CloseShop();
        }
    }

    public void Show() => OpenShop();
    public void Hide() => CloseShop();

    // ─────────────────────────────────────────────────────────────
    //  Refresh & Category Filtering
    // ─────────────────────────────────────────────────────────────

    public void SelectCategory(ShopTabCategory category)
    {
        categoryInitialized = true;
        activeCategory = category;
        RefreshCategoryTabVisuals();
        RebuildItemCards();
        hasBuiltCurrentCategory = true;
        OnCategoryChanged?.Invoke(activeCategory);
    }

    private void OnCategoryTabClicked(ShopTabCategory category)
    {
        if (categoryInitialized && hasBuiltCurrentCategory && activeCategory == category)
            return;

        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);
        SelectCategory(category);
    }

    private void RefreshCategoryTabVisuals()
    {
        if (categoryTabs == null) return;

        for (int i = 0; i < categoryTabs.Count; i++)
        {
            ShopCategoryTabBinding binding = categoryTabs[i];
            if (binding == null) continue;

            bool isSelected = binding.category == activeCategory;
            Image targetBg = binding.tabBackground != null
                ? binding.tabBackground
                : (binding.tabButton != null ? binding.tabButton.targetGraphic as Image : null);

            if (targetBg != null)
            {
                targetBg.color = isSelected ? selectedCategoryTabColor : unselectedCategoryTabColor;
            }

            if (binding.tabButton != null)
            {
                Transform btnTransform = binding.tabButton.transform;
                btnTransform.DOKill();
                float targetScale = isSelected ? selectedTabScale : 1f;

                if (Application.isPlaying && binding.tabButton.gameObject.activeInHierarchy)
                {
                    btnTransform
                        .DOScale(targetScale, tabScaleTweenDuration)
                        .SetEase(isSelected ? Ease.OutBack : Ease.OutQuad)
                        .SetUpdate(true)
                        .SetLink(binding.tabButton.gameObject);
                }
                else
                {
                    btnTransform.localScale = Vector3.one * targetScale;
                }
            }
        }
    }

    public void RefreshAll()
    {
        if (!categoryInitialized)
        {
            activeCategory = ResolveInitialTabCategory();
            categoryInitialized = true;
        }

        ResolveReferences();
        RefreshCategoryTabVisuals();
        RebuildItemCards();
        hasBuiltCurrentCategory = true;
    }

    private void HandleProgressionChanged()
    {
        UpdateCardStates();
    }

    private void HandleItemPurchased(ShopItemDefinition item)
    {
        if (!isProcessingDirectPurchase)
            RebuildItemCards();
    }

    private void HandleCosmeticsChanged()
    {
        if (!isProcessingDirectPurchase)
            RebuildItemCards();
    }

    private ShopDatabase ResolveDatabase()
    {
        if (shopDatabase != null) return shopDatabase;
        if (shopManager != null && shopManager.Database != null) return shopManager.Database;
        return null;
    }

    private static bool ShouldDisplayItemInCampaignShop(ShopItemDefinition item)
    {
        if (item == null) return false;

        EconomyBalanceConfig balance = EconomyBalanceConfig.Active;
        if (item.Rewards != null)
        {
            for (int i = 0; i < item.Rewards.Count; i++)
            {
                RewardItem r = item.Rewards[i];
                if (r.Type == RewardType.PowerUp && !balance.IsSkillActiveInCampaign(r.ItemId))
                    return false;
            }
        }
        return true;
    }

    private void ClearSpawnedCards()
    {
        for (int i = spawnedWidgets.Count - 1; i >= 0; i--)
        {
            ShopItemCardWidget widget = spawnedWidgets[i];
            if (widget == null)
                continue;

            if (Application.isPlaying)
                Destroy(widget.gameObject);
            else
                DestroyImmediate(widget.gameObject);
        }

        spawnedWidgets.Clear();
    }

    private bool ShouldHideOwnedItem(ShopItemDefinition item)
    {
        if (item == null) return true;
        if (shopManager != null && shopManager.IsItemAlreadyOwned(item))
            return true;
        if (item.IsOneTimePurchase && shopManager != null && shopManager.HasPurchasedOneTime(item.ItemId))
            return true;
        if (ShopItemCardWidget.TryGetSingleCosmeticId(item, out string cosmeticId) && CosmeticService.IsOwned(cosmeticId))
            return true;
        return false;
    }

    private void RebuildItemCards()
    {
        if (itemCardPrefab == null || itemsContainer == null)
            return;

        ClearSpawnedCards();

        ShopDatabase db = ResolveDatabase();
        if (db == null || db.Items == null)
            return;

        foreach (var item in db.Items)
        {
            if (!ShouldDisplayItemInCampaignShop(item)) continue;
            if (ShouldHideOwnedItem(item)) continue;
            if (activeCategory != ShopTabCategory.All && item.ShopTab != activeCategory)
                continue;

            GameObject cardObj = Instantiate(itemCardPrefab, itemsContainer, false);
            if (!cardObj.TryGetComponent(out ShopItemCardWidget widget))
            {
                Debug.LogError("[ShopUI] Assigned itemCardPrefab is missing ShopItemCardWidget component.", this);
                if (Application.isPlaying)
                    Destroy(cardObj);
                else
                    DestroyImmediate(cardObj);
                break;
            }

            cardObj.name = $"ShopCard_{item.ItemId}";
            cardObj.transform.localScale = Vector3.one;
            cardObj.SetActive(true);
            widget.Setup(item, OnBuyClicked, iapManager, shopManager);
            spawnedWidgets.Add(widget);
        }
    }

    private void UpdateCardStates()
    {
        for (int i = 0; i < spawnedWidgets.Count; i++)
        {
            if (spawnedWidgets[i] != null)
                spawnedWidgets[i].Refresh(iapManager, shopManager);
        }
    }

    // ─────────────────────────────────────────────────────────────
    //  Purchase & Shop Ad
    // ─────────────────────────────────────────────────────────────

    private void OnBuyClicked(ShopItemDefinition item)
    {
        if (item == null) return;

        if (shopManager == null)
            shopManager = ShopManager.Instance ?? FindAnyObjectByType<ShopManager>();
        if (shopManager == null) return;

        if (!shopManager.EvaluatePurchase(item, out ShopPurchaseBlockReason blockReason))
        {
            if (blockReason == ShopPurchaseBlockReason.InsufficientCoins || blockReason == ShopPurchaseBlockReason.InsufficientGems)
            {
                AnalyticsService.Track(AnalyticsEvents.ShopPurchaseFailed, new Dictionary<string, object>
                {
                    ["item_id"] = item.ItemId,
                    ["reason"]  = "insufficient_currency"
                });
            }
            UIAudio.Play(UISoundType.ErrorOrLocked);
            UpdateCardStates();
            return;
        }

        isProcessingDirectPurchase = true;
        shopManager.PurchaseItem(item, success =>
        {
            isProcessingDirectPurchase = false;
            if (this == null) return;

            if (success)
            {
                UIAudio.Play(UISoundType.PurchaseSuccess);
                RebuildItemCards();
                CoinUI.TryShowShopPurchaseReward(item, shopManager.LastPurchasedRewardBundle);
            }
            else
            {
                UIAudio.Play(UISoundType.ErrorOrLocked);
                UpdateCardStates();
            }
        });
    }
}
