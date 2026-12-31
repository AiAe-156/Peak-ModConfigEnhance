#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Zorro.Settings;
using PEAKLib.UI.Elements;
using PEAKLib.ModConfig.SettingOptions.SettingUI;
using Object = UnityEngine.Object;

namespace ModConfigEnhance;

internal static class LinkageVisuals
{
    private static TMP_FontAsset? _symbols;
    private static bool _tried;
    private const char Right = '\uE76C';
    private static Color ArrowColor => ModConfigLook.IsDark
        ? new Color32(147,195,255,255) : new Color32(59,182,255,255);
    internal static Color GuideColor => ModConfigLook.IsDark
        ? new Color32(177,141,204,148) : new Color32(130,159,174,148);

    internal static Color Tint(LinkSignal signal)
    {
        bool night = ModConfigLook.IsDark;
        return signal switch
        {
            LinkSignal.Added => night ? new Color32(255,210,122,255) : new Color32(255,194,71,255),
            LinkSignal.Removed => night ? new Color32(201,236,131,255) : new Color32(182,217,87,255),
            _ => night ? new Color32(112,227,242,255) : new Color32(57,214,232,255)
        };
    }

    internal static Image Rect(Transform parent, string name, float left = 0f)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement)).GetComponent<Image>();
        image.GetComponent<LayoutElement>().ignoreLayout = true;
        image.raycastTarget = false;
        var rect = image.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, 0);
        rect.offsetMax = Vector2.zero;
        return image;
    }

    private static TMP_FontAsset? Symbols()
    {
        if (_tried) return _symbols;
        _tried = true;
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segmdl2.ttf");
            if (!File.Exists(path)) return null;
            var asset = TMP_FontAsset.CreateFontAsset(path, 0, 64, 6, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 128, 128);
            if (asset == null) return null;
            _symbols = asset;
            if (!asset.HasCharacter(Right, false, true)) { Release(); _tried = true; return null; }
            Object.DontDestroyOnLoad(asset);
            Object.DontDestroyOnLoad(asset.material);
            foreach (var atlas in asset.atlasTextures) Object.DontDestroyOnLoad(atlas);
        }
        catch (Exception) { Release(); _tried = true; }
        return _symbols;
    }

    internal static void Release()
    {
        if (_symbols != null)
        {
            foreach (var atlas in _symbols.atlasTextures) if (atlas != null) Object.Destroy(atlas);
            Object.Destroy(_symbols.material);
            Object.Destroy(_symbols);
        }
        _symbols = null;
        _tried = false;
    }

    internal static RectTransform Chevron(Transform parent, float x)
    {
        var rect = new GameObject("LinkageChevron",typeof(RectTransform),typeof(LayoutElement)).GetComponent<RectTransform>();
        rect.SetParent(parent,false);
        rect.GetComponent<LayoutElement>().ignoreLayout = true;
        rect.anchorMin = rect.anchorMax = new Vector2(0,.5f);
        rect.sizeDelta = new Vector2(17,17);
        rect.anchoredPosition = new Vector2(x,0);
        var font = Symbols();
        if (font != null)
        {
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            label.font = font;
            label.fontSharedMaterial = font.material;
            label.fontSize = 13;
            label.alignment = TextAlignmentOptions.Center;
            label.overflowMode = TextOverflowModes.Overflow;
            label.color = ArrowColor;
            label.text = Right.ToString();
        }
        else
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Image stroke = Rect(rect, "Stroke");
                stroke.color = ArrowColor;
                var part = stroke.rectTransform;
                part.anchorMin = part.anchorMax = new Vector2(.5f,.5f);
                part.sizeDelta = new Vector2(8,2);
                part.anchoredPosition = new Vector2(0,sign * 2.4f);
                part.localRotation = Quaternion.Euler(0,0,-45f * sign);
            }
        }
        return rect;
    }

    internal static void ColorArrow(RectTransform arrow)
    {
        foreach (var graphic in arrow.GetComponentsInChildren<Graphic>(true))
            graphic.color = ArrowColor;
    }

    // The native row already has a background. A dark translucent wash preserves contrast.
    private static Color InsetColor => ModConfigLook.IsDark
        ? new Color32(18, 12, 31, 64) : new Color32(9, 22, 36, 64);

    internal static void Retint(SettingsUICell cell)
    {
        if (cell.transform.Find("LinkageInset") is RectTransform panel)
            panel.GetComponent<Image>().color = InsetColor;
        if (cell.m_text != null && cell.m_text.transform.Find("LinkageChevron") is RectTransform arrow)
            ColorArrow(arrow);
        if (cell.m_text != null && cell.m_text.transform.Find("LinkageGuide") is RectTransform guide && cell.GetComponent<LinkageFlash>() == null)
            guide.GetComponent<Image>().color = GuideColor;
    }

    internal static void Point(RectTransform arrow, bool expanded, bool animate)
    {
        var turn = arrow.GetComponent<Turn>() ?? arrow.gameObject.AddComponent<Turn>();
        turn.Set(expanded ? -90f : 0f, animate);
    }

    private sealed class Turn : MonoBehaviour
    {
        private float _from, _to, _start;
        internal void Set(float target, bool animate)
        {
            if (enabled && _to == target && animate) return;
            _from = Mathf.DeltaAngle(0f, transform.localEulerAngles.z);
            _start = Time.unscaledTime;
            _to = target;
            enabled = animate && !Mathf.Approximately(_from,target);
            if (!enabled) transform.localRotation = Quaternion.Euler(0,0,target);
        }
        private void Update()
        {
            float elapsed = Mathf.Clamp01((Time.unscaledTime - _start) / .21f);
            transform.localRotation = Quaternion.Euler(0,0,Mathf.Lerp(_from,_to,1f-Mathf.Pow(1f-elapsed,3f)));
            if (elapsed >= 1f) enabled = false;
        }
    }

    internal static void Fit(SettingsUICell cell, int depth, bool arrow)
    {
        var title = cell.m_text;
        if (title == null) return;
        var frame = (RectTransform)cell.transform;
        var controls = cell.m_settingsContentParent;
        float inset = depth * 24f;
        bool stacked = false;
        if (controls != null)
        {
            stacked = controls.GetComponentsInChildren<Transform>(true).Any(child => child.name == "UI_MainMenuButton_ClearButton" && child.gameObject.activeSelf);
            float boxHeight = depth == 0 ? 34f : depth == 1 ? 27f : 24f;
            foreach (var item in controls.GetComponentsInChildren<Selectable>(true))
            {
                if (item is not (TMP_Dropdown or TMP_InputField or Slider)) continue;
                ((RectTransform)item.transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,boxHeight);
                var caption = item is TMP_Dropdown dropdown ? dropdown.captionText : (item as TMP_InputField)?.textComponent;
                if (caption != null)
                {
                    caption.fontSizeMax = depth == 0 ? 15 : depth == 1 ? 14 : 13;
                    caption.fontSize = caption.fontSizeMax;
                }
                if (item is Slider slider && depth > 0 && slider.handleRect != null)
                    slider.handleRect.localScale = Vector3.one * (depth == 1 ? .84f : .75f);
            }
            if (controls.GetComponentInChildren<InputBindingSettingUI>(true) is { } binding &&
                SettingCellExtras.KeyBox(binding.transform) is { } box)
                box.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,boxHeight);
            foreach (var button in controls.GetComponentsInChildren<PeakMenuButton>(true))
            {
                if (button.name is not ("UI_MainMenuButton_ClearButton" or "UI_MainMenuButton_DefaultsButton")) continue;
                var rect = button.RectTransform;
                float buttonHeight = stacked ? 18f : depth == 0 ? 25f : depth == 1 ? 20f : 18f;
                rect.sizeDelta = new Vector2(depth == 0 ? 68f : 60f,buttonHeight);
                if (stacked) rect.anchoredPosition = new Vector2(rect.anchoredPosition.x,button.name.EndsWith("ClearButton") ? -10f : 10f);
                if (button.Text != null) button.Text.fontSizeMax = depth == 0 ? 13 : depth == 1 ? 12 : 11;
            }
        }
        float height = LinkageFeedback.Height(depth,stacked);
        var layout = cell.GetComponent<LayoutElement>() ?? cell.gameObject.AddComponent<LayoutElement>();
        layout.minHeight = layout.preferredHeight = height;
        layout.flexibleHeight = 0;
        frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
        title.fontSizeMax = depth == 0 ? 18f : depth == 1 ? 15f : 14f;
        title.fontSize = title.fontSizeMax;
        title.rectTransform.offsetMin += Vector2.right * (inset + (arrow ? 16f : 0f));
        if (depth == 0) return;
        Image? backdrop = ModConfigPaperStyle.FindBackdrop(cell.gameObject);
        if (backdrop != null && backdrop.transform != frame && !title.transform.IsChildOf(backdrop.transform) &&
            (controls == null || !controls.transform.IsChildOf(backdrop.transform)))
            backdrop.rectTransform.offsetMin += Vector2.right * inset;
        var panel = Rect(frame,"LinkageInset",inset);
        panel.transform.SetSiblingIndex(backdrop != null && backdrop.transform.parent == frame ? backdrop.transform.GetSiblingIndex()+1 : 0);
        panel.color = InsetColor;
        var guide = Rect(title.transform,"LinkageGuide");
        guide.rectTransform.anchorMax = Vector2.up;
        float start = title.margin.x - (arrow ? 25f : 9f);
        guide.rectTransform.offsetMin = new Vector2(start,5f);
        guide.rectTransform.offsetMax = new Vector2(start+1.5f,-5f);
        guide.color = GuideColor;
    }
}

