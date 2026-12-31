#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using ModConfigEnhance.Overview;
using Newtonsoft.Json;
using PEAKLib.ModConfig;
using PEAKLib.ModConfig.Components;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ModConfigEnhance;

/// <summary>Adapter between the live ConfigEntry index and the existing ModConfig cells.</summary>
internal static partial class ConfigLinkagePage
{
    private static readonly Dictionary<PluginInfo, Scope> Scopes = new();
    private static readonly Dictionary<ConfigEntryBase, List<(Scope Scope, LinkageEntry Entry)>> Sources = new();
    private static readonly HashSet<(string Guid, string Detail)> Warnings = new();
    private static readonly Dictionary<LinkageEntry, List<Row>> Rows = new();
    private static readonly List<Group> Groups = new();
    private static ModSettingsMenu? _menu;
    private static SettingsUICell? _firstBoundCell;
    private static int _boundCount;
    private static bool _search;
    private static readonly Dictionary<LinkageEntry, Scope> Owners = new();
    private static readonly Dictionary<string, string> Categories = new();
    private static bool _visible;
    private static bool _pendingBind;
    private static bool _night;
    private static bool _sectionsShown;
    private static (Loc.UiLang, bool) _language;
    private static readonly Dictionary<string, bool> ExpandedState = LoadExpandedState();

    private static string ExpandedStatePath => Path.Combine(Loc.RuntimeDirectory, "config-linkage-ui.json");

