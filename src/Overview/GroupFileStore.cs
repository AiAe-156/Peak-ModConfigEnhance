#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace ModConfigEnhance.Overview;

/// <summary>
/// 1.1.1：每个分组一个文件 <c>config\ModConfigEnhance\groups\&lt;分组ID&gt;.json</c>（名称、颜色、上级、排序、组内模组）。
/// 整合包把作者的分组放在这里，文件带 <c>pack</c>（包键）；模组管理器更新整合包时只覆盖包里带的文件，
/// 玩家自己建的分组文件不在包里，所以保留。同一模组出现在两个文件时，玩家建的分组（没有 <c>pack</c>）优先。
/// <c>_pack-&lt;包键&gt;.json</c> 是该包的分组清单：上一版清单里有、这一版没有的包分组文件会被删掉。
/// 纯逻辑，不引用 Unity / BepInEx（夹具 验证/分组分文件_20261124/ 直接链接本文件）。
/// </summary>
internal static class GroupFileStore
{
    internal const string Folder = "groups";
    internal const string PackListPrefix = "_pack-";

    private sealed class GroupFile
    {
        public int schemaVersion = 1;
        public string id = "", name = "", color = "#7CC7E6", description = "";
        public int order;
        public string parentId = "", pack = "";
        public List<Member> mods = new();
    }
    private sealed class Member { public string id = ""; public int order; }
    private sealed class PackList { public string pack = ""; public List<string> groups = new(); }

    internal sealed class Loaded
    {
        internal readonly List<OverviewGroup> Groups = new();
        internal readonly List<OverviewModRule> Rules = new();
        /// <summary>分组 ID → 读到它的文件与当时的内容（保存时内容没变就不写）。</summary>
        internal readonly Dictionary<string, string> Paths = new(StringComparer.Ordinal), Texts = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, List<string>> PackGroups = new(StringComparer.OrdinalIgnoreCase);
        internal readonly List<string> Warnings = new();
        internal bool PackGroupsChanged;
    }

    internal static string Directory(string root) => Path.Combine(root, Folder);

    internal static string FileName(string id)
    {
        var clean = new StringBuilder(id.Length);
        foreach (char c in id) clean.Append(c < 128 && (char.IsLetterOrDigit(c) || c == '-' || c == '_') ? c : '_');
        string name = clean.ToString().TrimStart('_');
        if (name.Length > 48) name = name.Substring(0, 48);
        if (name != id || name.Length == 0)
        {
            uint hash = 2166136261; foreach (char c in id) hash = (hash ^ c) * 16777619; // stable across runs, unlike string.GetHashCode
            name = (name.Length == 0 ? "group" : name) + "-" + hash.ToString("x8");
        }
        return name + ".json";
    }

