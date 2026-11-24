using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// UI card widget representing a single owned Player Skin in the Power-Ups Skin sub-tab.
/// Uses visual selection states (highlight / frame color) instead of EQUIP/EQUIPPED text labels.
/// </summary>
public class PowerupSkinItemWidget : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [SerializeField] private Image iconImage;
    [SerializeField] private GameObject selectedHighlight;
    [SerializeField] private Image frameImage;
    [SerializeField] private Color selectedFrameColor = new Color(0.22f, 0.68f, 0.98f, 1f);
    [SerializeField] private Color unselectedFrameColor = Color.white;
    [SerializeField] private Button selectButton;

    public string CosmeticId { get; private set; }
    public bool IsEquipped { get; private set; }
    public Image IconImage => iconImage;
    public GameObject SelectedHighlight => selectedHighlight;
    public Button Button => selectButton != null ? selectButton : GetComponent<Button>();

    private Action onSelectedCallback;
    private Button boundButton;
    private ScrollRect parentScrollRect;

    private ScrollRect ResolveParentScrollRect()
    {
        if (parentScrollRect == null)
        {
            Transform parent = transform.parent;
            if (parent != null)
                parentScrollRect = parent.GetComponentInParent<ScrollRect>();
        }
        return parentScrollRect;
    }

    public void Setup(string cosmeticId, Sprite icon, Color skinTint, bool isEquipped, Action onSelected)
    {
        CosmeticId = cosmeticId ?? string.Empty;
        IsEquipped = isEquipped;
        onSelectedCallback = onSelected;

        if (iconImage != null)
        {
            iconImage.SetSpriteNative(icon);
            iconImage.color = skinTint;
            iconImage.enabled = icon != null;
        }

        if (selectedHighlight != null && selectedHighlight != gameObject)
            selectedHighlight.SetActive(isEquipped);

        if (frameImage != null)
            frameImage.color = isEquipped ? selectedFrameColor : unselectedFrameColor;

        Button target = Button;
        if (boundButton != target)
        {
            if (boundButton != null)
                boundButton.onClick.RemoveListener(HandleClicked);
            boundButton = target;
            if (boundButton != null)
                boundButton.onClick.AddListener(HandleClicked);
        }
    }

    private void OnDestroy()
    {
        if (boundButton != null)
        {
            boundButton.onClick.RemoveListener(HandleClicked);
            boundButton = null;
        }
    }

    private void HandleClicked()
    {
        GameHaptics.Play(HapticEvent.UISelect);
        onSelectedCallback?.Invoke();
    }

    public void OnBeginDrag(PointerEventData e) => ResolveParentScrollRect()?.OnBeginDrag(e);
    public void OnDrag(PointerEventData e) => ResolveParentScrollRect()?.OnDrag(e);
    public void OnEndDrag(PointerEventData e) => ResolveParentScrollRect()?.OnEndDrag(e);
}
