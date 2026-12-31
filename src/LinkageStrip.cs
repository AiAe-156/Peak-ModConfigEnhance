#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using PEAKLib.ModConfig;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Zorro.Settings;
using Relation = ModConfigEnhance.ConfigLinkagePage.Relation;

namespace ModConfigEnhance;

// The strip is a sibling of the scrolling description. Its buttons never enter the settings list.
internal sealed class LinkageStrip : MonoBehaviour
{
    private ModConfigDescriptionPanel.Panel _panel = null!;
    private RectTransform _line = null!, _tray = null!, _tip = null!;
    private TextMeshProUGUI _hint = null!;
    private List<Relation> _items = new();
    private readonly List<Button> _buttons = new();
    private Button? _more;
    private int _overflow;
    private float _width;
    private readonly List<TextMeshProUGUI> _directions = new();
    private readonly List<Slot> _slots = new(), _traySlots = new();
    private readonly List<float> _prefixes = new(), _widths = new();
    private int _usedSlots, _usedTray, _usedDirections;
    private TextMeshProUGUI _measure = null!;
    private bool _retry;
    private int _attempts;
    private GameObject? _return;
    private Vector2 _base;
    private bool _showing;
    internal bool Expanded => _tray != null && _tray.gameObject.activeSelf;
    internal bool HasFocus => EventSystem.current != null && EventSystem.current.currentSelectedGameObject is { } go &&
        go != null && go.transform.IsChildOf(transform);
    internal bool HoldsPointer
    {
        get
        {
            if (Expanded || GamepadSupport.IsGamepad && HasFocus) return true;
            if (GamepadSupport.IsGamepad || !_showing) return false;
            var canvas = GetComponentInParent<Canvas>();
            return RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform.parent, Input.mousePosition,
                canvas!=null && canvas.renderMode!=RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null);
        }
    }

    internal static LinkageStrip Create(ModConfigDescriptionPanel.Panel panel)
    {
        var rect = Box(panel.transform,"LinkageStrip",0,0,0,32);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.right;
        rect.offsetMin = new Vector2(14,5);
        rect.offsetMax = new Vector2(-14,37);
        var strip = rect.gameObject.AddComponent<LinkageStrip>();
        strip._panel = panel;
        strip._base = panel.Viewport!.offsetMin;
        strip._measure = strip.Label(rect, "", 0, 0, 1, 1, 14);
        strip._measure.overflowMode = TextOverflowModes.Overflow;
        strip._line = Box(rect,"Tags",0,0,0,32);
        strip._tray = Box(rect,"More",0,-36,0,40);
        strip._tray.gameObject.AddComponent<Image>().color = ModConfigLook.Box;
        strip._tray.gameObject.SetActive(false);
        strip._tip = Box(rect,"Condition",0,84,0,78);
        var bg = strip._tip.gameObject.AddComponent<Image>();
        bg.raycastTarget = false;
        ModConfigSidebarWidgets.ApplyRounded(bg,6f);
        strip._hint = strip.Label(strip._tip,"",8,4,0,70,14);
        strip._hint.textWrappingMode = TextWrappingModes.Normal;
        strip._hint.enableAutoSizing = true;
        strip._hint.fontSizeMin = 11;
        strip._hint.fontSizeMax = 14;
        strip._tip.gameObject.SetActive(false);
        return strip;
    }

    private static RectTransform Box(Transform parent,string name,float x,float y,float width,float height)
    {
        var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent,false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x,y);
        rect.sizeDelta = new Vector2(width,height);
        return rect;
    }

    private TextMeshProUGUI Label(Transform parent,string text,float x,float y,float width,float height,float size)
    {
        var rect = Box(parent,"Label",x,-y,width,height);
        var tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
        var template = _panel.Description!;
        tmp.font = template.font;
        tmp.fontSharedMaterial = template.fontSharedMaterial;
        tmp.raycastTarget = false;
        tmp.richText = false;
        tmp.parseCtrlCharacters = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.enableAutoSizing = false;
        tmp.fontSize = size;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.color = ModConfigLook.Cream;
        tmp.text = text;
        return tmp;
    }

    internal void Bind(IBepInExProperty? source)
    {
        if (source == null && _items.Count == 0) return;
        if (source == null) _items.Clear();
        else _items = ConfigLinkagePage.Related(source);
        _attempts = 2;
        _panel.Viewport!.offsetMin = _base + Vector2.up * (_items.Count > 0 ? 33f : 0);
        Rebuild();
    }

    private void Rebuild()
    {
        _showing = false;
        _retry = false;
        _buttons.Clear();
        CloseTray();
        while (_usedSlots > 0) _slots[--_usedSlots].Release();
        while (_usedDirections > 0) _directions[--_usedDirections].gameObject.SetActive(false);
        _more = null;
        _width = ((RectTransform)transform).rect.width;
        if (_width < 40 || _items.Count == 0) return;
        Style(_measure, "");
        Style(_hint, "");
        _showing = true;
        _line.sizeDelta = new Vector2(_width,32);
        _tip.sizeDelta = new Vector2(_width,78);
        _hint.rectTransform.sizeDelta = new Vector2(_width-16,70);
        _tip.GetComponent<Image>().color = ModConfigLook.IsDark ? new Color32(38,24,55,255) : new Color32(23,39,55,255);
        _hint.color = ModConfigLook.Cream;
        RenderLine();
    }

    private void RenderLine()
    {
        _prefixes.Clear();
        _widths.Clear();
        string previous = "";
        foreach (var link in _items)
        {
            _prefixes.Add(link.Direction == previous ? 0 : Measure(link.Direction, 13) + 10);
            _widths.Add(Width(link.Name));
            previous = link.Direction;
        }
        float moreWidth = Mathf.Min(_width, Mathf.Max(46f, Width("+" + _items.Count)));
        var fit = LinkageStripLayout.Fit(_width, _prefixes, _widths, moreWidth);
        float left = 0;
        for (int index = 0; index < fit.Count; index++)
        {
            var item = _items[index];
            float prefix = _prefixes[index];
            if (prefix > 0)
            {
                if (_directions.Count == _usedDirections)
                    _directions.Add(Label(_line, "", 0, 2, 0, 28, 13));
                var label = _directions[_usedDirections++];
                label.rectTransform.anchoredPosition = new Vector2(left, -2);
                label.rectTransform.sizeDelta = new Vector2(prefix, 28);
                Style(label, item.Direction);
                label.gameObject.SetActive(true);
                left += prefix;
            }
            Make(_line, item.Name, item, left, 3, _widths[index]);
            left += _widths[index] + 7;
        }
        if (fit.Count < _items.Count)
        {
            _overflow = fit.Count;
            _more = Make(_line, "+" + (_items.Count - fit.Count), null, fit.MoreLeft, 3, moreWidth);
            _more.onClick.AddListener(() => { if (Expanded) CloseTray(); else OpenTray(_overflow); });
        }
        Wire();
    }

    private void Style(TextMeshProUGUI label, string text)
    {
        var template = _panel.Description!;
        if (label.font != template.font) label.font = template.font;
        if (label.fontSharedMaterial != template.fontSharedMaterial)
            label.fontSharedMaterial = template.fontSharedMaterial;
        label.color = ModConfigLook.Cream;
        label.text = text;
    }

    private float Measure(string text, int size)
    {
        _measure.fontSize = size;
        float measured = _measure.GetPreferredValues(text, 32767f, 128f).x;
        float fallback = 0;
        foreach (char ch in text) fallback += ch >= 0x2e80 ? size : size * .58f;
        if (float.IsNaN(measured) || float.IsInfinity(measured) || measured < fallback * .5f)
        {
            if (_attempts > 0) _retry = true;
            measured = fallback;
        }
        return Mathf.Ceil(measured) + 2f;
    }

    private float Width(string text) => Mathf.Max(40f, Measure(text, 14) + 10f);

    private sealed class Slot
    {
        internal readonly RectTransform Rect;
        internal readonly Image Rim, Fill;
        internal readonly TextMeshProUGUI Text;
        internal readonly Button Button;
        internal readonly LinkageChip Hover;

        internal Slot(LinkageStrip strip, RectTransform host)
        {
            Rect = Box(host, "Relation", 0, 0, 0, 26);
            // Keep the 26-unit pointer target. Only the visible chip is 20 units high.
            var hit = Rect.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            hit.raycastTarget = true;
            Rim = LinkageVisuals.Rect(Rect, "Rim");
            Rim.rectTransform.offsetMin = new Vector2(0, 3);
            Rim.rectTransform.offsetMax = new Vector2(0, -3);
            ModConfigSidebarWidgets.ApplyRounded(Rim, 5f);
            Fill = LinkageVisuals.Rect(Rim.rectTransform, "Fill");
            Fill.rectTransform.offsetMin = Vector2.one;
            Fill.rectTransform.offsetMax = -Vector2.one;
            ModConfigSidebarWidgets.ApplyRounded(Fill, 4f);
            Text = strip.Label(Rect, "", 0, 0, 0, 26, 14);
            Text.alignment = TextAlignmentOptions.Midline;
            Text.horizontalAlignment = HorizontalAlignmentOptions.Geometry;
            Text.rectTransform.anchorMin = Vector2.zero;
            Text.rectTransform.anchorMax = Vector2.one;
            Text.rectTransform.offsetMin = new Vector2(3, 0);
            Text.rectTransform.offsetMax = new Vector2(-3, 0);
            Button = Rect.gameObject.AddComponent<Button>();
            Button.targetGraphic = Fill;
            Hover = Rect.gameObject.AddComponent<LinkageChip>();
            GamepadSupport.MarkSelectable(Button.gameObject, null, null);
        }

        internal void Release()
        {
            Hover.Hint = null;
            Button.onClick.RemoveAllListeners();
            Rect.gameObject.SetActive(false);
        }
    }

    private Button Make(RectTransform host,string name,Relation? item,float x,float y,float width)
    {
        bool main = host == _line;
        var pool = main ? _slots : _traySlots;
        int index = main ? _usedSlots++ : _usedTray++;
        if (pool.Count == index) pool.Add(new Slot(this, host));
        var slot = pool[index];
        slot.Rect.anchoredPosition = new Vector2(x, -y);
        slot.Rect.sizeDelta = new Vector2(width, 26);
        Style(slot.Text, name);
        Color ink = item == null || item.Tone == LinkSignal.None ? new Color32(156,175,194,255) : LinkageVisuals.Tint(item.Tone);
        if (item?.Editable==true) ink=new Color32(206,174,252,255);
        slot.Rim.color = ink;
        var background = ModConfigLook.IsDark ? new Color32(43,30,62,255) : new Color32(30,48,65,255);
        slot.Fill.color = Color.Lerp(background, ink, .11f);
        var button = slot.Button;
        slot.Hover.Hint = show =>
        {
            if (item == null) return;
            if (show) _hint.text = item.Detail;
            _tip.gameObject.SetActive(show);
        };
        if (item != null) button.onClick.AddListener(() =>
        {
            CloseTray();
            _tip.gameObject.SetActive(false);
            if (GamepadSupport.IsGamepad && _return!=null && EventSystem.current!=null) EventSystem.current.SetSelectedGameObject(_return);
            ConfigLinkagePage.Jump(item.Target);
        });
        slot.Rect.gameObject.SetActive(true);
        _buttons.Add(button);
        return button;
    }

    private void OpenTray(int start)
    {
        CloseTray();
        _tray.gameObject.SetActive(true);
        _tray.GetComponent<Image>().color = ModConfigLook.IsDark ? new Color32(37,23,54,255) : new Color32(22,39,54,255);
        float x=8, y=8;
        int first=_buttons.Count;
        if (start>_overflow)
        {
            Make(_tray,"‹",null,x,y,40).onClick.AddListener(()=>OpenTray(_overflow));
            x+=47;
        }
        for (int i=start; i<_items.Count; i++)
        {
            var item=_items[i];
            string label=item.Direction+" · "+item.Name;
            float width=Mathf.Min(Width(label),_width-16);
            if (x+width>_width-8) { x=8; y+=32; }
            if (y>104)
            {
                int next=i;
                Make(_tray,"+"+(_items.Count-i),null,8,y,52).onClick.AddListener(()=>OpenTray(next));
                break;
            }
            Make(_tray,label,item,x,y,width);
            x+=width+7;
        }
        _tray.sizeDelta=new Vector2(_width,y+34);
        transform.parent.SetAsLastSibling();
        Wire();
        if (GamepadSupport.IsGamepad && EventSystem.current != null && _buttons.Count>first)
            EventSystem.current.SetSelectedGameObject(_buttons[first].gameObject);
    }

    private void Wire()
    {
        for (int i=0; i<_buttons.Count; i++)
        {
            var nav = new Navigation { mode=Navigation.Mode.Explicit,
                selectOnLeft=_buttons[(i+_buttons.Count-1)%_buttons.Count],
                selectOnRight=_buttons[(i+1)%_buttons.Count],
                selectOnDown=_return!=null ? _return.GetComponent<Selectable>() : null };
            _buttons[i].navigation = nav;
        }
    }

    private void CloseTray()
    {
        _tip.gameObject.SetActive(false);
        _buttons.RemoveAll(button=>button==null || button.transform.IsChildOf(_tray));
        while (_usedTray > 0) _traySlots[--_usedTray].Release();
        _tray.gameObject.SetActive(false);
        Wire();
    }

    internal bool Enter(GameObject? from)
    {
        if (!_showing || _buttons.Count==0 || from==null || EventSystem.current==null) return false;
        _return=from;
        Wire();
        EventSystem.current.SetSelectedGameObject(_buttons[0].gameObject);
        return true;
    }

    internal bool Back()
    {
        if (!HasFocus && !Expanded) return false;
        var focus=Expanded ? _more?.gameObject : _return;
        CloseTray();
        if (focus!=null && focus.activeInHierarchy && EventSystem.current!=null)
            EventSystem.current.SetSelectedGameObject(focus);
        return true;
    }

    private void LateUpdate()
    {
        if (Mathf.Abs(_width - ((RectTransform)transform).rect.width) > .5f ||
            _showing && _panel.Description != null && _measure.font != _panel.Description.font)
        {
            _attempts = 2;
            Rebuild();
        }
        else if (_retry && !Expanded && !HasFocus)
        {
            _attempts--;
            Rebuild();
        }
        if (!Expanded) return;
        var canvas=GetComponentInParent<Canvas>();
        Camera? camera=canvas!=null && canvas.renderMode!=RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        if (Input.GetKeyDown(KeyCode.Escape) || (Input.GetMouseButtonDown(0) &&
            !RectTransformUtility.RectangleContainsScreenPoint(_tray,Input.mousePosition,camera) &&
            !RectTransformUtility.RectangleContainsScreenPoint(_line,Input.mousePosition,camera))) CloseTray();
    }

    private void OnDisable()
    {
        if (_tray!=null) CloseTray();
    }
}

internal sealed class LinkageChip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    internal Action<bool>? Hint;
    public void OnPointerEnter(PointerEventData data) => Hint?.Invoke(true);
    public void OnPointerExit(PointerEventData data) => Hint?.Invoke(false);
    public void OnSelect(BaseEventData data) { if (GamepadSupport.IsGamepad) Hint?.Invoke(true); }
    public void OnDeselect(BaseEventData data) => Hint?.Invoke(false);
}
