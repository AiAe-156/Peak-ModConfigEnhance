#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using ModConfigEnhance.Updating;

namespace ModConfigEnhance.Overview;

/// <summary>
/// plugins 文件夹变动提醒（用户 2026-11-21 定）。纯逻辑，不引用 Unity、不读盘。
/// 输入是概览扫描已经得到的行（包目录 + GUID + 所在分组），不另做目录遍历；分类目录 / 包的判定沿用
/// <see cref="GroupFolderPlanner.Classify"/>，分类目录 ↔ 分组的对应沿用 GroupFolderPlanner 的规则（先按名字，
/// 再按「直属模组至少两个且过半数在同一分组」推断），最多 3 层，更深的并入第 3 层（与智能分组一致）。
/// 三种变动：分组对应的文件夹被改名 → 分组改名；新建分类文件夹（含子文件夹）→ 建对应分组并放入其中的模组；
/// 模组搬到另一个分类文件夹 → 改归该文件夹对应的分组。只在「上次快照之后文件夹确实变了」时提醒；
/// 没有快照（第一次）时报告所有不一致。忽略 = 把当前布局记为快照，同一状态不再提醒，文件夹再变才会再提醒。
/// 嵌套在别的模组文件夹里的模组跟随外层，不单独提醒；直接放在 plugins 根、或放在「未分组」文件夹里的模组不提醒。
/// 1.1.1.a（MCE，2026-11-21）：与 IGMM 同名文件逐字相同（只多这一行注释），GroupFolderPlanner 用 MCE 精简版里已有的
/// Normalize / Parent / Leaf / NeverTouch / FolderName / Classify；MCE 只改分组，不移动任何文件。
/// </summary>
internal static class FolderLayoutWatch
{
    internal const string Root = "plugins";
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    /// <summary>整理目录时「未分组」文件夹可能用的名字（三语）。这些顶层文件夹不对应分组。</summary>
    internal static readonly string[] UngroupedFolderNames = { "Ungrouped", "未分组", "未分組" };

    /// <summary>One overview row: package folder relative to BepInEx ('/' or '\'), its GUIDs and its current group.</summary>
    internal sealed class Row
    {
        public string PackageRoot = "";
        public List<string> Guids = new();
        public string Name = "";
        public string GroupId = "";
    }

    internal sealed class Package
    {
        public string Key = "", Path = "", Container = "", Name = "", GroupId = "";
        public List<string> Guids = new();
        /// <summary>Rows of this package sit in different groups.</summary>
        public bool Mixed;
    }

    internal sealed class Layout
    {
        public readonly Dictionary<string, Package> Packages = new(StringComparer.Ordinal);
        /// <summary>Category folders (relative to BepInEx), every depth.</summary>
        public readonly HashSet<string> Containers = new(Paths);
    }

    /// <summary>Persisted between checks (manager runtime directory). Package key → its (folded) category folder.</summary>
    [Serializable]
    internal sealed class Snapshot
    {
        public int version = 1;
        public Dictionary<string, string> packages = new(StringComparer.Ordinal);
        public List<string> containers = new();
    }

    internal enum Kind { Rename, NewFolder, Move }

    internal sealed class Change
    {
        public Kind Kind;
        /// <summary>Rename: the group renamed. Move: the target group. NewFolder: the group the new top folder hangs under ("" = top level).</summary>
        public string GroupId = "";
        public string OldName = "", NewName = "";
        /// <summary>Rename: the renamed folder; NewFolder: the new top folder; Move: the folder the mod is in now.</summary>
        public string Folder = "";
        /// <summary>NewFolder: every new category folder to become a group, shallow first (the top folder first).</summary>
        public List<string> Folders = new();
        public List<Package> Packages = new();
        public string Signature = "";
    }