    private static Dictionary<string, bool> LoadExpandedState()
    {
        try
        {
            if (!File.Exists(ExpandedStatePath)) return new Dictionary<string, bool>(StringComparer.Ordinal);
            return JsonConvert.DeserializeObject<Dictionary<string, bool>>(File.ReadAllText(ExpandedStatePath))
                ?? new Dictionary<string, bool>(StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning("[Config linkage] 无法读取界面状态，使用默认折叠状态：" + ex.Message);
            return new Dictionary<string, bool>(StringComparer.Ordinal);
        }
    }

    private static void SaveExpandedState()
    {
        try
        {
            Directory.CreateDirectory(Loc.RuntimeDirectory);
            OverviewRepository.AtomicWrite(ExpandedStatePath, JsonConvert.SerializeObject(ExpandedState, Formatting.Indented));
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning("[Config linkage] 无法保存界面状态：" + ex.Message);
        }
    }

    internal static IEnumerable<ConfigFile> RefreshSources(IEnumerable<IBepInExProperty> properties)
    {
        Sources.Clear();
        Owners.Clear();
        Categories.Clear();
        var active = new HashSet<PluginInfo>();
        var files = new HashSet<ConfigFile>();
        foreach (var byPlugin in properties.Where(p => p.Pluginfo?.Instance != null).GroupBy(p => p.Pluginfo))
        {
            PluginInfo owner = byPlugin.Key;
            var entries = byPlugin.Select(p => p.ConfigBase).Where(e => e != null).ToHashSet();
            var ownedFiles = entries.Select(e => e.ConfigFile).ToHashSet();
            ownedFiles.Add(owner.Instance.Config);
            foreach (ConfigFile file in ownedFiles)
                entries.UnionWith(((IDictionary<ConfigDefinition, ConfigEntryBase>)file).Values);
            if (!Scopes.TryGetValue(owner, out Scope? scope) || !scope.Configs.SetEquals(entries))
            {
                scope = new Scope(owner.Metadata.GUID, entries);
                Scopes[owner] = scope;
            }

            active.Add(owner);
            if (scope.Engine == null) continue;
            Categories[owner.Metadata.GUID] = byPlugin.First().GetCategory();
            files.UnionWith(ownedFiles);
            foreach (var (entry, linked) in scope.Entries)
            {
                Owners[linked] = scope;
                if (!LinkageFeedback.Participates(linked,scope.Engine.Metadata(linked)) && scope.Engine.Dependents(linked).Count == 0) continue;
                if (!Sources.TryGetValue(entry, out var readers)) Sources.Add(entry, readers = new());
                readers.Add((scope, linked));
            }
        }

        foreach (PluginInfo stale in Scopes.Keys.Where(owner => !active.Contains(owner)).ToArray())
            Scopes.Remove(stale);
        return files;
    }

    internal static void Warn(string guid, string detail)
    {
        if (Warnings.Add((guid, detail)))
            Plugin.Log.LogWarning($"[Config linkage v{LinkageEngine.ProtocolVersion}] {guid} {detail}");
    }

    private sealed class Scope
    {
        internal readonly HashSet<ConfigEntryBase> Configs;
        internal readonly Dictionary<ConfigEntryBase, LinkageEntry> Entries = new();
        internal readonly Dictionary<LinkageEntry, ConfigEntryBase> Originals = new();
        internal readonly LinkageEngine? Engine;
        internal readonly string Guid;
        internal readonly LinkageChanges? Changes;
        internal readonly List<(LinkageEntry Source,LinkageEntry Target,string Rule,string Condition)> Relations = new();

        internal Scope(string guid, HashSet<ConfigEntryBase> configs)
        {
            Configs = configs;
            Guid = guid;
            if (!configs.Any(entry => entry.Description.Tags.Any(tag =>
                tag is string name && name.StartsWith("MCE.", StringComparison.Ordinal)))) return;
            foreach (ConfigEntryBase entry in configs)
            {
                ConfigDefinition definition = entry.Definition;
                object[] tags = entry.Description.Tags;
                Entries.Add(entry, new LinkageEntry(definition.Section, definition.Key, tags,
                    () => entry.BoxedValue, tags.Contains("Hidden"), entry.SettingType) { DisplaySection = ManagerSettings.Page(entry) });
            }

            Engine = new LinkageEngine(Entries.Values, detail => Warn(guid, detail));
            foreach (var pair in Entries) Originals.Add(pair.Value,pair.Key);
            Relations.AddRange(Engine.Relations());
            Changes = new LinkageChanges(Engine, Entries.Values);
        }
    }

    internal static void Bind(ModSettingsMenu menu)
    {
        // Native filtering can select another section and call ShowSettings recursively.
        // Its outer postfix sees the same newly built cells and must not wrap them again.
        int count = menu.m_spawnedCells.Count;
        SettingsUICell? first = count == 0 ? null : menu.m_spawnedCells[0];
        if (ReferenceEquals(_menu, menu) && ReferenceEquals(_firstBoundCell, first) && _boundCount == count) return;
        ResetPage();
        _firstBoundCell = first;
        _boundCount = count;
        foreach (Group group in Groups)
        {
            if (group.Header == null) continue;
            group.Header.SetActive(false);
            Object.Destroy(group.Header);
        }

        Rows.Clear();
        Groups.Clear();
        _menu = menu;
        _pendingBind = true;
        _search = !string.IsNullOrWhiteSpace(menu.search);
        if (menu.Content == null) return;

        var displayed = new List<(SettingsUICell Cell, Row? Row, LinkageMetadata Metadata)>();
        foreach (SettingsUICell cell in menu.m_spawnedCells)
        {
            if (cell == null) continue;
            IBepInExProperty? property = SettingCellExtras.Property(cell);
            ConfigEntryBase? entry = property?.ConfigBase;
            if (entry == null || property?.Pluginfo == null || !Scopes.TryGetValue(property.Pluginfo, out Scope? scope)
                || scope.Engine == null || !scope.Entries.TryGetValue(entry, out LinkageEntry? linked))
            {
                displayed.Add((cell, null, default));
                continue;
            }

            var metadata = scope.Engine.Metadata(linked);
            if (!LinkageFeedback.Participates(linked,metadata) && !linked.PermanentHidden)
            {
                displayed.Add((cell, null, metadata));
                continue;
            }
            var row = new Row(cell, property, scope.Engine, linked, property.Pluginfo.Metadata.GUID);
            if (!Rows.TryGetValue(linked, out List<Row>? views)) Rows.Add(linked, views = new());
            views.Add(row);
            displayed.Add((cell, row, metadata));
        }

        if (Rows.Count == 0) return;
        var items = displayed.Select((item, index) => new ConfigLinkageLayout.Item(index, item.Row?.Guid ?? "",
            item.Row?.Entry, item.Row?.Parent, item.Metadata,
            flatRootGroup: item.Row != null && ManagerSettings.Owns(item.Row.Property.ConfigBase))).ToArray();
        var headers = new Dictionary<ConfigLinkageLayout.Block, Group>();
        ConfigLinkageLayout.Arrange(items, block =>
        {
            var group = new Group(menu.Content, block, displayed[block.First.Index].Cell.m_text,
                block.Outer == null ? null : headers[block.Outer]);
            Groups.Add(group);
            headers.Add(block, group);
        }, (item, block, depth) =>
        {
            var (cell, row, _) = displayed[item.Index];
            cell.transform.SetAsLastSibling();
            if (row == null) return;
            row.Group = block == null ? null : headers[block];
            row.Indent(depth);
            for (var group = row.Group; group != null; group = group.Outer) group.Rows.Add(row);
            row.Refresh(_search);
        });
        foreach (var scope in Groups.Where(group => group.Advanced).GroupBy(group => group.Block.AdvancedScope))
        {
            if (scope.Skip(1).Any())
                foreach (var group in scope) group.ShowOwner = true;
        }
        foreach (var group in Groups) group.Refresh(_search);
        if (!_search) PreparePlayback();
        foreach (var row in Rows.Values.SelectMany(rows => rows)) row.UpdateArrow(false);
    }

    internal static void Refresh(IEnumerable<ConfigEntryBase> changed)
    {
        var dirty = new HashSet<LinkageEntry>();
        foreach (ConfigEntryBase entry in changed)
        {
            if (!Sources.TryGetValue(entry, out var readers)) continue;
            foreach (var (scope, linked) in readers)
            {
                dirty.Add(linked);
                dirty.UnionWith(scope.Engine!.Dependents(linked));
            }
        }

        var groups = new HashSet<Group>();
        bool notify = IsOpen && !_search;
        var updates = new Dictionary<LinkageEntry, LinkSignal>();
        foreach (var entry in dirty)
        {
            if (!Owners.TryGetValue(entry, out var owner)) continue;
            updates[entry] = owner.Changes!.Track(entry, Rows.ContainsKey(entry), notify);
        }
        bool changedHere = updates.Any(pair => pair.Value != LinkSignal.None && Rows.ContainsKey(pair.Key));
        if (updates.Values.Any(signal => signal != LinkSignal.None)) InvalidatePanel();
        if (_playback != null && changedHere) CancelPlayback(true);
        if (notify && changedHere)
        {
            foreach (var current in Rows.Values.SelectMany(rows => rows))
                if (current.Cell != null) LinkageFlash.Show(current.Cell.gameObject, LinkSignal.None);
            foreach (var group in Groups)
                if (group.Header != null) LinkageFlash.Show(group.Face, LinkSignal.None);
        }
        int rank = 0;
        foreach (LinkageEntry entry in dirty)
        {
            if (!Rows.TryGetValue(entry, out List<Row>? rows)) continue;
            foreach (Row row in rows)
            {
                if (row.Cell == null) continue;
                if (_playback != null && _playback.Any(item=>item.Row==row)) continue;
                var signal = updates.TryGetValue(entry, out var value) ? value : LinkSignal.None;
                row.Refresh(_search, notify, signal == LinkSignal.Added ? .024f * Math.Min(3, rank++) : 0f);
                if (notify && signal != LinkSignal.None) row.Highlight(signal);
                for (var group = row.Group; group != null; group = group.Outer) groups.Add(group);
            }
        }
        foreach (Group group in groups) group.Refresh(_search,notify);
        if (notify)
        {
            foreach (var row in Rows.Values.SelectMany(rows => rows)) row.UpdateArrow(true);
            RefreshDots();
        }
    }

    private static bool IsOpen => _menu != null && _menu.Content != null && _menu.Content.gameObject.activeInHierarchy;

    internal static void Tick()
    {
        bool open = IsOpen;
        if (!open)
        {
            if (_visible)
            {
                CancelPlayback(true);
                _destination = null;
                foreach (var scope in Scopes.Values) scope.Changes?.Clear();
                if (_menu != null)
                    foreach (var flash in _menu.GetComponentsInChildren<LinkageFlash>(true))
                        LinkageFlash.Show(flash.gameObject,LinkSignal.None);
                _pendingBind = true;
            }
            _visible = false;
            return;
        }
        bool themeChanged = _night != ModConfigLook.IsDark;
        _night = ModConfigLook.IsDark;
        var language = (Loc.UiLanguage,Loc.ShowingOriginal);
        bool languageChanged = _language != language || _lastLanguageRevision != LinkageLanguage.Revision;
        _lastLanguageRevision = LinkageLanguage.Revision;
        _language = language;
        bool sections = _menu!.SectionTabController != null && _menu.SectionTabController.gameObject.activeInHierarchy;
        if (_pendingBind || !_visible)
        {
            _pendingBind = false;
            if (!_search) PreparePlayback();
            RefreshDots();
        }
        else if (_sectionsShown != sections || themeChanged || languageChanged) RefreshDots();
        if (!_search) AdvancePlayback();
        _sectionsShown = sections;
        _visible = true;
        if (languageChanged)
        {
            InvalidatePanel();
            MceConfigLabels.Refresh(_menu);
            foreach (var cell in _menu.m_spawnedCells)
                if (cell != null && cell.GetComponent<SettingCellExtras.CellExtras>() != null)
                    SettingCellExtras.Apply(cell);
        }
        if (themeChanged || languageChanged)
        {
            InvalidatePanel();
            foreach (var flash in _menu.GetComponentsInChildren<LinkageFlash>(true)) flash.Retint();
            foreach (var current in Rows.Values.SelectMany(list => list))
                if (current.Cell != null) LinkageVisuals.Retint(current.Cell);
            foreach (Group group in Groups) group.Refresh(_search);
        }
    }

    private static void ScrollToChange(ModSettingsMenu menu,Row row)
    {
        if (!row.Cell.gameObject.activeInHierarchy) return;
        var scroll = menu.Content.GetComponentInParent<ScrollRect>();
        if (scroll == null || scroll.content == null || !scroll.vertical) return;
        // Resolve the newly opened groups before SettingsCellReveal picks its first visible row.
        LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
        var viewport = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport,row.Cell.transform);
        float travel = scroll.content.rect.height-viewport.rect.height;
        if (travel <= 0f || bounds.max.y <= viewport.rect.yMax && bounds.min.y >= viewport.rect.yMin) return;
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = LinkageFeedback.Scroll(scroll.verticalNormalizedPosition,
            bounds.center.y-viewport.rect.center.y,travel);
    }

