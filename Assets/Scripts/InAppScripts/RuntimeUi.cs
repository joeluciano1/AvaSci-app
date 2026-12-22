using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Color = UnityEngine.Color;

/// <summary>
/// A small uGUI screen builder for screens made at runtime (patient mode, the home-patient form), so they
/// need no scene changes. Each instance is its own overlay canvas above the app, with full-screen pages
/// (a scrolling column with buttons) or a camera overlay (big number plus a dark card at the bottom).
/// While the PDF's graph screenshots are taken (ButtonHandler.CapturingGraphs) the canvas hides itself,
/// because those shots read the screen.
/// </summary>
public class RuntimeUi : MonoBehaviour
{
    public static readonly Color Ink = new Color32(0x1F, 0x29, 0x37, 0xFF);
    public static readonly Color Muted = new Color32(0x4B, 0x55, 0x63, 0xFF);
    public static readonly Color Accent = new Color32(0x0F, 0x76, 0x6E, 0xFF);
    public static readonly Color SecondaryFill = new Color32(0xF3, 0xF4, 0xF6, 0xFF);
    public static readonly Color FieldFill = new Color32(0xF9, 0xFA, 0xFB, 0xFF);
    public static readonly Color Line = new Color32(0xD1, 0xD5, 0xDB, 0xFF);
    public static readonly Color Danger = new Color32(0xB9, 0x1C, 0x1C, 0xFF);
    public static readonly Color CardDark = new Color(0f, 0f, 0f, 0.72f);

    private Canvas _canvas;
    private RectTransform _safeArea;
    private Rect _lastSafeArea;
    private GameObject _current;
    private TMP_Text _dots;
    private TMP_FontAsset _font;

    public static RuntimeUi Create(string name, int sortingOrder)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var ui = go.AddComponent<RuntimeUi>();
        ui._canvas = go.AddComponent<Canvas>();
        ui._canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        ui._canvas.sortingOrder = sortingOrder;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();

        var safe = new GameObject("SafeArea", typeof(RectTransform));
        safe.transform.SetParent(go.transform, false);
        ui._safeArea = (RectTransform)safe.transform;
        ui.ApplySafeArea();

