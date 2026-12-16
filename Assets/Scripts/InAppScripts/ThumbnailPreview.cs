using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Attach to a Thumbnail Image. On click it moves to screen center and scales up.
/// Click thumbnail or dim background to dismiss.
/// </summary>
public class ThumbnailPreview : MonoBehaviour, IPointerClickHandler
{
    [Header("Preview Settings")]
    public float animDuration = 0.25f;

    private Vector3 _originalScale;
    private Vector3 _originalPosition;
    private Transform _originalParent;
    private int _originalSiblingIndex;
    private bool _isExpanded;
    private bool _isAnimating;
    private RectTransform _rect;

    // Overlay objects created once
    private GameObject _overlayGO;
    private Canvas _overlayCanvas;
    private Image _dimBackground;
    private RectTransform _imageHolder;

    private Vector3 _scaleAfterReparent;

    private void Awake()
    {
        _rect = GetComponent<RectTransform>();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_isAnimating) return;

        if (_isExpanded)
            Shrink();
        else
            Expand();
    }

    private void Expand()
    {
        _isExpanded = true;
        _isAnimating = true;

        // Save original state
        _originalParent = _rect.parent;
        _originalSiblingIndex = _rect.GetSiblingIndex();
        _originalPosition = _rect.position;
        _originalScale = _rect.localScale;

        // Create overlay canvas (renders on top of everything)
        EnsureOverlay();
        _overlayGO.SetActive(true);

        // Reparent to overlay — worldPositionStays=true keeps screen position
        _rect.SetParent(_imageHolder, true);
        _scaleAfterReparent = _rect.localScale;

        // Calculate target scale so the thumbnail fills ~40% of screen height
        float thumbHeight = _rect.rect.height * _scaleAfterReparent.y;
        float desiredHeight = Screen.height * 0.4f;
        float targetMultiplier = desiredHeight / Mathf.Max(thumbHeight, 1f);
        Vector3 targetScale = _scaleAfterReparent * targetMultiplier;

        // Animate to screen center + target scale
        Vector3 screenCenter = new Vector3(Screen.width / 2f, Screen.height / 2f, 0f);
        _rect.DOMove(screenCenter, animDuration).SetEase(Ease.OutQuad);
        _rect.DOScale(targetScale, animDuration).SetEase(Ease.OutBack)
            .OnComplete(() => _isAnimating = false);

        // Fade in dim background
        _dimBackground.DOFade(0.7f, animDuration);
    }

    private void Shrink()
    {
        _isAnimating = true;

        // Fade out dim background
        _dimBackground.DOFade(0f, animDuration);

        // Disable dim button immediately so it can't be clicked again
        _dimBackground.raycastTarget = false;

        // Animate back to original position + scale
        _rect.DOMove(_originalPosition, animDuration).SetEase(Ease.InQuad);
        _rect.DOScale(_scaleAfterReparent, animDuration).SetEase(Ease.InBack).OnComplete(() =>
        {
            // Reparent back BEFORE deactivating overlay
            _rect.SetParent(_originalParent, false);
            _rect.SetSiblingIndex(_originalSiblingIndex);
            _rect.localScale = _originalScale;
            _rect.position = _originalPosition;

            _isExpanded = false;
            _isAnimating = false;

            // Re-enable dim raycast for next use, then hide overlay
            _dimBackground.raycastTarget = true;
            _overlayGO.SetActive(false);
        });
    }

    private void EnsureOverlay()
    {
        if (_overlayGO != null) return;

        // Create a dedicated overlay canvas
        _overlayGO = new GameObject("ThumbnailOverlay");
        _overlayCanvas = _overlayGO.AddComponent<Canvas>();
        _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _overlayCanvas.sortingOrder = 999;
        _overlayGO.AddComponent<GraphicRaycaster>();

        // Dim background — click on it to dismiss
        GameObject dimGO = new GameObject("DimBackground");
        dimGO.transform.SetParent(_overlayGO.transform, false);
        _dimBackground = dimGO.AddComponent<Image>();
        _dimBackground.color = new Color(0, 0, 0, 0);
        _dimBackground.raycastTarget = true;

        RectTransform dimRect = dimGO.GetComponent<RectTransform>();
        dimRect.anchorMin = Vector2.zero;
        dimRect.anchorMax = Vector2.one;
        dimRect.offsetMin = Vector2.zero;
        dimRect.offsetMax = Vector2.zero;

        Button dimButton = dimGO.AddComponent<Button>();
        dimButton.transition = Selectable.Transition.None;
        dimButton.onClick.AddListener(DismissFromBackground);

        // Holder for the thumbnail image (sits above the dim background)
        GameObject holderGO = new GameObject("ImageHolder");
        holderGO.transform.SetParent(_overlayGO.transform, false);
        _imageHolder = holderGO.AddComponent<RectTransform>();
        _imageHolder.anchorMin = Vector2.zero;
        _imageHolder.anchorMax = Vector2.one;
        _imageHolder.offsetMin = Vector2.zero;
        _imageHolder.offsetMax = Vector2.zero;

        _overlayGO.SetActive(false);
    }

    private void DismissFromBackground()
    {
        if (_isExpanded && !_isAnimating)
            Shrink();
    }

    private void OnDisable()
    {
        if (_isExpanded && _originalParent != null)
        {
            DOTween.Kill(_rect);
            if (_dimBackground != null) DOTween.Kill(_dimBackground);

            _rect.SetParent(_originalParent, false);
            _rect.localScale = _originalScale;
            _isExpanded = false;
            _isAnimating = false;
        }
    }

    private void OnDestroy()
    {
        if (_overlayGO != null)
            Destroy(_overlayGO);
    }
}