    private static void RefreshDots()
    {
        if (_menu == null || _menu.ModTabController == null || _menu.SectionTabController == null) return;
        var pending = new Dictionary<(string Mod, string Section), List<(LinkSignal Signal,string Label)>>();
        void Record(string mod,string section,LinkSignal signal,string label)
        {
            if (!pending.TryGetValue((mod,section),out var values))
                pending.Add((mod,section),values = new());
            values.Add((signal,label));
        }
        foreach (Scope scope in Scopes.Values)
        {
            if (scope.Changes == null || !Categories.TryGetValue(scope.Guid, out string? mod)) continue;
            foreach (var entry in scope.Changes.Pending)
            {
                LinkSignal signal = scope.Changes.Peek(entry);
                string label = LinkageLanguage.Name(Original(entry));
                Record(mod,entry.DisplaySection,signal,label);
                Record(mod,"",signal,label);
            }
        }
        string selected = _menu.ModTabs?.selectedButton?.category ?? "";
        bool expanded = _menu.SectionTabController.gameObject.activeInHierarchy;
        foreach (var root in _menu.ModTabController.Tabs)
        {
            if (root == null || root.GetComponent<ModdedTABSButton>() is not { } button) continue;
            pending.TryGetValue((button.category,""),out var signal);
            if (!LinkageFeedback.ShowSummary(expanded,selected,button.category)) signal = null;
            LinkageFlash.Sidebar(root,signal);
        }
        foreach (var root in _menu.SectionTabController.Tabs)
        {
            if (root == null || root.GetComponent<ModdedTABSButton>() is not { } button) continue;
            pending.TryGetValue((selected,button.category),out var signal);
            LinkageFlash.Sidebar(root,signal);
        }
    }

