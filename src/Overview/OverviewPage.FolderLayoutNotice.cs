#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ModConfigEnhance.Overview;

/// <summary>plugins 文件夹变动提醒（用户 2026-11-21 定，规则见 <see cref="FolderLayoutWatch"/>；1.1.1.a 从 IGMM 移植）。
/// 只在进页重扫（PrepareCachedPage 里 <c>_list.Reload()</c> 真的跑了）之后比对一次，数据直接用这次扫描的 <see cref="Mods"/>，
/// 不另做目录遍历、不加常驻监控或每帧检查。列出变动让用户逐项勾选：「套用勾选的」走既有分组保存
/// （<c>_repo.Save()</c> + <c>OnGroupsSaved()</c>，与分组编辑、智能分组同一路径；MCE 没有草稿，立即保存）；
/// 「忽略」与套用都把当前布局记为快照（MCE 个人目录 config/ModConfigEnhance/<c>folder-layout.json</c>），同一状态不再提醒；
/// 按返回关掉 = 本次游戏内不再弹同样的变动。与 IGMM 的差别：MCE 没有方案，所以没有「正在使用的方案」条件。
/// 2026-11-25（M2）：整合包用户（手动包、商店包）不跳，玩家另外装的模组照常跳，规则见 <see cref="FolderLayoutPacks"/>。
/// 快照改存玩家自己的 <c>folder-layout-player.json</c>（另记各整合包的 _pack 清单指纹）：手动包会带 <c>folder-layout.json</c>，
/// 包更新时整个覆盖，玩家忽略过的自己文件夹会再跳；旧文件只在没有玩家快照时读一次当作上次快照。</summary>
internal sealed partial class OverviewPage
{
    private bool _folderLayoutPending;
    private static readonly HashSet<string> FolderLayoutShown = new(StringComparer.Ordinal);
    private static FolderLayoutWatch.Snapshot? _folderSnapshot;
    /// <summary>上次快照时各整合包的 _pack 清单指纹；null = 没记过（首次或旧版快照），所有包都算新到。</summary>
    private static Dictionary<string, string>? _folderPackStamps;
    private static bool _folderSnapshotRead, _folderSnapshotOwn;

    private string FolderSnapshotPath => Path.Combine(_repo.ConfigRootDirectory, "folder-layout-player.json");
    private string LegacyFolderSnapshotPath => Path.Combine(_repo.ConfigRootDirectory, "folder-layout.json");