    /// <summary>读全部分组文件。<paramref name="seenPackGroups"/> 是上次记下的各包分组清单。</summary>
    internal static Loaded Load(string root, IDictionary<string, List<string>>? seenPackGroups)
    {
        var result = new Loaded();
        string directory = Directory(root);
        if (seenPackGroups != null) foreach (var pair in seenPackGroups) result.PackGroups[pair.Key] = pair.Value?.ToList() ?? new();
        if (!System.IO.Directory.Exists(directory)) return result;
        string[] files;
        try { files = System.IO.Directory.GetFiles(directory, "*.json").OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToArray(); }
        catch (Exception error) { result.Warnings.Add(directory + ": " + error.Message); return result; }

        var removed = new HashSet<string>(StringComparer.Ordinal); // "包键\n分组ID"
        foreach (string file in files.Where(f => Path.GetFileName(f).StartsWith(PackListPrefix, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var list = JsonConvert.DeserializeObject<PackList>(File.ReadAllText(file, Encoding.UTF8));
                if (list == null || string.IsNullOrWhiteSpace(list.pack)) continue;
                var current = (list.groups ?? new()).Where(g => !string.IsNullOrEmpty(g)).Distinct(StringComparer.Ordinal).ToList();
                if (result.PackGroups.TryGetValue(list.pack, out var previous))
                    foreach (string gone in previous.Except(current, StringComparer.Ordinal)) removed.Add(list.pack.ToLowerInvariant() + "\n" + gone);
                if (previous == null || !previous.SequenceEqual(current, StringComparer.Ordinal)) { result.PackGroups[list.pack] = current; result.PackGroupsChanged = true; }
            }
            catch (Exception error) { result.Warnings.Add(Path.GetFileName(file) + ": " + error.Message); }
        }

        var read = new List<(GroupFile File, string Path, string Text)>();
        foreach (string file in files.Where(f => !Path.GetFileName(f).StartsWith("_", StringComparison.Ordinal)))
        {
            try
            {
                string text = File.ReadAllText(file, Encoding.UTF8);
                var group = JsonConvert.DeserializeObject<GroupFile>(text);
                if (group == null || string.IsNullOrEmpty(group.id)) { result.Warnings.Add(Path.GetFileName(file) + ": no group id"); continue; }
                if (group.schemaVersion != 1) { result.Warnings.Add(Path.GetFileName(file) + ": unsupported schemaVersion " + group.schemaVersion); continue; }
                group.pack ??= ""; group.mods ??= new();
                if (group.pack.Length > 0 && removed.Contains(group.pack.ToLowerInvariant() + "\n" + group.id))
                {
                    try { File.Delete(file); } catch (Exception error) { result.Warnings.Add(Path.GetFileName(file) + ": " + error.Message); }
                    continue;
                }
                read.Add((group, file, text));
            }
            catch (Exception error) { result.Warnings.Add(Path.GetFileName(file) + ": " + error.Message); }
        }

        // Same id twice (a copied file): the player's own copy wins, then the first by file name.
        var chosen = read.GroupBy(r => r.File.id, StringComparer.Ordinal).Select(g => g.OrderBy(r => r.File.pack.Length > 0 ? 1 : 0).First()).ToList();
        var claimed = new Dictionary<string, OverviewModRule>(StringComparer.OrdinalIgnoreCase);
        // Pack groups first, the player's groups afterwards: a mod listed in both ends up in the player's group.
        foreach (var item in chosen.OrderBy(r => r.File.pack.Length > 0 ? 0 : 1))
        {
            var g = item.File;
            result.Groups.Add(new OverviewGroup { id = g.id, name = g.name ?? "", color = string.IsNullOrEmpty(g.color) ? "#7CC7E6" : g.color, description = g.description ?? "", order = g.order, parentId = g.parentId ?? "", pack = g.pack });
            result.Paths[g.id] = item.Path; result.Texts[g.id] = item.Text;
            foreach (var member in g.mods.Where(m => m != null && !string.IsNullOrEmpty(m.id)))
                claimed[member.id] = new OverviewModRule { id = member.id, groupId = g.id, order = member.order };
        }
        result.Rules.AddRange(claimed.Values);
        return result;
    }

    /// <summary>把 <paramref name="state"/> 的分组写成文件：内容没变的不写，已不存在的分组删文件。返回新的读取结果（路径 / 内容）。</summary>
    internal static Loaded Save(string root, OverviewState state, Loaded previous, Action<string, string> write)
    {
        var result = new Loaded { PackGroupsChanged = false };
        foreach (var pair in previous.PackGroups) result.PackGroups[pair.Key] = pair.Value;
        string directory = Directory(root);
        foreach (var group in state.groups.Where(g => g != null && !string.IsNullOrEmpty(g.id)))
        {
            var file = new GroupFile
            {
                id = group.id, name = group.name, color = group.color, description = group.description, order = group.order, parentId = group.parentId, pack = group.pack ?? "",
                mods = state.mods.Where(r => r != null && r.groupId == group.id && !string.IsNullOrEmpty(r.id)).OrderBy(r => r.order).ThenBy(r => r.id, StringComparer.OrdinalIgnoreCase)
                    .Select(r => new Member { id = r.id, order = r.order }).ToList()
            };
            string text = JsonConvert.SerializeObject(file, Formatting.Indented);
            string path = previous.Paths.TryGetValue(group.id, out var known) ? known : Path.Combine(directory, FileName(group.id));
            if (!previous.Texts.TryGetValue(group.id, out var old) || old != text || !File.Exists(path)) write(path, text);
            result.Paths[group.id] = path; result.Texts[group.id] = text;
            result.Groups.Add(group);
        }
        foreach (var pair in previous.Paths.Where(p => !result.Paths.ContainsKey(p.Key)))
            if (!result.Paths.Values.Contains(pair.Value, StringComparer.OrdinalIgnoreCase) && File.Exists(pair.Value)) File.Delete(pair.Value);
        return result;
    }
}