    internal static void Release()
    {
        ResetPage();
        LinkageLanguage.Release();
        LinkageVisuals.Release();
        LinkageFlash.Release();
        Rows.Clear();
        Groups.Clear();
        Categories.Clear();
        Owners.Clear();
        Scopes.Clear();
        Sources.Clear();
        _menu = null;
        _firstBoundCell = null;
    }

    // The right column remains enterable when every advanced row is collapsed.
    internal static GameObject? FirstGroupButton(ModSettingsMenu menu)
        => _menu == menu && !_search
            ? Groups.FirstOrDefault(group => group.Button != null && group.Button.isActiveAndEnabled && group.Button.IsInteractable())?.Button?.gameObject
            : null;

    private sealed class Row
    {
        internal readonly SettingsUICell Cell;
        internal readonly LinkageEntry Entry;
        internal readonly string Guid;
        private readonly LinkageEngine _engine;
        private CanvasGroup? _gate;
        private bool _defaultInteractable;
        private bool _defaultRaycasts;
        private float _defaultAlpha;
        private TextMeshProUGUI? _reason;
        private Vector4 _titleMargin;
        private bool _locked;
        private bool _shown;
        private bool _preview;
        private bool _hiddenDuringBind;
        private readonly IBepInExProperty _property;
        internal Group? Group;
        internal LinkageState State { get; private set; }

        internal Row(SettingsUICell cell, IBepInExProperty property, LinkageEngine engine, LinkageEntry entry, string guid)
        {
            Cell = cell;
            _property = property;
            _engine = engine;
            Entry = entry;
            Guid = guid;
            _shown = cell.gameObject.activeSelf;
        }

        internal IBepInExProperty Property => _property;
        internal LinkageEntry? Parent => _engine.ParentOf(Entry);

