#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ModConfigEnhance.Overview;

/// <summary>
/// 1.1.1.a（2026-11-25，核对报告 L8，用户「补上」）：整合包改了发布名称（包键）后，把旧包键留在玩家目录的东西接到新包上。
/// IGMM 在新包的 <c>groups\_pack-&lt;新键&gt;.json</c> 里写 <c>previousKeys</c>（这个整合包以前用过的全部包键，字符串数组；
/// 没改过名就没有这个字段）。MCE 启动时（读语言、手柄预设之前）和每次读分组前跑一次，可重复跑：
/// <list type="bullet">
/// <item>旧包的分组：新包里有同 ID（其次同名）的分组 → 旧分组并进去（玩家放进旧分组、新包又没放到别处的模组加进新分组），删旧文件；
///   没有对应的新分组、但里面有玩家的模组或玩家建的子分组 → 改成玩家自己的分组（去掉 pack，只留这些模组）；否则删掉。
///   玩家自己的分组若挂在旧分组下，改挂到对应的新分组。同一个包因此不会同时有新旧两套分组。</item>
/// <item>旧的 <c>_pack-&lt;旧键&gt;.json</c> 删掉；旧的 <c>gamepad-combos.pack-&lt;旧键&gt;.json</c>、<c>language\&lt;语言&gt;_&lt;旧键&gt;.txt</c>
///   移到 <c>cache\retired-packs\&lt;旧键&gt;\</c>（不再生效；旧版 MCE 可能把玩家改名写进过旧语言文件，留一份以免丢）。</item>
/// <item>文件夹变动提醒快照 <c>folder-layout-player.json</c> 里旧包的指纹删掉。</item>
/// </list>
/// 连续改名（A→B→C）：C 的 previousKeys 含 A、B；万一只写了 B，也顺着 B 自己的 previousKeys 找到 A。
/// 改回旧名（A→B→A）：按清单文件修改时间，新的那份算现在的包，只收掉比它旧的。
/// 纯逻辑 + 读写 config 目录，不引用 Unity / BepInEx（夹具 验证/整合包改名_20261125/ 直接链接本文件）。
/// </summary>
internal static class PackRenames
{
    private static readonly StringComparer Ci = StringComparer.OrdinalIgnoreCase;
    private const string GroupsFolder = "groups", PackListPrefix = "_pack-", ComboPrefix = "gamepad-combos.pack-", SnapshotFile = "folder-layout-player.json";
    internal const string RetiredFolder = "cache/retired-packs";

    internal sealed class Result
    {
        /// <summary>被现在的包取代的旧包键（不论文件还在不在）：调用方据此清掉记住的状态（overview.json 的 packGroups）。</summary>
        public readonly List<string> Retired = new();
        /// <summary>这次实际做了的事（写日志用）。没有 = 什么都没改。</summary>
        public readonly List<string> Actions = new();
    }

    private sealed class PackList { public string Key = "", Path = ""; public DateTime Modified; public List<string> Previous = new(); public HashSet<string> Groups = new(StringComparer.Ordinal); }
    private sealed class GroupFile
    {
        public string Path = ""; public JObject Json = new(); public bool Dirty, Remove;
        public string Id => ((string?)Json["id"] ?? "").Trim();
        public string Pack => ((string?)Json["pack"] ?? "").Trim();
        public string Name => ((string?)Json["name"] ?? "").Trim();
        public string ParentId { get => ((string?)Json["parentId"] ?? "").Trim(); set { if (ParentId != value) { Json["parentId"] = value; Dirty = true; } } }
        public JArray Mods => Json["mods"] as JArray ?? (JArray)(Json["mods"] = new JArray());
        public IEnumerable<string> ModIds => Mods.OfType<JObject>().Select(m => ((string?)m["id"] ?? "").Trim()).Where(id => id.Length > 0);
    }