    private FolderLayoutWatch.Snapshot? ReadFolderSnapshot()
    {
        if (_folderSnapshotRead) return _folderSnapshot;
        _folderSnapshotRead = true;
        try
        {
            if (File.Exists(FolderSnapshotPath))
            {
                var json = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(FolderSnapshotPath, System.Text.Encoding.UTF8));
                _folderSnapshot = json.ToObject<FolderLayoutWatch.Snapshot>();
                _folderPackStamps = json["packs"] is Newtonsoft.Json.Linq.JObject packs
                    ? new Dictionary<string, string>(packs.ToObject<Dictionary<string, string>>() ?? new(), StringComparer.OrdinalIgnoreCase) : null;
                _folderSnapshotOwn = true;
            }
            else if (File.Exists(LegacyFolderSnapshotPath))
                _folderSnapshot = JsonConvert.DeserializeObject<FolderLayoutWatch.Snapshot>(File.ReadAllText(LegacyFolderSnapshotPath, System.Text.Encoding.UTF8));
        }
        catch (Exception error) { Plugin.Log.LogWarning("[文件夹变动] 快照读取失败，按首次检查处理：" + error.Message); _folderSnapshot = null; _folderPackStamps = null; }
        return _folderSnapshot;
    }

    private void WriteFolderSnapshot(FolderLayoutWatch.Snapshot snapshot, Dictionary<string, string> packStamps)
    {
        bool samePacks = _folderPackStamps != null && _folderPackStamps.Count == packStamps.Count
            && packStamps.All(p => _folderPackStamps.TryGetValue(p.Key, out var stamp) && stamp == p.Value);
        if (_folderSnapshotOwn && samePacks && FolderLayoutWatch.SameSnapshot(_folderSnapshot, snapshot)) return;
        try
        {
            var json = Newtonsoft.Json.Linq.JObject.FromObject(snapshot);
            json["packs"] = Newtonsoft.Json.Linq.JObject.FromObject(packStamps);
            OverviewRepository.AtomicWrite(FolderSnapshotPath, json.ToString(Formatting.Indented));
            _folderSnapshot = snapshot; _folderPackStamps = new Dictionary<string, string>(packStamps, StringComparer.OrdinalIgnoreCase); _folderSnapshotOwn = true;
        }
        catch (Exception error) { Plugin.Log.LogWarning("[文件夹变动] 快照写入失败：" + error.Message); }
    }

    private List<FolderLayoutWatch.Row> FolderLayoutRows()
    {
        string bep = Path.GetFullPath(Paths.BepInExRootPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var rows = new List<FolderLayoutWatch.Row>();
        foreach (var mod in Mods)
        {
            if (mod.LooseFile || string.IsNullOrEmpty(mod.PackageRoot)) continue;
            string full;
            try { full = Path.GetFullPath(mod.PackageRoot); } catch (Exception) { continue; }
            if (!full.StartsWith(bep, StringComparison.OrdinalIgnoreCase)) continue;
            rows.Add(new FolderLayoutWatch.Row
            {
                PackageRoot = full.Substring(bep.Length), Name = mod.DisplayName, GroupId = mod.Rule?.groupId ?? "",
                Guids = mod.PluginGuids.Concat(new[] { mod.Guid }).Where(g => !string.IsNullOrEmpty(g)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            });
        }
        return rows;
    }

    private void MaybeOfferFolderLayout()
    {
        if (!_folderLayoutPending || OverviewUi.HasModal) return; // 别的弹窗开着就留到下次进入
        _folderLayoutPending = false;
        try
        {
            var previous = ReadFolderSnapshot();
            var packs = FolderLayoutPacks.Read(_repo.ConfigRootDirectory);
            var changes = FolderLayoutPacks.Detect(FolderLayoutRows(), previous, _folderPackStamps, _repo.State.groups, packs, out var layout);
            var current = FolderLayoutWatch.SnapshotOf(layout);
            var stamps = FolderLayoutPacks.Stamps(packs);
            if (changes.Count == 0) { WriteFolderSnapshot(current, stamps); return; } // 含：整合包新到 / 更新，只有包自己的变动 → 静默记下
            if (changes.All(c => FolderLayoutShown.Contains(c.Signature))) return; // 本次游戏内按返回关过
            foreach (var change in changes) FolderLayoutShown.Add(change.Signature);
            Plugin.Log.LogInfo("[文件夹变动] 发现 " + changes.Count + " 项：" + string.Join("；", changes.Select(c => c.Signature)));
            ShowFolderLayout(changes, current, stamps);
        }
        catch (Exception error) { Plugin.Log.LogWarning("[文件夹变动] 检查失败：" + error.Message); }
    }

    private string FolderChangeTitle(FolderLayoutWatch.Change change) => change.Kind switch
    {
        FolderLayoutWatch.Kind.Rename => Loc.F("Rename group \"{0}\" to \"{1}\"", "分组「{0}」改名为「{1}」", "分組「{0}」改名為「{1}」", change.OldName, change.NewName),
        FolderLayoutWatch.Kind.NewFolder => change.Folders.Count > 1
            ? Loc.F("New group \"{0}\" with {1} subgroups, holding {2} mods", "新建分组「{0}」（含 {1} 个子分组），放入 {2} 个模组", "新建分組「{0}」（含 {1} 個子分組），放入 {2} 個模組", change.NewName, change.Folders.Count - 1, change.Packages.Count)
            : Loc.F("New group \"{0}\", holding {1} mods", "新建分组「{0}」，放入 {1} 个模组", "新建分組「{0}」，放入 {1} 個模組", change.NewName, change.Packages.Count),
        _ => Loc.F("{0} → group \"{1}\"", "{0} → 分组「{1}」", "{0} → 分組「{1}」", change.Packages.FirstOrDefault()?.Name ?? "", change.NewName)
    };

    /// <summary>同一次提醒里目标分组也在改名时，搬移项写明「勾选改名后叫什么」，免得看到旧名以为放错。</summary>
    private static string FolderMoveRenameNote(FolderLayoutWatch.Change change, List<FolderLayoutWatch.Change> all)
    {
        if (change.Kind != FolderLayoutWatch.Kind.Move) return "";
        var rename = all.FirstOrDefault(c => c.Kind == FolderLayoutWatch.Kind.Rename && c.GroupId == change.GroupId);
        return rename == null ? "" : Loc.F(" (named \"{0}\" if the rename is ticked)", "（勾选改名后叫「{0}」）", "（勾選改名後叫「{0}」）", rename.NewName);
    }

    private string FolderChangeDetail(FolderLayoutWatch.Change change)
    {
        string folder = change.Folder.Length > FolderLayoutWatch.Root.Length ? change.Folder.Substring(FolderLayoutWatch.Root.Length + 1) : change.Folder;
        switch (change.Kind)
        {
            case FolderLayoutWatch.Kind.Rename:
                return Loc.F("The folder is now called \"{0}\" ({1} mods directly inside).", "文件夹现在叫「{0}」（直属 {1} 个模组）。", "資料夾現在叫「{0}」（直屬 {1} 個模組）。", folder, change.Packages.Count);
            case FolderLayoutWatch.Kind.NewFolder:
                string parent = change.GroupId.Length == 0 ? Loc.T("top level", "顶层", "頂層") : new GroupTree(_repo.State.groups).Path(change.GroupId);
                return Loc.F("New folder \"{0}\"; the group goes under {1}. Mods: {2}", "新文件夹「{0}」，分组放在「{1}」下。模组：{2}", "新資料夾「{0}」，分組放在「{1}」下。模組：{2}",
                    folder, parent, string.Join("、", change.Packages.Take(6).Select(p => p.Name)) + (change.Packages.Count > 6 ? " …" : ""));
            default:
                string from = change.OldName.Length == 0 ? Loc.T("Ungrouped", "未分组", "未分組") : change.OldName;
                return Loc.F("Now in folder \"{0}\"; currently in group \"{1}\".", "现在在文件夹「{0}」；目前分组「{1}」。", "現在在資料夾「{0}」；目前分組「{1}」。", folder, from);
        }
    }

    private void ShowFolderLayout(List<FolderLayoutWatch.Change> changes, FolderLayoutWatch.Snapshot current, Dictionary<string, string> stamps)
    {
        var panel = OverviewUi.CreateModalPanel("MCE_FolderLayout", 820, 640); if (panel == null) return;
        OverviewUi.SaveDialogHeader(panel, Loc.T("Your plugins folders changed", "plugins 文件夹有变动", "plugins 資料夾有變動"),
            Loc.T("Folders were moved, renamed or added outside the game. Tick the group changes you want; nothing is changed until you apply. No file is moved.",
                  "有文件夹在游戏外被移动、改名或新建。勾选要同步的分组改动，点套用前什么都不会改；不会移动任何文件。",
                  "有資料夾在遊戲外被移動、改名或新建。勾選要同步的分組改動，點套用前什麼都不會改；不會移動任何檔案。"));
        var host = OverviewUi.Panel("FolderLayoutList", panel, ModConfigLook.Surface(new Color(.065f, .08f, .095f, 1))); OverviewUi.Fill(host);
        host.offsetMin = new Vector2(24, 82); host.offsetMax = new Vector2(-24, -124);
        var scroll = OverviewUi.Rect("Scroll", host).gameObject.AddComponent<ScrollRect>();
        var area = (RectTransform)scroll.transform; OverviewUi.Fill(area, 8);
        scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40;
        var viewport = OverviewUi.Rect("Viewport", area); OverviewUi.Fill(viewport); viewport.offsetMax = new Vector2(-14, 0);
        viewport.gameObject.AddComponent<RectMask2D>(); viewport.gameObject.AddComponent<Image>().color = Color.clear;
        var content = OverviewUi.Rect("Content", viewport); content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(0, 1); content.sizeDelta = Vector2.zero;
        scroll.viewport = viewport; scroll.content = content;
        ManagementUi.Scrollbar(area, scroll);
        var chosen = new HashSet<FolderLayoutWatch.Change>(changes);
        Button? apply = null;
        void Refresh() { if (apply != null) apply.interactable = chosen.Count > 0; }
        float width = Mathf.Max(300, viewport.rect.width), y = 0;
        var kinds = new[] { FolderLayoutWatch.Kind.Rename, FolderLayoutWatch.Kind.NewFolder, FolderLayoutWatch.Kind.Move };
        foreach (var kind in kinds)
        {
            var items = changes.Where(c => c.Kind == kind).ToList();
            if (items.Count == 0) continue;
            string heading = kind == FolderLayoutWatch.Kind.Rename ? Loc.T("Renamed folders", "改名的文件夹", "改名的資料夾")
                : kind == FolderLayoutWatch.Kind.NewFolder ? Loc.T("New folders", "新建的文件夹", "新建的資料夾")
                : Loc.T("Mods moved to another folder", "搬到别的文件夹的模组", "搬到別的資料夾的模組");
            var title = OverviewUi.Text(content, heading + " · " + items.Count, 15); title.color = OverviewUi.Muted;
            OverviewUi.PlaceClipped(title, 4, y, width - 8, 22); y += 26;
            foreach (var change in items)
            {
                var item = change;
                var row = OverviewUi.Panel("Change_" + item.Signature.GetHashCode().ToString("X8"), content, ModConfigLook.Surface(new Color(.1f, .11f, .12f, .95f)));
                const float height = 50;
                var check = OverviewUi.Check(row, true, on => { if (on) chosen.Add(item); else chosen.Remove(item); Refresh(); });
                OverviewUi.Place((RectTransform)check.transform, 10, (height - 22) / 2, 22, 22);
                var name = OverviewUi.Text(row, FolderChangeTitle(item) + FolderMoveRenameNote(item, changes), 16); name.color = OverviewUi.Ivory;
                OverviewUi.PlaceClipped(name, 44, 4, width - 56, 22);
                var detail = OverviewUi.Text(row, FolderChangeDetail(item), 13); detail.color = OverviewUi.Muted;
                OverviewUi.PlaceClipped(detail, 44, 26, width - 56, 20);
                OverviewUi.Place(row, 0, y, width, height); y += height + 3;
            }
            y += 6;
        }
        content.sizeDelta = new Vector2(0, y + 4);

        void Ignore()
        {
            WriteFolderSnapshot(current, stamps);
            OverviewUi.CloseModal();
            SetStatus(Loc.T("Folder changes ignored. You will be asked again when these folders change.", "已忽略这些文件夹变动；这些文件夹再变动时才会再提醒。", "已忽略這些資料夾變動；這些資料夾再變動時才會再提醒。"));
        }
        void Apply()
        {
            var selected = changes.Where(chosen.Contains).ToList();
            if (selected.Count == 0) return;
            var state = _repo.State;
            var groupList = state.groups.ToList();
            var groupFields = state.groups.Select(g => (Group: g, g.name, g.parentId, g.order)).ToList();
            var rules = new List<(OverviewModRule Rule, string GroupId)>();
            try
            {
                OverviewModRule Rule(string guid) { var rule = _repo.GetRule(guid); rules.Add((rule, rule.groupId)); return rule; }
                var result = FolderLayoutWatch.Apply(selected, state.groups, Rule);
                _repo.Save(); // MCE 立即保存（IGMM 这里是 SavePackInformation(ConfigurationSaveScope.Groups)）
                WriteFolderSnapshot(current, stamps);
                OverviewUi.CloseModal();
                OnGroupsSaved(); // 与分组编辑、智能分组同一刷新路径
                SetStatus(Loc.F("Groups updated from your folders: {0} renamed, {1} created, {2} mods regrouped.", "已按文件夹更新分组：改名 {0} 个、新建 {1} 个、调整 {2} 个模组。", "已按資料夾更新分組：改名 {0} 個、新建 {1} 個、調整 {2} 個模組。",
                    result.Renamed, result.Created, result.Moved));
                Plugin.Log.LogInfo("[文件夹变动] 已套用 " + selected.Count + " 项：改名 " + result.Renamed + "、新建 " + result.Created + "、调整 " + result.Moved);
            }
            catch (Exception error)
            {
                // 保存失败：分组与成员都退回改动前（与智能分组的回退同样做法，另外还原改名）。
                state.groups.Clear(); state.groups.AddRange(groupList);
                foreach (var (group, name, parentId, order) in groupFields) { group.name = name; group.parentId = parentId; group.order = order; }
                for (int i = rules.Count - 1; i >= 0; i--) rules[i].Rule.groupId = rules[i].GroupId;
                SetStatus(Loc.T("Could not save the groups: ", "分组保存失败：", "分組儲存失敗：") + error.Message); // MCE 没有 Loc.LocalizeMessage
            }
        }
        OverviewUi.SaveDialogAction(panel, Loc.T("Ignore", "忽略", "忽略"), Ignore, 20, 110, UiActionRole.Neutral);
        apply = OverviewUi.SaveDialogAction(panel, Loc.T("Apply ticked", "套用勾选的", "套用勾選的"), Apply, 140, 170, UiActionRole.Commit);
        Refresh();
        UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(apply.gameObject);
    }
}