        private RectTransform? _arrow;
        private Button? _foldButton;
        private string? _foldKey;
        private bool _folded;
        private Row? _parentRow;
        internal bool ParentFolded => _parentRow?._folded == true || _parentRow?.ParentFolded == true;

        internal void Reveal()
        {
            Group?.Reveal();
            for (var row = _parentRow; row != null; row = row._parentRow)
            {
                row._folded = false;
                row.UpdateArrow(false);
            }
        }

        private void ToggleChildren()
        {
            if (_search || _foldKey == null) return;
            CancelPlayback(true);
            _folded = !_folded;
            ExpandedState[_foldKey] = !_folded;
            SaveExpandedState();
            foreach (var row in Rows.Values.SelectMany(items => items))
                for (var ancestor = row._parentRow; ancestor != null; ancestor = ancestor._parentRow)
                    if (ancestor == this)
                    {
                        row.Apply(false, true);
                        break;
                    }
            foreach (var group in Groups) group.Refresh(false, true);
            UpdateArrow(true);
        }
        private int _depth;
        internal void Indent(int depth)
        {
            _depth = depth;
            if (Parent != null && Parent.DisplaySection == Entry.DisplaySection && Rows.TryGetValue(Parent, out var parents))
                _parentRow = parents.FirstOrDefault();
            bool parent = _engine.Dependents(Entry).Any(IsLocalChild);
            LinkageVisuals.Fit(Cell,depth,parent);
            if (parent && Cell.m_text != null)
            {
                _arrow = LinkageVisuals.Chevron(Cell.m_text.transform,Cell.m_text.margin.x-11f);
                var meta = _engine.Metadata(Entry);
                if (ManagerSettings.Owns(_property.ConfigBase) || meta.Collapsible && meta.Group == null)
                {
                    _foldKey = $"{Guid}.branch/{meta.Id}";
                    if (!ExpandedState.TryGetValue(_foldKey, out bool expanded))
                    {
                        var old = $"{Plugin.PluginGuid}.group/{Uri.EscapeDataString(Guid)}/{Uri.EscapeDataString(Entry.DisplaySection)}/{Uri.EscapeDataString(Entry.Key)}/children/{Uri.EscapeDataString(meta.Id ?? Entry.Key)}";
                        expanded = !ExpandedState.TryGetValue(old, out bool previous) || previous;
                    }
                    _folded = !expanded;
                    var hit = LinkageVisuals.Rect(Cell.m_text.transform, "MCE_Branch");
                    hit.color = Color.clear;
                    hit.raycastTarget = true;
                    var rect = hit.rectTransform;
                    rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
                    rect.sizeDelta = new Vector2(24, 30);
                    rect.anchoredPosition = _arrow.anchoredPosition;
                    _foldButton = hit.gameObject.AddComponent<Button>();
                    _foldButton.transition = Selectable.Transition.None;
                    _foldButton.onClick.AddListener(ToggleChildren);
                    GamepadSupport.MarkSelectable(hit.gameObject, Cell.GetComponentInParent<ScrollRect>(), (RectTransform)Cell.transform);
                }
            }
        }

        private bool IsLocalChild(LinkageEntry item) => _engine.ParentOf(item) == Entry &&
            item.DisplaySection == Entry.DisplaySection && !item.PermanentHidden && Rows.ContainsKey(item);

        internal void UpdateArrow(bool animate)
        {
            if (_arrow == null) return;
            bool expanded = _engine.Dependents(Entry).Any(item => IsLocalChild(item) &&
                _engine.Evaluate(item).Visible);
            if (_foldButton != null) _foldButton.interactable = !_search && expanded;
            LinkageVisuals.Point(_arrow, expanded && (_search || !_folded), animate);
        }

        internal void Highlight(LinkSignal signal)
        {
            if (_shown || signal == LinkSignal.Removed && Cell.gameObject.activeInHierarchy)
                LinkageFlash.Show(Cell.gameObject,signal,inset:_depth*24f);
            else if (Group != null && Group.Header != null && Group.Header.activeSelf)
                LinkageFlash.Show(Group.Face,signal);
            else if (Parent != null && Rows.TryGetValue(Parent,out var parents))
            {
                foreach (var parent in parents)
                    if (parent._arrow != null) parent.UpdateArrow(true);
            }
        }

        internal void Preview(LinkSignal signal)
        {
            _preview = true;
            State = new LinkageState(signal == LinkSignal.Removed,false);
            Apply(false);
            if (_shown && _gate != null && _menu != null && _menu.m_fadeInCoroutine != null)
                _gate.alpha = 0f;
        }