    internal static Result Migrate(string root)
    {
        var result = new Result();
        string groups = Path.Combine(root, GroupsFolder);
        if (!Directory.Exists(groups)) return result;
        string[] files;
        try { files = Directory.GetFiles(groups, "*.json"); } catch (Exception) { return result; }
        var lists = files.Where(f => Path.GetFileName(f).StartsWith(PackListPrefix, StringComparison.OrdinalIgnoreCase)).Select(ReadList).Where(l => l != null).Select(l => l!).ToList();
        if (!lists.Any(l => l.Previous.Count > 0)) return result; // 没有包改过名：什么都不做

        // 新的清单在前；一个包只收掉还没被认作「现在的包」的旧键，并顺着旧包自己的 previousKeys 往前找。
        var byKey = lists.GroupBy(l => l.Key, Ci).ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.Modified).First(), Ci);
        var alive = new HashSet<string>(Ci);
        var retiredBy = new Dictionary<string, string>(Ci); // 旧键 → 现在的包键
        foreach (var list in byKey.Values.OrderByDescending(l => l.Modified).ThenBy(l => l.Key, StringComparer.Ordinal))
        {
            if (retiredBy.ContainsKey(list.Key)) continue;
            alive.Add(list.Key);
            var pending = new Queue<string>(list.Previous);
            while (pending.Count > 0)
            {
                string old = pending.Dequeue();
                if (old.Length == 0 || alive.Contains(old) || retiredBy.ContainsKey(old)) continue;
                retiredBy[old] = list.Key;
                if (byKey.TryGetValue(old, out var oldList)) foreach (string earlier in oldList.Previous) pending.Enqueue(earlier);
            }
        }
        result.Retired.AddRange(retiredBy.Keys.OrderBy(k => k, StringComparer.Ordinal));
        if (retiredBy.Count == 0) return result;

        var groupFiles = files.Where(f => !Path.GetFileName(f).StartsWith("_", StringComparison.Ordinal)).Select(ReadGroup).Where(g => g != null && g.Id.Length > 0).Select(g => g!).ToList();
        foreach (var target in retiredBy.GroupBy(p => p.Value, Ci))
            MergeGroups(target.Key, byKey[target.Key].Groups, new HashSet<string>(target.Select(p => p.Key), Ci), groupFiles, result);

        foreach (var group in groupFiles.Where(g => g.Dirty && !g.Remove)) Write(group.Path, group.Json.ToString(Formatting.Indented));
        var kept = new HashSet<string>(groupFiles.Where(g => !g.Remove).Select(g => Path.GetFullPath(g.Path)), Ci);
        foreach (var group in groupFiles.Where(g => g.Remove && !kept.Contains(Path.GetFullPath(g.Path)))) File.Delete(group.Path);
        foreach (var pair in retiredBy)
        {
            if (byKey.TryGetValue(pair.Key, out var list) && File.Exists(list.Path)) { File.Delete(list.Path); result.Actions.Add("删除旧分组清单 " + Path.GetFileName(list.Path) + "（已改名为 " + pair.Value + "）"); }
            RetireFiles(root, pair.Key, result);
        }
        ForgetSnapshotStamps(root, retiredBy.Keys, result);
        return result;
    }

    /// <summary>旧包 <paramref name="olds"/> 的分组并到现在的包 <paramref name="current"/>。
    /// 改回旧名（A→B→A）时，第一次用 A 留下、现在 A 的清单里已没有的分组也算旧分组（否则同一个包会有两套）。</summary>
    private static void MergeGroups(string current, ISet<string> currentList, ISet<string> olds, List<GroupFile> all, Result result)
    {
        bool IsCurrent(GroupFile g) => g.Pack.Equals(current, StringComparison.OrdinalIgnoreCase);
        var oldGroups = all.Where(g => olds.Contains(g.Pack) || (IsCurrent(g) && currentList.Count > 0 && !currentList.Contains(g.Id))).ToList();
        if (oldGroups.Count == 0) return;
        var oldSet = new HashSet<GroupFile>(oldGroups);
        var newGroups = all.Where(g => IsCurrent(g) && !oldSet.Contains(g)).ToList();
        var others = all.Except(oldGroups).ToList();
        var claimed = new HashSet<string>(others.SelectMany(g => g.ModIds), Ci); // 新包、玩家自己、其他包的分组已经放着的模组
        var oldIds = new HashSet<string>(oldGroups.Select(g => g.Id), StringComparer.Ordinal);
        var matched = new Dictionary<string, GroupFile>(StringComparer.Ordinal);
        var taken = new HashSet<GroupFile>();
        foreach (var old in oldGroups) // 先按 ID，再按名字
        {
            var match = newGroups.FirstOrDefault(n => !taken.Contains(n) && n.Id == old.Id);
            if (match != null) { matched[old.Id] = match; taken.Add(match); }
        }
        foreach (var old in oldGroups.Where(o => !matched.ContainsKey(o.Id)))
        {
            var match = newGroups.FirstOrDefault(n => !taken.Contains(n) && n.Name.Length > 0 && n.Name.Equals(old.Name, StringComparison.OrdinalIgnoreCase));
            if (match != null) { matched[old.Id] = match; taken.Add(match); }
        }
        // 玩家放进旧分组、别处都没放着的模组（同一模组在两个旧分组里只算第一个）
        var leftovers = new Dictionary<string, List<JObject>>(StringComparer.Ordinal);
        var seen = new HashSet<string>(Ci);
        foreach (var old in oldGroups)
            leftovers[old.Id] = old.Mods.OfType<JObject>().Where(m => { string id = ((string?)m["id"] ?? "").Trim(); return id.Length > 0 && !claimed.Contains(id) && seen.Add(id); }).ToList();
        bool HasPlayerChildren(GroupFile old) => all.Any(g => g.Pack.Length == 0 && !oldIds.Contains(g.Id) && g.ParentId == old.Id);
        var converted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var old in oldGroups.Where(o => !matched.ContainsKey(o.Id)))
            if (leftovers[old.Id].Count > 0 || HasPlayerChildren(old)) converted.Add(old.Id);
        // 转成玩家分组的旧分组若挂在别的旧分组下，那个旧分组也得留着（或已并进新分组）
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (var old in oldGroups.Where(o => converted.Contains(o.Id)).ToList())
                if (oldIds.Contains(old.ParentId) && !matched.ContainsKey(old.ParentId) && converted.Add(old.ParentId)) grew = true;
        }
        string Map(string id) => !oldIds.Contains(id) ? id : matched.TryGetValue(id, out var n) ? n.Id : converted.Contains(id) ? id : "";

        foreach (var old in oldGroups)
        {
            string oldPack = old.Pack;
            if (matched.TryGetValue(old.Id, out var into))
            {
                int order = into.Mods.OfType<JObject>().Select(m => (int?)m["order"] ?? 0).DefaultIfEmpty(-1).Max();
                foreach (var mod in leftovers[old.Id]) into.Mods.Add(new JObject { ["id"] = mod["id"], ["order"] = ++order });
                if (leftovers[old.Id].Count > 0) into.Dirty = true;
                old.Remove = true;
                result.Actions.Add($"旧分组「{old.Name}」（{oldPack}）并入新分组「{into.Name}」，带过去 {leftovers[old.Id].Count} 个模组");
            }
            else if (converted.Contains(old.Id))
            {
                old.Json["pack"] = "";
                old.Json["mods"] = new JArray(leftovers[old.Id].Select(m => (JToken)m.DeepClone()));
                old.ParentId = Map(old.ParentId);
                old.Dirty = true;
                result.Actions.Add($"旧分组「{old.Name}」（{oldPack}）新包里没有，留作玩家分组（{leftovers[old.Id].Count} 个模组）");
            }
            else { old.Remove = true; result.Actions.Add($"删除旧分组「{old.Name}」（{oldPack}，模组都已在新包的分组里）"); }
        }
        foreach (var group in all.Where(g => !oldSet.Contains(g) || converted.Contains(g.Id)))
            if (oldIds.Contains(group.ParentId)) group.ParentId = Map(group.ParentId);
    }

    /// <summary>旧包的手柄预设与语言文件移到 cache\retired-packs\&lt;旧键&gt;\。</summary>
    private static void RetireFiles(string root, string key, Result result)
    {
        var names = new HashSet<string>(new[] { key, LanguagePackFiles.SafeName(key) }, Ci);
        string destination = Path.Combine(root, RetiredFolder.Replace('/', Path.DirectorySeparatorChar), LanguagePackFiles.SafeName(key));
        var moves = new List<(string From, string To)>();
        try
        {
            foreach (string file in Directory.Exists(root) ? Directory.GetFiles(root, ComboPrefix + "*.json") : Array.Empty<string>())
            {
                string name = Path.GetFileNameWithoutExtension(file).Substring(ComboPrefix.Length);
                if (names.Contains(name)) moves.Add((file, Path.Combine(destination, Path.GetFileName(file))));
            }
            string language = Path.Combine(root, "language");
            foreach (string file in Directory.Exists(language) ? Directory.GetFiles(language, "*.txt") : Array.Empty<string>())
            {
                string? suffix = LanguagePackFiles.Suffix(file);
                if (suffix != null && names.Contains(suffix)) moves.Add((file, Path.Combine(destination, "language", Path.GetFileName(file))));
            }
        }
        catch (Exception) { return; }
        foreach (var (from, to) in moves)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            string target = File.Exists(to) ? to + "." + DateTime.Now.ToString("yyyyMMdd_HHmmss") : to;
            File.Move(from, target);
            result.Actions.Add("移走旧包文件 " + Path.GetFileName(from) + " → " + RetiredFolder + "/" + LanguagePackFiles.SafeName(key) + "/");
        }
    }

    /// <summary>文件夹变动提醒快照里旧包的指纹删掉（布局本身不分包，不用动）。</summary>
    private static void ForgetSnapshotStamps(string root, IEnumerable<string> keys, Result result)
    {
        string path = Path.Combine(root, SnapshotFile);
        if (!File.Exists(path)) return;
        JObject json;
        try { json = JObject.Parse(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿')); } catch (Exception) { return; }
        if (json["packs"] is not JObject packs) return;
        var gone = packs.Properties().Where(p => keys.Contains(p.Name, Ci)).ToList();
        if (gone.Count == 0) return;
        foreach (var p in gone) p.Remove();
        Write(path, json.ToString(Formatting.Indented));
        result.Actions.Add("文件夹提醒快照去掉旧包 " + string.Join("、", gone.Select(p => p.Name)));
    }

    private static PackList? ReadList(string file)
    {
        try
        {
            var json = JToken.Parse(File.ReadAllText(file, Encoding.UTF8).TrimStart('﻿')) as JObject;
            string key = ((string?)json?["pack"] ?? "").Trim();
            if (json == null || key.Length == 0) return null;
            var previous = (json["previousKeys"] as JArray)?.Values<string>().Select(k => (k ?? "").Trim()).Where(k => k.Length > 0 && !k.Equals(key, StringComparison.OrdinalIgnoreCase))
                .Distinct(Ci).ToList() ?? new List<string>();
            var groups = new HashSet<string>((json["groups"] as JArray)?.Values<string>().Select(g => (g ?? "").Trim()).Where(g => g.Length > 0) ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            return new PackList { Key = key, Path = file, Modified = File.GetLastWriteTimeUtc(file), Previous = previous, Groups = groups };
        }
        catch (Exception) { return null; }
    }

    private static GroupFile? ReadGroup(string file)
    {
        try { return JToken.Parse(File.ReadAllText(file, Encoding.UTF8).TrimStart('﻿')) is JObject json ? new GroupFile { Path = file, Json = json } : null; }
        catch (Exception) { return null; }
    }

    private static void Write(string file, string content)
    {
        string temporary = file + ".mce-tmp";
        File.WriteAllText(temporary, content, new UTF8Encoding(false));
        if (File.Exists(file)) File.Replace(temporary, file, null); else File.Move(temporary, file);
    }
}
