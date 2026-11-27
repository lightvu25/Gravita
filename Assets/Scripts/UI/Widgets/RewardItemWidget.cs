using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Single reward item entry displayed inside <see cref="CoinUI"/> (RewardPopup).
/// Shows the item sprite at native size with pure numeric amount (or icon-only for non-stackables).
/// </summary>
public class RewardItemWidget : MonoBehaviour
{
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text amountText;

    public Image IconImage => iconImage;
    public TMP_Text AmountText => amountText;
    public RewardType BoundType { get; private set; }
    public int DisplayedAmount { get; private set; }
    public bool IsShowingNumber { get; private set; }

    public void BindReferences(Image icon, TMP_Text amount)
    {
        iconImage = icon;
        amountText = amount;
    }

    public void EnsureReferences()
    {
        if (iconImage == null)
            iconImage = GetComponentInChildren<Image>(true);

        if (amountText == null)
            amountText = GetComponentInChildren<TMP_Text>(true);
    }

    public void Setup(
        RewardType type,
        Sprite icon,
        Color tint,
        int amount,
        bool showNumber,
        bool animateCurrency)
    {
        EnsureReferences();

        BoundType = type;
        IsShowingNumber = showNumber;
        DisplayedAmount = showNumber ? Mathf.Max(0, amount) : 0;

        if (iconImage != null)
        {
            if (icon != null)
            {
                iconImage.SetSpriteNative(icon);
                iconImage.preserveAspect = true;
                iconImage.color = tint;
                iconImage.enabled = true;
            }
            else
            {
                iconImage.enabled = false;
            }
        }

        if (amountText != null)
        {
            amountText.gameObject.SetActive(showNumber);

            if (showNumber)
            {
                if (type == RewardType.Coins)
                    CurrencyUI.Set(amountText, DisplayedAmount, animateCurrency);
                else
                    amountText.text = DisplayedAmount.ToString();
            }
            else
            {
                amountText.text = string.Empty;
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(amountText.rectTransform);
        }

        if (transform is RectTransform rt)
            LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
    }

    public void PlayPunchScale()
    {
        if (!Application.isPlaying)
            return;

        transform.DOKill();
        transform.localScale = Vector3.one;
        transform.DOPunchScale(Vector3.one * 0.12f, 0.18f, 6, 0.8f)
            .SetUpdate(true)
            .SetLink(gameObject);
    }

    public void KillTweens()
    {
        transform.DOKill();
        transform.localScale = Vector3.one;
    }

    private void OnDisable()
    {
        KillTweens();
    }

    private void OnDestroy()
    {
        KillTweens();
    }
}