        internal void Refresh(bool search, bool animate = false, float delay = 0f)
        {
            _preview = false;
            State = _engine.Evaluate(Entry);
            Apply(search,animate,delay);
        }

        internal void Apply(bool search, bool animate = false, float delay = 0f)
        {
            if (Cell == null) return;
            var (shown, editable) = State.Present(!Entry.PermanentHidden, search, ParentFolded || Group?.Collapsed(search) == true);
            bool locked = !editable;
            if (shown && locked != _locked)
            {
                var motion = Cell.GetComponent<LinkageMotion>();
                bool moving = motion != null && motion.enabled;
                if (moving) motion!.RestoreGate();
                SetLocked(locked);
                if (moving) motion!.CaptureGate();
            }
            if (shown && locked && !_preview)
                ShowReason();
            else if (_reason != null && !locked)
                _reason.gameObject.SetActive(false);

            if (shown == _shown) return;
            _shown = shown;
            if (animate || Cell.GetComponent<LinkageMotion>() != null)
                LinkageMotion.Set(Cell.gameObject,shown,animate,delay);
            else Cell.gameObject.SetActive(shown);
            if (shown) MceConfigLabels.RefreshTitle(Cell, _property);
            if (shown && !animate && _hiddenDuringBind && Cell.GetComponent<CanvasGroup>() is CanvasGroup fade)
            {
                _defaultAlpha = 1f;
                fade.alpha = locked ? .52f : 1f;
            }
            if (!shown)
            {
                _hiddenDuringBind = true;
                CancelInput();
            }
        }

        private void CancelInput()
        {
            foreach (TMP_Dropdown dropdown in Cell.GetComponentsInChildren<TMP_Dropdown>(true))
                if (dropdown.IsExpanded) dropdown.Hide();
            if (ModConfigPlugin.instance != null)
            {
                var capture = ModConfigPlugin.instance.InputBindingCapture;
                if (capture != null && capture.owner is Component owner && owner.transform.IsChildOf(Cell.transform))
                    capture.Cancel(owner);
            }
            ClearFocus();
        }

        private void SetLocked(bool locked)
        {
            _locked = locked;
            if (locked)
            {
                Transform controls = Cell.transform;
                _gate = controls.GetComponent<CanvasGroup>() ?? controls.gameObject.AddComponent<CanvasGroup>();
                _defaultInteractable = _gate.interactable;
                _defaultRaycasts = _gate.blocksRaycasts;
                _defaultAlpha = _gate.alpha;
                _gate.interactable = false;
                _gate.blocksRaycasts = false;
                _gate.alpha = _defaultAlpha * .52f;
                CancelInput();
            }
            else if (_gate != null)
            {
                _gate.interactable = _defaultInteractable;
                _gate.blocksRaycasts = _defaultRaycasts;
                _gate.alpha = _defaultAlpha;
                if (_reason != null && Cell.m_text != null)
                    Cell.m_text.margin = _titleMargin;
            }
        }

        private void ShowReason()
        {
            if (Cell.m_text == null) return;
            RectTransform title = Cell.m_text.rectTransform;
            if (_reason == null)
            {
                _titleMargin = Cell.m_text.margin;
                _reason = Label(title, Cell.m_text, "MCE_LinkageReason", 12f);
                _reason.rectTransform.anchorMin = new Vector2(0f, .5f);
                _reason.rectTransform.anchorMax = new Vector2(1f, .5f);
                _reason.rectTransform.offsetMin = new Vector2(_titleMargin.x, -16f);
                _reason.rectTransform.offsetMax = new Vector2(-_titleMargin.z, -1f);
            }
            Cell.m_text.margin = new Vector4(_titleMargin.x, _titleMargin.y - 7f, _titleMargin.z, _titleMargin.w + 7f);
            _reason.text = (!State.Visible ?
                Loc.T("Hidden by condition", "条件隐藏", "條件隱藏") :
                Loc.T("Disabled by condition", "条件禁用", "條件停用")) + " · " + State.Reason;
            _reason.gameObject.SetActive(true);
        }

