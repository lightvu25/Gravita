using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// UI widget representing a single Shop Item Card.
/// Supports GDD v1.0 states:
///   - Price display ("100", "FREE", "$2.99") with automatic currency icon toggling.
///   - Skill Charge Cap reached (12/12/8): "MAX CAP" disabled state.
///   - Insufficient currency: buyButton non-interactable (no status text spam).
/// </summary>
public class ShopItemCardWidget : MonoBehaviour
{
    [Header("Visuals & Icon")]
    [Tooltip("Image component that displays this shop item's unique Sprite icon.")]
    [FormerlySerializedAs("icon")]
    [SerializeField] private Image iconImage;

    [Tooltip("Optional Image component for displaying the cost currency icon (Coins/Gems).")]
    [SerializeField] private Image costCurrencyIcon;

    [Header("Text Elements")]
    [Tooltip("Displays the shop item's name.")]
    [SerializeField] private TMP_Text nameText;

    [Tooltip("Displays the shop item's description (or reward contents if description is empty).")]
    [SerializeField] private TMP_Text descriptionText;

    [Tooltip("Optional separate text for reward contents.")]
    [SerializeField] private TMP_Text contentsText;

    [Tooltip("Displays the item's cost text (e.g. 'FREE', '100', 'EQUIP', 'MAX CAP', 'OWNED') on or near the buy button.")]
    [FormerlySerializedAs("priceText")]
    [FormerlySerializedAs("buyLabel")]
    [SerializeField] private TMP_Text costText;

    [Header("Interaction")]
    [Tooltip("Button clicked to purchase, claim, or equip this shop item.")]
    [SerializeField] private Button buyButton;

    private ShopItemDefinition boundItem;
    private Action<ShopItemDefinition> onBuyCallback;
    private bool buttonBound;

    public ShopItemDefinition Item => boundItem;
    public Image IconImage => iconImage;
    public TMP_Text CostText => costText;

    private void Awake()
    {
        if (buyButton == null)
            buyButton = GetComponent<Button>();
        ResolveCostCurrencyIconIfNeeded();
    }

    private void ResolveCostCurrencyIconIfNeeded()
    {
        if (costCurrencyIcon != null || buyButton == null)
            return;

        Image[] childImages = buyButton.GetComponentsInChildren<Image>(true);
        for (int i = 0; i < childImages.Length; i++)
        {
            Image candidate = childImages[i];
            if (candidate == null || candidate.gameObject == buyButton.gameObject || candidate == buyButton.targetGraphic)
                continue;

            if (string.Equals(candidate.gameObject.name, "Icon", StringComparison.OrdinalIgnoreCase))
            {
                costCurrencyIcon = candidate;
                return;
            }
        }
    }

    private void OnDestroy()
    {
        if (buttonBound && buyButton != null)
        {
            buyButton.onClick.RemoveListener(HandleBuyClicked);
            buttonBound = false;
        }
    }

    public void Setup(
        ShopItemDefinition item,
        Action<ShopItemDefinition> onBuyClicked,
        IAPManager iapManager = null,
        ShopManager shopManager = null)
    {
        if (buyButton == null)
            buyButton = GetComponent<Button>();

        boundItem = item;
        onBuyCallback = onBuyClicked;

        if (buyButton != null && !buttonBound)
        {
            buyButton.onClick.AddListener(HandleBuyClicked);
            buttonBound = true;
        }

        Refresh(iapManager, shopManager);
    }

    public void Refresh(IAPManager iapManager = null, ShopManager shopManager = null)
    {
        if (boundItem == null) return;

        ResolveCostCurrencyIconIfNeeded();

        if (iconImage != null && boundItem.Icon != null)
        {
            iconImage.SetSpriteNative(boundItem.Icon);
            iconImage.preserveAspect = true;
            iconImage.color = ResolveItemIconTint(boundItem);
            iconImage.enabled = true;
        }

        if (nameText != null)
            nameText.text = boundItem.DisplayName;

        string formattedContents = FormatContents(boundItem);
        if (descriptionText != null)
        {
            descriptionText.text = !string.IsNullOrWhiteSpace(boundItem.Description)
                ? boundItem.Description
                : formattedContents;
        }

        if (contentsText != null)
            contentsText.text = formattedContents;

        EvaluateButtonDisplayState(
            boundItem,
            iapManager,
            shopManager,
            out string buttonLabel,
            out bool interactable,
            out bool showCurrencyIcon);

        if (costCurrencyIcon != null)
        {
            if (showCurrencyIcon && boundItem.CostIcon != null)
            {
                costCurrencyIcon.sprite = boundItem.CostIcon;
                costCurrencyIcon.gameObject.SetActive(true);
            }
            else
            {
                costCurrencyIcon.gameObject.SetActive(false);
            }
        }

        if (costText != null)
            costText.text = buttonLabel;

        if (buyButton != null)
            buyButton.interactable = interactable;
    }