        var rm = ReferenceManager.instance;
        ui._font = rm != null && rm.UsernameText != null ? rm.UsernameText.font : TMP_Settings.defaultFontAsset;
        return ui;
    }

    private void Update()
    {
        _canvas.enabled = !ButtonHandler.CapturingGraphs;
        if (_lastSafeArea != Screen.safeArea) ApplySafeArea();
        if (_dots != null) _dots.text = new string('.', 1 + (int)(Time.unscaledTime * 2f) % 3);
    }

    private void ApplySafeArea()
    {
        _lastSafeArea = Screen.safeArea;
        if (Screen.width <= 0 || Screen.height <= 0)
        {
            _safeArea.anchorMin = Vector2.zero;
            _safeArea.anchorMax = Vector2.one;
            _safeArea.offsetMin = _safeArea.offsetMax = Vector2.zero;
            return;
        }
        _safeArea.anchorMin = new Vector2(_lastSafeArea.xMin / Screen.width, _lastSafeArea.yMin / Screen.height);
        _safeArea.anchorMax = new Vector2(_lastSafeArea.xMax / Screen.width, _lastSafeArea.yMax / Screen.height);
        _safeArea.offsetMin = _safeArea.offsetMax = Vector2.zero;
    }

    // ------------------------------------------------------------------ pages

    public void Show(Transform content) => Show(PageOf(content));

    public void Show(GameObject page)
    {
        if (_current != null && _current != page) Destroy(_current);
        _current = page;
        page.SetActive(true);
    }

    /// <summary>Removes whatever page is showing (the canvas stays).</summary>
    public void Clear()
    {
        if (_current != null) Destroy(_current);
        _current = null;
        _dots = null;
    }

    /// <summary>The page object (the canvas's child) that a content transform belongs to.</summary>
    public GameObject PageOf(Transform t)
    {
        while (t.parent != null && t.parent != _canvas.transform) t = t.parent;
        return t.gameObject;
    }

    /// <summary>A full-screen page: a scrolling column. Returns the column to add content to.</summary>
    public Transform NewPage(bool opaque = true)
    {
        _dots = null;
        // Full-screen blocker behind everything (outside the safe area too), so no tap reaches the app.
        var root = new GameObject("Page", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(_canvas.transform, false);
        Stretch((RectTransform)root.transform);
        root.GetComponent<Image>().color = opaque ? Color.white : new Color(0, 0, 0, 0);
        root.SetActive(false);

        var frame = new GameObject("Frame", typeof(RectTransform));
        frame.transform.SetParent(root.transform, false);
        CopySafeArea((RectTransform)frame.transform);

        var scroll = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D));
        scroll.transform.SetParent(frame.transform, false);
        var srt = (RectTransform)scroll.transform;
        Stretch(srt);
        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(scroll.transform, false);
        var crt = (RectTransform)content.transform;
        crt.anchorMin = new Vector2(0, 1); crt.anchorMax = new Vector2(1, 1); crt.pivot = new Vector2(0.5f, 1);
        crt.offsetMin = crt.offsetMax = Vector2.zero;
        var vl = content.GetComponent<VerticalLayoutGroup>();
        vl.padding = new RectOffset(72, 72, 96, 72);
        vl.spacing = 36;
        vl.childControlWidth = vl.childControlHeight = true;
        vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var sr = scroll.GetComponent<ScrollRect>();
        sr.content = crt; sr.horizontal = false; sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.viewport = srt;
        return content.transform;
    }

    /// <summary>A page with a title, a line of text and optionally a "working" indicator.</summary>
    public GameObject Message(string title, string body, bool spinner)
    {
        var p = NewPage();
        Title(p, title);
        Body(p, body);
        if (spinner) _dots = Text(p, ".", 96, FontStyles.Bold, Accent, TextAlignmentOptions.Center);
        return PageOf(p);
    }

    /// <summary>The camera stays visible: a big number in the middle and a dark card at the bottom.</summary>
    public GameObject Overlay(string number, string text, string buttonLabel, Action onButton)
    {
        _dots = null;
        var root = new GameObject("Overlay", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(_canvas.transform, false);
        Stretch((RectTransform)root.transform);
        root.GetComponent<Image>().color = new Color(0, 0, 0, 0); // blocks taps, shows the camera
        root.SetActive(false);
        var frame = new GameObject("Frame", typeof(RectTransform));
        frame.transform.SetParent(root.transform, false);
        CopySafeArea((RectTransform)frame.transform);

        if (!string.IsNullOrEmpty(number))
        {
            // A dark square behind the number keeps it readable over any camera picture. (No TMP outline:
            // setting outlineWidth on text under an inactive page throws.)
            var back = new GameObject("NumberBack", typeof(RectTransform), typeof(Image));
            back.transform.SetParent(frame.transform, false);
            var brt = (RectTransform)back.transform;
            brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.66f);
            brt.sizeDelta = new Vector2(440, 440);
            back.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);
            back.GetComponent<Image>().raycastTarget = false;
            var n = Text(back.transform, number, 300, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            Stretch((RectTransform)n.transform);
        }

        var card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        card.transform.SetParent(frame.transform, false);
        var crt = (RectTransform)card.transform;
        crt.anchorMin = new Vector2(0, 0); crt.anchorMax = new Vector2(1, 0); crt.pivot = new Vector2(0.5f, 0);
        crt.offsetMin = new Vector2(36, 36); crt.offsetMax = new Vector2(-36, 36);
        card.GetComponent<Image>().color = CardDark;
        var vl = card.GetComponent<VerticalLayoutGroup>();
        vl.padding = new RectOffset(48, 48, 48, 48);
        vl.spacing = 32;
        vl.childControlWidth = vl.childControlHeight = true;
        vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
        card.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        Text(card.transform, text, 46, FontStyles.Normal, Color.white, TextAlignmentOptions.Center);
        if (!string.IsNullOrEmpty(buttonLabel)) Button(card.transform, buttonLabel, false, onButton);
        return root;
    }

    /// <summary>
    /// The camera stays visible: a dark card at the bottom with a heading, an instruction, a status line the
    /// caller updates (for example "whole body in view") and a column of buttons.
    /// </summary>
    public GameObject CameraCard(string heading, string body, (string label, bool primary, Action onClick)[] buttons,
        out TextMeshProUGUI status)
    {
        _dots = null;
        var root = new GameObject("CameraCard", typeof(RectTransform), typeof(Image));
        root.transform.SetParent(_canvas.transform, false);
        Stretch((RectTransform)root.transform);
        root.GetComponent<Image>().color = new Color(0, 0, 0, 0); // blocks taps, shows the camera
        root.SetActive(false);
        var frame = new GameObject("Frame", typeof(RectTransform));
        frame.transform.SetParent(root.transform, false);
        CopySafeArea((RectTransform)frame.transform);

        var card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        card.transform.SetParent(frame.transform, false);
        var crt = (RectTransform)card.transform;
        crt.anchorMin = new Vector2(0, 0); crt.anchorMax = new Vector2(1, 0); crt.pivot = new Vector2(0.5f, 0);
        crt.offsetMin = new Vector2(36, 36); crt.offsetMax = new Vector2(-36, 36);
        card.GetComponent<Image>().color = CardDark;
        var vl = card.GetComponent<VerticalLayoutGroup>();
        vl.padding = new RectOffset(48, 48, 44, 44);
        vl.spacing = 24;
        vl.childControlWidth = vl.childControlHeight = true;
        vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
        card.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        Text(card.transform, heading, 56, FontStyles.Bold, Color.white, TextAlignmentOptions.Left);
        Text(card.transform, body, 40, FontStyles.Normal, Color.white, TextAlignmentOptions.Left);
        status = Text(card.transform, "", 42, FontStyles.Bold, new Color32(0xFD, 0xE6, 0x8A, 0xFF), TextAlignmentOptions.Left);
        foreach (var b in buttons) Button(card.transform, b.label, b.primary, b.onClick);
        return root;
    }

    // ------------------------------------------------------------------ content

    public TextMeshProUGUI Title(Transform parent, string text) =>
        Text(parent, text, 68, FontStyles.Bold, Ink, TextAlignmentOptions.Left);

    public TextMeshProUGUI Body(Transform parent, string text, bool small = false) =>
        Text(parent, text, small ? 36 : 44, FontStyles.Normal, small ? Muted : Ink, TextAlignmentOptions.Left);

    public TextMeshProUGUI Label(Transform parent, string text) =>
        Text(parent, text, 36, FontStyles.Bold, Muted, TextAlignmentOptions.Left);

    public void Steps(Transform parent, string[] steps)
    {
        for (int i = 0; i < steps.Length; i++)
            Text(parent, $"{i + 1}.  {steps[i]}", 40, FontStyles.Normal, Ink, TextAlignmentOptions.Left);
    }

    public TextMeshProUGUI Text(Transform parent, string text, float size, FontStyles style, Color color, TextAlignmentOptions align)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (_font != null) t.font = _font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.raycastTarget = false;
        return t;
    }

    public Button Button(Transform parent, string label, bool primary, Action onClick)
    {
        var go = new GameObject("Button " + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        var le = go.GetComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = 150;
        var img = go.GetComponent<Image>();
        img.color = primary ? Accent : SecondaryFill;
        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() => onClick?.Invoke());
        var t = Text(go.transform, label, 48, FontStyles.Bold, primary ? Color.white : Ink, TextAlignmentOptions.Center);
        Stretch((RectTransform)t.transform);
        return btn;
    }

    /// <summary>A column of full-width buttons where one is picked (shown filled). For longer labels.</summary>
    public void ChoiceList(Transform parent, string[] options, int picked, Action<int> onPick)
    {
        var images = new Image[options.Length];
        var labels = new TextMeshProUGUI[options.Length];
        void Paint(int sel)
        {
            for (int k = 0; k < options.Length; k++)
            {
                images[k].color = k == sel ? Accent : SecondaryFill;
                labels[k].color = k == sel ? Color.white : Ink;
            }
        }
        for (int i = 0; i < options.Length; i++)
        {
            int index = i;
            var go = new GameObject("Option " + options[i], typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = 120;
            images[i] = go.GetComponent<Image>();
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = images[i];
            labels[i] = Text(go.transform, options[i], 42, FontStyles.Bold, Ink, TextAlignmentOptions.Center);
            labels[i].textWrappingMode = TextWrappingModes.NoWrap;
            labels[i].enableAutoSizing = true;
            labels[i].fontSizeMin = 28;
            labels[i].fontSizeMax = 42;
            var lrt = (RectTransform)labels[i].transform;
            Stretch(lrt);
            lrt.offsetMin = new Vector2(24, 0); lrt.offsetMax = new Vector2(-24, 0);
            btn.onClick.AddListener(() => { Paint(index); onPick?.Invoke(index); });
        }
        Paint(picked);
    }

    /// <summary>A row of buttons where one is picked (shown filled). onPick gets the index.</summary>
    public void Choice(Transform parent, string[] options, int picked, Action<int> onPick)
    {
        var row = new GameObject("Choice", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        row.GetComponent<LayoutElement>().minHeight = row.GetComponent<LayoutElement>().preferredHeight = 130;
        var hl = row.GetComponent<HorizontalLayoutGroup>();
        hl.spacing = 20;
        hl.childControlWidth = hl.childControlHeight = true;
        hl.childForceExpandWidth = hl.childForceExpandHeight = true;
        var images = new Image[options.Length];
        var labels = new TextMeshProUGUI[options.Length];
        void Paint(int sel)
        {
            for (int k = 0; k < options.Length; k++)
            {
                images[k].color = k == sel ? Accent : SecondaryFill;
                labels[k].color = k == sel ? Color.white : Ink;
            }
        }
        for (int i = 0; i < options.Length; i++)
        {
            int index = i;
            var go = new GameObject("Option " + options[i], typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(row.transform, false);
            images[i] = go.GetComponent<Image>();
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = images[i];
            labels[i] = Text(go.transform, options[i], 40, FontStyles.Bold, Ink, TextAlignmentOptions.Center);
            labels[i].textWrappingMode = TextWrappingModes.NoWrap;
            labels[i].enableAutoSizing = true;
            labels[i].fontSizeMin = 24;
            labels[i].fontSizeMax = 40;
            var lrt = (RectTransform)labels[i].transform;
            Stretch(lrt);
            lrt.offsetMin = new Vector2(12, 0); lrt.offsetMax = new Vector2(-12, 0);
            btn.onClick.AddListener(() => { Paint(index); onPick?.Invoke(index); });
        }
        Paint(picked);
    }

    /// <summary>A one-line text field.</summary>
    public TMP_InputField Input(Transform parent, string placeholder, TMP_InputField.ContentType type)
    {
        var go = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(TMP_InputField), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        var le = go.GetComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = 130;
        go.GetComponent<Image>().color = FieldFill;

        var area = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
        area.transform.SetParent(go.transform, false);
        var art = (RectTransform)area.transform;
        Stretch(art);
        art.offsetMin = new Vector2(36, 12); art.offsetMax = new Vector2(-36, -12);

        var ph = Text(area.transform, placeholder, 44, FontStyles.Normal, Muted, TextAlignmentOptions.Left);
        ph.textWrappingMode = TextWrappingModes.NoWrap;
        ph.verticalAlignment = VerticalAlignmentOptions.Middle;
        Stretch((RectTransform)ph.transform);
        var txt = Text(area.transform, "", 44, FontStyles.Normal, Ink, TextAlignmentOptions.Left);
        txt.textWrappingMode = TextWrappingModes.NoWrap;
        txt.verticalAlignment = VerticalAlignmentOptions.Middle;
        Stretch((RectTransform)txt.transform);

        var input = go.GetComponent<TMP_InputField>();
        input.textViewport = art;
        input.textComponent = txt;
        input.placeholder = ph;
        input.fontAsset = _font;
        input.pointSize = 44;
        input.contentType = type;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.targetGraphic = go.GetComponent<Image>();
        // Type straight into the field (no separate iOS text box above the keyboard), and show which field
        // is active: Joe (18 Dec) could not tell which field he was typing in.
        input.shouldHideMobileInput = true;
        var outline = go.AddComponent<Outline>();
        outline.effectColor = Accent;
        outline.effectDistance = new Vector2(4, -4);
        outline.enabled = false;
        var fill = go.GetComponent<Image>();
        input.onSelect.AddListener(_ => { outline.enabled = true; fill.color = new Color32(0xEC, 0xFD, 0xF5, 0xFF); });
        input.onDeselect.AddListener(_ => { outline.enabled = false; fill.color = FieldFill; });
        return input;
    }

    // ------------------------------------------------------------------ layout helpers

    private void CopySafeArea(RectTransform rt)
    {
        rt.anchorMin = _safeArea.anchorMin;
        rt.anchorMax = _safeArea.anchorMax;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