        private void ClearFocus()
        {
            EventSystem? system = EventSystem.current;
            if (system != null && !system.alreadySelecting && system.currentSelectedGameObject is GameObject selected
                && selected != null && selected.transform.IsChildOf(Cell.transform))
            {
                GameObject? target = null;
                if (Parent != null && Rows.TryGetValue(Parent, out var parents))
                    target = parents.Select(FirstControl).FirstOrDefault(candidate => candidate != null);
                if (target == null && _menu != null)
                {
                    int origin = Cell.transform.GetSiblingIndex();
                    // A disappearing sibling is still active until its animation finishes.
                    // Check final visibility as well, including siblings not refreshed yet.
                    var unavailable = Rows.Values.SelectMany(items => items)
                        .Where(row => !row.CanTakeFocus()).Select(row => row.Cell).ToHashSet();
                    target = _menu.m_spawnedCells.Where(cell => cell != null && cell != Cell &&
                            cell.gameObject.activeInHierarchy && !unavailable.Contains(cell))
                        .OrderBy(cell => Math.Abs(cell.transform.GetSiblingIndex() - origin))
                        .Select(GamepadSupport.PanelFocus.ValueControl).FirstOrDefault(candidate => candidate != null)
                        ?? FirstGroupButton(_menu);
                }
                system.SetSelectedGameObject(target);
            }
        }

        private bool CanTakeFocus()
        {
            if (Cell == null || !Cell.gameObject.activeInHierarchy || _locked || !_shown) return false;
            var state = _engine.Evaluate(Entry);
            return state.Present(!Entry.PermanentHidden, _search, ParentFolded || Group?.Collapsed(_search) == true).Editable;
        }

        internal static GameObject? FirstControl(Row row)
        {
            if (!row.CanTakeFocus()) return null;
            return GamepadSupport.PanelFocus.ValueControl(row.Cell);
        }
    }

    private sealed class Group
    {
        internal readonly List<Row> Rows = new();
        internal readonly GameObject Header;
        internal readonly bool Advanced;
        internal readonly bool Collapsible;
        internal readonly Group? Outer;
        internal readonly Button? Button;
        internal bool ShowOwner;
        internal readonly ConfigLinkageLayout.Block Block;
        internal GameObject Face => _surface.gameObject;
        private readonly LinkageHeadingWidth? _width;
        private readonly Image _surface;
        private readonly string _preference;
        private readonly string? _name;
        private readonly TextMeshProUGUI _text;
        private readonly Image _accent;
        private readonly RectTransform? _arrow;
        private readonly object[] _tags;
        private readonly LinkageEntry _first;
        private bool _expanded;

        internal Group(Transform parent, ConfigLinkageLayout.Block block, TMP_Text? font, Group? outer)
        {
            Block = block;
            _name = block.Name;
            _first = block.First.Entry!;
            _tags = _first.Tags!.ToArray();
            Advanced = block.Advanced;
            Collapsible = block.Collapsible;
            Outer = outer;
            string guid = block.First.Guid;
            string section = block.First.Entry!.DisplaySection;
            _preference = $"{Plugin.PluginGuid}.{(Advanced ? "advanced" : "group")}/{Uri.EscapeDataString(guid)}/{Uri.EscapeDataString(section)}/{Uri.EscapeDataString(_name ?? "")}";
            if (block.Path.Length != 0) _preference += "/" + block.Path;
            bool collapsedAtStart = Advanced || _name == "Entry position" && ManagerSettings.Owns(Original(_first));
            _expanded = ExpandedState.TryGetValue(_preference, out bool expanded) ? expanded : !collapsedAtStart;
            Header = new GameObject("MCE_LinkageGroup", typeof(RectTransform), typeof(LayoutElement));
            var rect = (RectTransform)Header.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(0, block.Height);
            Header.GetComponent<LayoutElement>().preferredHeight = block.Height;
            _surface = LinkageVisuals.Rect(rect, "LinkageHeading", block.Depth * 24f);
            _surface.raycastTarget = Collapsible;
            var face = _surface.rectTransform;
            face.offsetMax = new Vector2(0f, -block.Gap);
            if (Advanced)
            {
                face.pivot = new Vector2(0f,.5f);
                face.anchorMax = Vector2.up;
                face.anchoredPosition = new Vector2(block.Depth * 24f,0f);
                _width = Header.AddComponent<LinkageHeadingWidth>();
            }
            _accent = LinkageVisuals.Rect(face,"LinkageAccent");
            _accent.gameObject.SetActive(!Advanced);
            _accent.rectTransform.anchorMax = Vector2.up;
            _accent.rectTransform.offsetMin = new Vector2(0f, 6f);
            _accent.rectTransform.offsetMax = new Vector2(block.IsRoot ? 3f : 1.5f,-6f);
            _text = Label(face, font, "Caption", block.FontSize);
            _text.fontStyle = FontStyles.Normal;
            _text.fontWeight = FontWeight.Regular;
            _text.rectTransform.anchorMin = Vector2.zero;
            _text.rectTransform.anchorMax = Vector2.one;
            _text.rectTransform.offsetMin = new Vector2(Collapsible ? 30f : 12f, 0f);
            _text.rectTransform.offsetMax = new Vector2(-10f, 0f);
            if (!Collapsible) return;
            _arrow = LinkageVisuals.Chevron(face,15f);
            Button = face.gameObject.AddComponent<Button>();
            Button.targetGraphic = _surface;
            Button.onClick.AddListener(Toggle);
            GamepadSupport.MarkSelectable(face.gameObject, parent.GetComponentInParent<ScrollRect>(), rect);
        }