    private static Color ResolveItemIconTint(ShopItemDefinition item)
    {
        if (TryGetSingleCosmeticId(item, out string cosmeticId))
        {
            CosmeticDefinition cosmetic = CosmeticService.ResolveDefinition(cosmeticId);
            if (cosmetic != null)
                return cosmetic.PlayerTint;
        }

        return Color.white;
    }

    public static void EvaluateButtonDisplayState(
        ShopItemDefinition item,
        IAPManager iapManager,
        ShopManager shopManager,
        out string buttonLabel,
        out bool interactable)
    {
        EvaluateButtonDisplayState(item, iapManager, shopManager, out buttonLabel, out interactable, out _);
    }

    public static void EvaluateButtonDisplayState(
        ShopItemDefinition item,
        IAPManager iapManager,
        ShopManager shopManager,
        out string buttonLabel,
        out bool interactable,
        out bool showCurrencyIcon)
    {
        if (item == null)
        {
            buttonLabel = "FREE";
            interactable = false;
            showCurrencyIcon = false;
            return;
        }

        bool usesCurrencyIcon = !item.IsFree
            && (item.CostType == ShopCostType.Coins || item.CostType == ShopCostType.Gems);

        if (shopManager != null && !shopManager.EvaluatePurchase(item, out ShopPurchaseBlockReason blockReason))
        {
            if (blockReason == ShopPurchaseBlockReason.SkillCapExceeded)
            {
                buttonLabel = "MAX CAP";
                interactable = false;
                showCurrencyIcon = false;
                return;
            }

            buttonLabel = FormatCost(item, iapManager);
            interactable = false;
            showCurrencyIcon = usesCurrencyIcon;
            return;
        }

        buttonLabel = FormatCost(item, iapManager);
        interactable = true;
        showCurrencyIcon = usesCurrencyIcon;
    }

    public static bool TryGetSingleCosmeticId(ShopItemDefinition item, out string cosmeticId)
    {
        cosmeticId = string.Empty;
        if (item == null || item.Rewards == null)
            return false;

        string found = string.Empty;
        for (int i = 0; i < item.Rewards.Count; i++)
        {
            RewardItem r = item.Rewards[i];
            if (r.Type == RewardType.Cosmetic && !string.IsNullOrEmpty(r.ItemId))
            {
                if (!string.IsNullOrEmpty(found))
                    return false; // Multi-cosmetic bundle
                found = r.ItemId;
            }
            else if (r.Amount > 0)
            {
                return false; // Mixed bundle (e.g., Starter Pack)
            }
        }

        cosmeticId = found;
        return !string.IsNullOrEmpty(cosmeticId);
    }

    public static string FormatCost(ShopItemDefinition item, IAPManager iapManager = null)
    {
        if (item == null) return "FREE";
        return item.GetFormattedCostText(iapManager);
    }

    public static string FormatContents(ShopItemDefinition item)
    {
        if (item == null) return string.Empty;

        if (item.Category == ShopItemCategory.GemPack && item.TotalPackGems > 0)
        {
            return item.BonusGemsAmount > 0
                ? $"{item.BaseGemsAmount} + {item.BonusGemsAmount} Bonus Gems"
                : $"{item.TotalPackGems} Gems";
        }

        if (item.Rewards == null || item.Rewards.Count == 0)
        {
            return item.GrantsRemoveInterstitialAds ? "No Interstitial Ads" : string.Empty;
        }

        var parts = new List<string>(item.Rewards.Count + 1);
        for (int i = 0; i < item.Rewards.Count; i++)
        {
            var r = item.Rewards[i];
            parts.Add(string.IsNullOrEmpty(r.ItemId) ? $"{r.Amount} {r.Type}" : $"{r.Amount}x {r.ItemId}");
        }

        if (item.GrantsRemoveInterstitialAds)
            parts.Add("No Interstitial Ads");

        return string.Join(", ", parts);
    }

    private void HandleBuyClicked()
    {
        if (boundItem == null)
            return;

        GameHaptics.Play(HapticEvent.UISelect);
        onBuyCallback?.Invoke(boundItem);
    }
}