internal sealed class LinkageFlash : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private Image? _fill, _guide;
    private LinkSignal _signal;
    private float _start;
    private bool _night;
    private bool _side;
    private bool _settled;
    private readonly List<Image> _dots = new();
    private LinkSignal[] _kinds = Array.Empty<LinkSignal>();
    private RectTransform? _caption;
    private float _captionRight;
    private static Sprite? _circle;
    private string _hint = "";
    private GameObject? _tip;

    internal static void Sidebar(GameObject root,List<(LinkSignal Signal,string Label)>? signals)
    {
        if (signals == null || signals.Count == 0)
        {
            Show(root,LinkSignal.None);
            return;
        }
        string hint = string.Join("\n",signals.Select(item => item.Label).Distinct().Take(6));
        var old = root.GetComponent<LinkageFlash>();
        var kinds = LinkageFeedback.Dots(signals.Select(item => item.Signal));
        if (kinds.Length == 0) { Show(root,LinkSignal.None); return; }
        bool replay = old == null || old._hint != hint || !old._kinds.SequenceEqual(kinds);
        if (old != null && replay) old.RemoveHint();
        var flash = old ?? root.AddComponent<LinkageFlash>();
        flash._hint = hint;
        flash._kinds = kinds;
        if (flash._caption == null && root.GetComponentInChildren<TextMeshProUGUI>(true) is { } title)
        {
            flash._caption = title.rectTransform;
            flash._captionRight = flash._caption.offsetMax.x;
        }
        if (flash._caption != null)
            flash._caption.offsetMax = new Vector2(flash._captionRight-14f*kinds.Length,flash._caption.offsetMax.y);
        while (flash._dots.Count < kinds.Length)
        {
            var dot = LinkageVisuals.Rect(root.transform,"LinkageDot");
            dot.sprite = Circle();
            RectTransform rect = dot.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f,.5f);
            rect.sizeDelta = new Vector2(11f,11f);
            rect.anchoredPosition = new Vector2(-11f-14f*flash._dots.Count,0f);
            flash._dots.Add(dot);
        }
        for (int index = 0; index < flash._dots.Count; index++)
            flash._dots[index].enabled = index < kinds.Length;
        Show(root,kinds[0],true,replay:replay);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!_side || _signal == LinkSignal.None || _hint.Length == 0 || _tip != null) return;
        var source = GetComponentInChildren<TextMeshProUGUI>(true);
        var canvas = GetComponentInParent<Canvas>()?.rootCanvas;
        if (source == null || canvas == null) return;
        var surface = LinkageVisuals.Rect(canvas.transform,"LinkageHint");
        _tip = surface.gameObject;
        surface.color = ModConfigLook.Surface(new Color(.085f,.13f,.19f,.99f));
        var label = new GameObject("Caption",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.rectTransform.SetParent(surface.transform,false);
        label.font = source.font;
        label.fontSharedMaterial = source.fontSharedMaterial;
        label.fontSize = 15f;
        label.raycastTarget = false;
        label.richText = false;
        label.color = ModConfigLook.Cream;
        label.text = _hint;
        var host = (RectTransform)canvas.transform;
        var box = surface.rectTransform;
        float width = Mathf.Min(host.rect.width*.45f,Mathf.Max(110f,label.preferredWidth+24f));
        float height = label.GetPreferredValues(_hint,width-20f,Mathf.Infinity).y+16f;
        box.anchorMin = box.anchorMax = host.pivot;
        box.sizeDelta = new Vector2(width,height);
        Vector3 point = host.InverseTransformPoint(_dots[0].transform.position);
        box.anchoredPosition = new Vector2(Mathf.Min(point.x+width*.5f+14f,host.rect.xMax-width*.5f),
            Mathf.Clamp(point.y,host.rect.yMin+height*.5f,host.rect.yMax-height*.5f));
        label.rectTransform.sizeDelta = new Vector2(width-20f,height-12f);
    }

    public void OnPointerExit(PointerEventData eventData) => RemoveHint();
    private void OnDisable() => RemoveHint();
    private void RemoveHint()
    {
        if (_tip != null) Destroy(_tip);
        _tip = null;
    }

    private static Sprite Circle()
    {
        if (_circle != null) return _circle;
        var texture = new Texture2D(24,24,TextureFormat.RGBA32,false);
        for (int y = 0; y < 24; y++)
            for (int x = 0; x < 24; x++)
                texture.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(2.8f-Mathf.Abs(9f-Vector2.Distance(new Vector2(x,y),new Vector2(11.5f,11.5f))))));
        texture.Apply(false,true);
        _circle = Sprite.Create(texture,new Rect(0,0,24,24),new Vector2(.5f,.5f));
        DontDestroyOnLoad(texture);
        DontDestroyOnLoad(_circle);
        return _circle;
    }

    internal static void Release()
    {
        if (_circle == null) return;
        Destroy(_circle.texture);
        Destroy(_circle);
        _circle = null;
    }

    internal static void Show(GameObject root, LinkSignal signal, bool side = false, float inset = 0f, bool replay = true)
    {
        var flash = root.GetComponent<LinkageFlash>();
        if (signal == LinkSignal.None)
        {
            if (flash != null) flash.Clear();
            return;
        }
        flash ??= root.AddComponent<LinkageFlash>();
        if (flash._fill == null)
        {
            var cell = root.GetComponent<SettingsUICell>();
            if (cell != null && cell.m_text != null && cell.m_text.transform.Find("LinkageGuide") is RectTransform guide)
                flash._guide = guide.GetComponent<Image>();
            flash._fill = LinkageVisuals.Rect(root.transform,"LinkageTint",inset);
            flash._fill.transform.SetAsFirstSibling();
            if (root.transform.childCount > 1 && root.transform.GetChild(1).GetComponent<Image>() != null)
                flash._fill.transform.SetSiblingIndex(1);
        }
        if (flash._signal != signal || replay) flash._start = Time.unscaledTime;
        flash._settled = false;
        flash._side = side;
        flash._signal = signal;
        flash.enabled = true;
        flash._fill.enabled = true;
        flash.Update();
    }

    private void Clear()
    {
        RemoveHint();
        _hint = "";
        _signal = LinkSignal.None;
        if (_fill != null) _fill.enabled = false;
        if (_guide != null) _guide.color = LinkageVisuals.GuideColor;
        foreach (var dot in _dots) dot.enabled = false;
        if (_caption != null) _caption.offsetMax = new Vector2(_captionRight,_caption.offsetMax.y);
        _kinds = Array.Empty<LinkSignal>();
        enabled = false;
    }

    private void Update()
    {
        if (_settled || _fill == null) return;
        _night = ModConfigLook.IsDark;
        float elapsed = Time.unscaledTime - _start;
        float strength = LinkageFeedback.Strength(elapsed);
        var color = LinkageVisuals.Tint(_signal);
        if (_guide != null) _guide.color = Color.Lerp(LinkageVisuals.GuideColor,color,.25f + strength*.75f);
        for (int index = 0; index < _kinds.Length; index++)
        {
            _dots[index].color = LinkageVisuals.Tint(_kinds[index]);
            _dots[index].transform.localScale = Vector3.one * (1f + .24f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / .46f)));
        }
        color.a = _side ? Mathf.Lerp(.085f,.33f,strength)
            : Mathf.Lerp(_night ? .10f : .092f,_night ? .43f : .46f,strength);
        _fill.color = color;
        _settled = elapsed >= 1.4f;
        if (_settled && !_side) enabled = false;
    }

    internal void Retint()
    {
        if (_signal == LinkSignal.None || _night == ModConfigLook.IsDark) return;
        _settled = false;
        Update();
    }
}