        internal bool Collapsed(bool search) => !search && (Collapsible && !_expanded || Outer?.Collapsed(false) == true);

        internal void Reveal()
        {
            _expanded = true;
            Outer?.Reveal();
        }

        internal void Refresh(bool search, bool animate = false)
        {
            if (Header == null) return;
            bool night = ModConfigLook.IsDark;
            byte opacity = Block.IsRoot ? (byte)160 : (byte)72;
            _surface.color = Advanced ? Color.clear : night
                ? new Color32(35,24,51,opacity) : new Color32(29,51,68,opacity);
            _accent.color = Block.IsRoot
                ? night ? new Color32(183,132,225,230) : new Color32(239,194,110,230)
                : LinkageVisuals.GuideColor;
            Color color = ModConfigLook.Cream;
            if (Advanced) color.a *= .82f;
            _text.color = color;
            if (_arrow != null) LinkageVisuals.ColorArrow(_arrow);
            int count = Rows.Count(row => !row.Entry.PermanentHidden && (search || row.State.Visible && !row.ParentFolded));
            bool shown = Outer?.Collapsed(search) != true && count > 0;
            if (Button != null)
            {
                Button.interactable = shown && !search;
                var system = EventSystem.current;
                if (!shown && system != null && !system.alreadySelecting && system.currentSelectedGameObject == Button.gameObject)
                {
                    var target = Outer;
                    while (target != null && (target.Button == null || !target.Button.IsInteractable())) target = target.Outer;
                    system.SetSelectedGameObject(target?.Button?.gameObject ??
                        Rows.Select(row => row.Parent).Where(entry => entry != null && ConfigLinkagePage.Rows.ContainsKey(entry))
                            .SelectMany(entry => ConfigLinkagePage.Rows[entry!]).Select(Row.FirstControl).FirstOrDefault(value => value != null)
                        ?? (_menu == null ? null : FirstGroupButton(_menu)));
                }
            }
            if (Header.activeSelf != shown || animate && Header.GetComponent<LinkageMotion>()?.enabled == true)
                LinkageMotion.Set(Header,shown,animate);
            string name = _name == null ? "" : LinkageLanguage.Group(Original(_first),_tags,_name);
            string advanced = LinkageLanguage.Words(Original(_first),"Advanced", "高级", "進階");
            if (Advanced)
            {
                if (Outer != null && Outer._name == _name && (!ShowOwner || name == Outer._text.text)) name = "";
                if (ShowOwner && name.Length == 0)
                    name = Block.First.Parent is LinkageEntry owner ? LinkageLanguage.Name(Original(owner))
                        : Outer?._text.text ?? LinkageLanguage.Name(Original(_first));
                name = name.Length == 0 ? advanced : name + " · " + advanced;
            }
            if (ManagerSettings.Owns(Original(_first)))
            {
                if (Advanced && _name == "Updates and installation")
                    name = LinkageLanguage.Words(Original(_first),"External manager","外部管理器","外部管理器");
                if (!Advanced) name += "  " + count;
            }
            _text.text = Advanced ? $"{name}  ({count})" : name;
            _width?.Fit(_surface.rectTransform, _text);
            if (_arrow != null) LinkageVisuals.Point(_arrow,!Collapsed(search),animate);
        }

        private void Toggle()
        {
            if (_search) return;
            CancelPlayback(true);
            _expanded = !_expanded;
            ExpandedState[_preference] = _expanded;
            SaveExpandedState();
            int rank = 0;
            foreach (Row row in Rows) row.Apply(false,true,_expanded ? .018f * Math.Min(4,rank++) : 0f);
            foreach (var group in Groups) group.Refresh(false,true);
        }
    }

    private static TextMeshProUGUI Label(Transform parent, TMP_Text? font, string name, float size)
    {
        var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(parent, false);
        if (font != null)
        {
            label.font = font.font;
            label.fontSharedMaterial = font.fontSharedMaterial;
            label.color = font.color;
        }
        label.fontSize = size;
        label.raycastTarget = false;
        label.richText = false;
        label.parseCtrlCharacters = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        return label;
    }
}