    public static string Normalize(string? path) => GroupFolderPlanner.Normalize(path);
    private static string Parent(string path) => GroupFolderPlanner.Parent(path);
    private static string Leaf(string path) => GroupFolderPlanner.Leaf(path);
    private static int Depth(string path) => path.Count(c => c == '/'); // plugins/A = 1
    private static bool Within(string path, string parent) => Paths.Equals(path, parent) || path.StartsWith(parent + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Category folders deeper than three levels count as their third-level ancestor (smart grouping folds them the same way).</summary>
    internal static string Fold(string container)
    {
        var parts = container.Split('/');
        return parts.Length <= GroupTree.MaxDepth + 1 ? container : string.Join("/", parts.Take(GroupTree.MaxDepth + 1));
    }

    internal static bool IsUngroupedFolder(string container)
    {
        var parts = container.Split('/');
        return parts.Length >= 2 && UngroupedFolderNames.Any(n => n.Equals(parts[1], StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] Packaging = { "plugins", "BepInEx", "patchers" };

    /// <summary>概览把包目录记成最近的 manifest 所在目录；有的包在自己的 plugins/（或 BepInEx/、patchers/）里另放一份
    /// manifest，这时那一层只是打包结构，模组文件夹是它的上一级（与 GroupFolderPlanner 的打包判定同一组名称）。</summary>
    internal static string PackageFolder(string root)
    {
        while (Depth(root) >= 2 && Packaging.Any(p => p.Equals(Leaf(root), StringComparison.OrdinalIgnoreCase))) root = Parent(root);
        return root;
    }

    internal static string KeyOf(IEnumerable<string> guids)
        => string.Join("|", guids.Where(g => !string.IsNullOrWhiteSpace(g)).Select(g => g.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).OrderBy(g => g, StringComparer.Ordinal));

    /// <summary>Folder layout from overview rows. Rows outside plugins/, loose files directly in plugins/, the manager's
    /// own folders (MMHOOK, pack data) and nested mods are left out. Two packages with the same GUID set are both left out.</summary>
    internal static Layout Build(IEnumerable<Row> rows)
    {
        var layout = new Layout();
        var byRoot = new Dictionary<string, List<Row>>(Paths);
        foreach (var row in rows)
        {
            if (row == null) continue;
            string root = PackageFolder(Normalize(row.PackageRoot));
            if (!root.StartsWith(Root + "/", StringComparison.OrdinalIgnoreCase) || GroupFolderPlanner.NeverTouch(root)) continue;
            (byRoot.TryGetValue(root, out var list) ? list : byRoot[root] = new List<Row>()).Add(row);
        }
        var entries = new Dictionary<string, FolderEntry>(Paths);
        foreach (string root in byRoot.Keys)
        {
            entries[root] = new FolderEntry { Path = root, IsDirectory = true, HasManifest = true };
            for (string folder = Parent(root); Depth(folder) >= 1; folder = Parent(folder))
                if (!entries.ContainsKey(folder)) entries[folder] = new FolderEntry { Path = folder, IsDirectory = true };
        }
        var cls = GroupFolderPlanner.Classify(entries.Values);
        foreach (string c in cls.Containers) layout.Containers.Add(c);
        // Rows whose folder is only packaging inside another package belong to that package.
        var merged = new Dictionary<string, List<Row>>(Paths);
        foreach (var pair in byRoot)
        {
            string owner = cls.Owner.TryGetValue(pair.Key, out var o) && o.Length > 0 ? o : pair.Key;
            if (cls.OuterOf.TryGetValue(owner, out var outer) && outer.Length > 0) continue; // nested: follows its outer mod
            (merged.TryGetValue(owner, out var list) ? list : merged[owner] = new List<Row>()).AddRange(pair.Value);
        }
        var duplicate = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in merged.OrderBy(p => p.Key, Paths))
        {
            var guids = pair.Value.SelectMany(r => r.Guids).Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            string key = KeyOf(guids);
            if (key.Length == 0) continue;
            string container = Parent(pair.Key);
            if (Depth(container) < 1) continue; // directly in plugins/
            var groups = pair.Value.Select(r => r.GroupId ?? "").ToList();
            var package = new Package
            {
                Key = key, Path = pair.Key, Container = Fold(container), Guids = guids,
                Name = pair.Value.Select(r => r.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? Leaf(pair.Key),
                GroupId = groups.GroupBy(g => g).OrderByDescending(g => g.Count()).First().Key,
                Mixed = groups.Distinct(StringComparer.Ordinal).Count() > 1
            };
            if (layout.Packages.ContainsKey(key)) { duplicate.Add(key); continue; }
            layout.Packages[key] = package;
        }
        foreach (string key in duplicate) layout.Packages.Remove(key);
        return layout;
    }

    internal static Snapshot SnapshotOf(Layout layout)
    {
        var snapshot = new Snapshot();
        foreach (var p in layout.Packages.Values.OrderBy(p => p.Key, StringComparer.Ordinal)) snapshot.packages[p.Key] = p.Container;
        snapshot.containers = layout.Containers.OrderBy(c => c, Paths).ToList();
        return snapshot;
    }

    internal static bool SameSnapshot(Snapshot? a, Snapshot? b)
    {
        if (a == null || b == null) return a == b;
        if (a.packages.Count != b.packages.Count || a.containers.Count != b.containers.Count) return false;
        foreach (var pair in a.packages) if (!b.packages.TryGetValue(pair.Key, out var c) || !Paths.Equals(c, pair.Value)) return false;
        return new HashSet<string>(a.containers, Paths).SetEquals(b.containers);
    }

    /// <summary>Category folder (folded, at most three levels, not the "Ungrouped" folder) → the group it stands for.</summary>
    internal static Dictionary<string, string> Map(Layout layout, IReadOnlyList<OverviewGroup> groups, out HashSet<string> named)
    {
        var map = new Dictionary<string, string>(Paths);
        named = new HashSet<string>(Paths);
        var tree = new GroupTree(groups);
        var byId = groups.Where(g => g != null && !string.IsNullOrEmpty(g.id)).GroupBy(g => g.id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var candidates = layout.Containers.Where(c => Depth(c) <= GroupTree.MaxDepth && !IsUngroupedFolder(c))
            .OrderBy(Depth).ThenBy(c => c, Paths).ToList();
        // 1) By name (planner rule); a group whose parent matches the parent folder's group is preferred.
        foreach (string c in candidates)
        {
            string parentGroup = Depth(c) <= 1 ? "" : map.TryGetValue(Parent(c), out var pg) ? pg : "?";
            var matches = byId.Values.Where(g => !taken.Contains(g.id) && Paths.Equals(GroupFolderPlanner.FolderName(g.name), Leaf(c))).ToList();
            var pick = matches.FirstOrDefault(g => tree.Parent(g.id) == parentGroup) ?? matches.FirstOrDefault();
            if (pick == null) continue;
            map[c] = pick.id; taken.Add(pick.id); named.Add(c);
        }
        // 2) By majority of the mods directly inside (planner rule: at least two, more than half in one group).
        foreach (string c in candidates)
        {
            if (map.ContainsKey(c)) continue;
            var direct = layout.Packages.Values.Where(p => Paths.Equals(p.Container, c)).ToList();
            if (direct.Count < 2) continue;
            var best = direct.Where(p => p.GroupId.Length > 0 && byId.ContainsKey(p.GroupId)).GroupBy(p => p.GroupId)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).FirstOrDefault();
            if (best == null || best.Count() * 2 <= direct.Count || taken.Contains(best.Key)) continue;
            map[c] = best.Key; taken.Add(best.Key);
        }
        return map;
    }

    /// <summary>Old category folders that were renamed: most of the mods that sat directly in it (and still exist) now sit in one new folder.</summary>
    private static Dictionary<string, string> RenamedFolders(Snapshot previous, Layout current)
    {
        var renamed = new Dictionary<string, string>(Paths);
        foreach (string old in previous.containers.Where(c => !current.Containers.Contains(c)).OrderBy(Depth))
        {
            var now = previous.packages.Where(p => Paths.Equals(p.Value, old) && current.Packages.ContainsKey(p.Key)).Select(p => current.Packages[p.Key].Container).ToList();
            if (now.Count == 0) continue;
            var best = now.GroupBy(c => c, Paths).OrderByDescending(g => g.Count()).First();
            if (best.Count() * 2 > now.Count) renamed[old] = best.Key;
        }
        return renamed;
    }

    private static string Translate(string old, Dictionary<string, string> renamed)
    {
        string? from = renamed.Keys.Where(k => Within(old, k)).OrderByDescending(k => k.Length).FirstOrDefault();
        return from == null ? old : renamed[from] + old.Substring(from.Length);
    }

    /// <summary>The changes worth asking about. <paramref name="previous"/> null = first check (no snapshot yet).</summary>
    internal static List<Change> Detect(Layout current, Snapshot? previous, IReadOnlyList<OverviewGroup> groups)
    {
        var changes = new List<Change>();
        if (groups == null || groups.Count == 0) return changes; // no groups: first-run smart grouping covers it
        var map = Map(current, groups, out var named);
        if (previous == null && map.Count == 0) return changes; // groups do not mirror folders at all
        var tree = new GroupTree(groups);
        var byId = groups.Where(g => g != null && !string.IsNullOrEmpty(g.id)).GroupBy(g => g.id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var oldContainers = previous == null ? new HashSet<string>(Paths) : new HashSet<string>(previous.containers, Paths);
        var renamed = previous == null ? new Dictionary<string, string>(Paths) : RenamedFolders(previous, current);
        bool Moved(Package p) => previous == null
            || previous.packages.TryGetValue(p.Key, out var old) && !Paths.Equals(Fold(Translate(old, renamed)), p.Container);

        // 1) Renamed folders: a folder mapped to a group by majority whose name differs (the group's own folder is gone).
        foreach (var pair in map.Where(m => !named.Contains(m.Key)).OrderBy(m => Depth(m.Key)).ThenBy(m => m.Key, Paths))
        {
            if (!byId.TryGetValue(pair.Value, out var group)) continue;
            if (Paths.Equals(GroupFolderPlanner.FolderName(group.name), Leaf(pair.Key))) continue;
            if (previous != null && oldContainers.Contains(pair.Key)) continue; // seen before (asked or ignored)
            changes.Add(new Change { Kind = Kind.Rename, GroupId = group.id, OldName = group.name, NewName = Leaf(pair.Key), Folder = pair.Key,
                Packages = current.Packages.Values.Where(p => Paths.Equals(p.Container, pair.Key)).OrderBy(p => p.Name, Paths).ToList(),
                Signature = "rename|" + group.id + "|" + pair.Key });
        }

        // 2) New category folders that no group stands for (top-most only; their subfolders come along).
        var unmapped = current.Containers.Where(c => Depth(c) <= GroupTree.MaxDepth && !IsUngroupedFolder(c) && !map.ContainsKey(c)).ToList();
        foreach (string top in unmapped.Where(c => Depth(c) == 1 || map.ContainsKey(Parent(c))).OrderBy(Depth).ThenBy(c => c, Paths))
        {
            var members = current.Packages.Values.Where(p => Within(p.Container, top)).OrderBy(p => p.Name, Paths).ToList();
            if (members.Count == 0) continue;
            var folders = unmapped.Where(c => Within(c, top)).OrderBy(Depth).ThenBy(c => c, Paths).ToList();
            if (previous != null && oldContainers.Contains(top) && folders.All(oldContainers.Contains) && !members.Any(Moved)) continue;
            string parentGroup = Depth(top) <= 1 ? "" : map[Parent(top)];
            changes.Add(new Change { Kind = Kind.NewFolder, GroupId = parentGroup, NewName = Leaf(top), Folder = top, Folders = folders, Packages = members,
                Signature = "new|" + top + "|" + string.Join(",", members.Select(m => m.Key)) });
        }

        // 3) Mods moved into a folder that stands for another group.
        foreach (var p in current.Packages.Values.OrderBy(p => p.Name, Paths))
        {
            if (!map.TryGetValue(p.Container, out var target)) continue;
            if (Paths.Equals(p.GroupId, target) && !p.Mixed) continue;
            if (!Moved(p)) continue;
            changes.Add(new Change { Kind = Kind.Move, GroupId = target, OldName = byId.TryGetValue(p.GroupId, out var from) ? from.name : "",
                NewName = byId.TryGetValue(target, out var to) ? to.name : "", Folder = p.Container, Packages = new List<Package> { p },
                Signature = "move|" + p.Key + "|" + p.Container });
        }
        return changes;
    }

    internal sealed class ApplyResult { public int Renamed, Created, Moved; public readonly List<OverviewGroup> NewGroups = new(); }

    /// <summary>Applies the chosen changes to the group list and the rules (one rule per GUID, via <paramref name="rule"/>).
    /// Order: new folders (groups created), renames, moves. Groups stay at most three levels deep; deeper new folders join
    /// the deepest group they may.</summary>
    internal static ApplyResult Apply(IEnumerable<Change> chosen, List<OverviewGroup> groups, Func<string, OverviewModRule> rule, Func<string>? newId = null)
    {
        newId ??= () => Guid.NewGuid().ToString("N");
        var result = new ApplyResult();
        var list = chosen.ToList();
        void Assign(Package p, string groupId) { foreach (string guid in p.Guids) rule(guid).groupId = groupId; }

        foreach (var change in list.Where(c => c.Kind == Kind.NewFolder))
        {
            var created = new Dictionary<string, string>(Paths);
            foreach (string folder in change.Folders.OrderBy(Depth).ThenBy(f => f, Paths))
            {
                string parent = Paths.Equals(folder, change.Folder) ? change.GroupId : created.TryGetValue(Parent(folder), out var pg) ? pg : change.GroupId;
                var tree = new GroupTree(groups);
                if (parent.Length > 0 && !tree.Contains(parent)) parent = "";
                int depth = parent.Length == 0 ? 1 : tree.Depth(parent) + 1;
                if (depth > GroupTree.MaxDepth) { created[folder] = parent; continue; } // too deep: its mods join the parent group
                var siblings = groups.Where(g => (tree.Contains(g.id) ? tree.Parent(g.id) : "") == parent).ToList();
                var group = new OverviewGroup
                {
                    id = newId(), name = Leaf(folder), parentId = parent, order = siblings.Count == 0 ? 0 : siblings.Max(g => g.order) + 1,
                    color = parent.Length == 0 ? GroupPalette.NextTopColor(tree.Roots.Select(g => g.color))
                        : GroupPalette.NextChildColor(tree.Get(parent)?.color, siblings.Select(g => g.color))
                };
                groups.Add(group); result.NewGroups.Add(group); result.Created++;
                created[folder] = group.id;
            }
            foreach (var p in change.Packages)
            {
                string? folder = created.Keys.Where(f => Within(p.Container, f)).OrderByDescending(f => f.Length).FirstOrDefault();
                if (folder != null) { Assign(p, created[folder]); result.Moved++; }
            }
        }
        foreach (var change in list.Where(c => c.Kind == Kind.Rename))
        {
            var group = groups.FirstOrDefault(g => g.id == change.GroupId);
            if (group == null || change.NewName.Length == 0) continue;
            group.name = change.NewName; result.Renamed++;
        }
        foreach (var change in list.Where(c => c.Kind == Kind.Move))
        {
            if (!groups.Any(g => g.id == change.GroupId)) continue;
            foreach (var p in change.Packages) { Assign(p, change.GroupId); result.Moved++; }
        }
        return result;
    }
}