internal sealed class LinkageHeadingWidth : MonoBehaviour
{
    private RectTransform? _face;
    private float _measured;
    private string _caption = "";

    internal void Fit(RectTransform face, TMP_Text caption)
    {
        _face = face;
        _caption = caption.text;
        _measured = caption.GetPreferredValues(_caption, 32767f, 128f).x;
        OnRectTransformDimensionsChange();
    }

    private void OnRectTransformDimensionsChange()
    {
        if (_face == null) return;
        float available = ((RectTransform)transform).rect.width - _face.offsetMin.x;
        float width = ConfigLinkageLayout.Block.AdvancedWidth(_caption, _measured, available);
        if (!Mathf.Approximately(_face.rect.width, width))
            _face.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
    }
}

internal sealed class LinkageMotion : MonoBehaviour
{
    private RectTransform _rect = null!;
    private LayoutElement _layout = null!;
    private CanvasGroup _gate = null!;
    private float _height, _from, _to, _start, _delay, _fraction;
    private bool _canClick, _canRaycast;
    private float _alpha;
    private Vector3 _scale;

    // Row locks and transitions share the native CanvasGroup. Never sample the
    // temporary input block as the state to restore after a reversal.
    internal void RestoreGate()
    {
        _gate.interactable = _canClick;
        _gate.blocksRaycasts = _canRaycast;
        _gate.alpha = _alpha;
    }

    internal void CaptureGate()
    {
        _canClick = _gate.interactable;
        _canRaycast = _gate.blocksRaycasts;
        _alpha = _canClick ? 1f : .52f;
        _gate.interactable = false;
        _gate.blocksRaycasts = false;
    }

    internal static void Set(GameObject root, bool show, bool animate, float delay = 0f)
    {
        var motion = root.GetComponent<LinkageMotion>();
        if (!animate || root.transform.parent == null || !root.transform.parent.gameObject.activeInHierarchy)
        {
            if (motion != null && motion.enabled) motion.Finish();
            root.SetActive(show);
            return;
        }
        if (motion == null)
        {
            motion = root.AddComponent<LinkageMotion>();
            motion._rect = (RectTransform)root.transform;
            motion._layout = root.GetComponent<LayoutElement>() ?? root.AddComponent<LayoutElement>();
            motion._height = motion._layout.preferredHeight > 0 ? motion._layout.preferredHeight : motion._rect.rect.height;
            motion._gate = root.GetComponent<CanvasGroup>() ?? root.AddComponent<CanvasGroup>();
            motion._scale = root.transform.localScale;
            motion.enabled = false;
        }
        if (motion.enabled && (motion._to > 0f) == show) return;
        if (!motion.enabled)
        {
            motion.CaptureGate();
            motion._fraction = root.activeSelf ? 1f : 0f;
        }
        motion._from = motion._fraction;
        motion._to = show ? 1f : 0f;
        motion._start = Time.unscaledTime;
        motion._delay = delay;
        motion.enabled = true;
        root.SetActive(true);
        motion.LateUpdate();
    }

    private void Apply(float fraction)
    {
        _fraction = fraction;
        _layout.minHeight = _layout.preferredHeight = _height * fraction;
        _rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,_height * fraction);
        // Fixed-height children (text, dropdowns, reset buttons) must fit the
        // shrinking slot as well, otherwise they overlap the next header.
        _rect.localScale = new Vector3(_scale.x,_scale.y * fraction,_scale.z);
        _gate.alpha = fraction * _alpha;
    }

    private void Finish()
    {
        enabled = false;
        Apply(1f);
        RestoreGate();
    }

    // SettingsUICell.Update also writes CanvasGroup.alpha during native fade-in.
    // Apply the collapse after that write, without reparenting or reordering the row.
    private void LateUpdate()
    {
        float phase = Mathf.Clamp01((Time.unscaledTime-_start-_delay) / (_to > 0f ? .245f : .21f));
        if (phase >= 1f)
        {
            Finish();
            if (_to == 0f) gameObject.SetActive(false);
            return;
        }
        Apply(LinkageFeedback.Progress(_from,_to > 0f,phase));
    }
}
