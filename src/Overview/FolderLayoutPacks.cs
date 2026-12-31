#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace ModConfigEnhance.Overview;

/// <summary>
/// 1.1.1.a（2026-11-25，用户定）：文件夹变动提醒对整合包「整合包用户（包括本地的）不跳，单独订阅 / 安装的模组跳」。
/// 1) 商店管理器（r2modman 已用夹具核实；Gale 未核实）安装整合包时会多套一层 <c>plugins/&lt;作者&gt;-&lt;包键&gt;/</c>：
///    这层视为透明，去掉后布局与手动包原样安装相同。
/// 2) 某个整合包是第一次见到、或比上次快照时更新过（<c>_pack-&lt;包键&gt;.json</c> 的大小 / 修改时间 / 内容变了）时，
///    属于该包的模组（包分组文件里列出的 GUID，或装在该包那层文件夹里的模组）的变动不提醒，直接记进快照；
///    其余模组（玩家另外装的）照常提醒。包没更新时，玩家自己搬动包里的模组照常提醒。
/// 纯逻辑：只读 groups 目录里的小 json，不引用 Unity / BepInEx（夹具直接链接本文件与 <see cref="FolderLayoutWatch"/>）。
/// </summary>
internal static class FolderLayoutPacks
{
    private static readonly StringComparer Ci = StringComparer.OrdinalIgnoreCase;
    // 与 GroupFileStore.Folder / PackListPrefix 相同；这里不引用它，夹具少链接一串模型文件。
    private const string GroupsFolder = "groups", PackListPrefix = "_pack-";

    internal sealed class Pack
    {
        public string Key = "";
        /// <summary>_pack 清单的「大小:修改时间:内容哈希」。整合包每次导出 / 重装都会重写这个文件。</summary>
        public string Stamp = "";
        /// <summary>该包分组文件里列出的模组 GUID。</summary>
        public HashSet<string> Members = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>读 <paramref name="configRoot"/>\groups 下的包清单与包分组文件。读不到的文件跳过。</summary>
    internal static List<Pack> Read(string configRoot)
    {
        var packs = new Dictionary<string, Pack>(Ci);
        string directory = Path.Combine(configRoot, GroupsFolder);
        string[] files;
        try { if (!Directory.Exists(directory)) return new List<Pack>(); files = Directory.GetFiles(directory, "*.json"); }
        catch (Exception) { return new List<Pack>(); }
        foreach (string file in files.Where(f => Path.GetFileName(f).StartsWith(PackListPrefix, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, Ci))
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(file);
                string key = ((string?)Parse(bytes)?["pack"] ?? "").Trim();
                if (key.Length == 0) continue;
                packs[key] = new Pack { Key = key, Stamp = StampOf(bytes, File.GetLastWriteTimeUtc(file)) };
            }
            catch (Exception) { }
        }
        if (packs.Count == 0) return new List<Pack>();
        foreach (string file in files.Where(f => !Path.GetFileName(f).StartsWith("_", StringComparison.Ordinal)))
        {
            try
            {
                var json = Parse(File.ReadAllBytes(file));
                if (json == null || !packs.TryGetValue(((string?)json["pack"] ?? "").Trim(), out var owner)) continue;
                if (json["mods"] is JArray mods)
                    foreach (var member in mods.OfType<JObject>())
                    {
                        string id = ((string?)member["id"] ?? "").Trim();
                        if (id.Length > 0) owner.Members.Add(id);
                    }
            }
            catch (Exception) { }
        }
        return packs.Values.OrderBy(p => p.Key, StringComparer.Ordinal).ToList();
    }

    private static JObject? Parse(byte[] bytes) => JToken.Parse(Encoding.UTF8.GetString(bytes).TrimStart('﻿')) as JObject;

    internal static string StampOf(byte[] bytes, DateTime modifiedUtc)
    {
        uint hash = 2166136261; foreach (byte b in bytes) hash = (hash ^ b) * 16777619;
        return bytes.Length + ":" + modifiedUtc.Ticks + ":" + hash.ToString("x8");
    }

    internal static Dictionary<string, string> Stamps(IEnumerable<Pack> packs) => packs.ToDictionary(p => p.Key, p => p.Stamp, Ci);

    /// <summary>顶层文件夹是不是某个包的商店安装层：名字等于包键，或以 <c>-&lt;包键&gt;</c> 结尾。</summary>
    internal static string? LayerKey(string topFolder, IEnumerable<Pack> packs)
        => packs.FirstOrDefault(p => topFolder.Equals(p.Key, StringComparison.OrdinalIgnoreCase) || topFolder.EndsWith("-" + p.Key, StringComparison.OrdinalIgnoreCase))?.Key;

    /// <summary>去掉包的商店安装层（plugins/作者-包键/分类/模组 → plugins/分类/模组）。装在层里的模组的 GUID 记进 <paramref name="packOf"/>。
    /// 包根本身（层文件夹里只有包的 manifest）本来就算「直接放在 plugins」，不比对，这里直接去掉。</summary>
    internal static List<FolderLayoutWatch.Row> Unwrap(IEnumerable<FolderLayoutWatch.Row> rows, IReadOnlyList<Pack> packs, IDictionary<string, string> packOf)
    {
        var result = new List<FolderLayoutWatch.Row>();
        foreach (var row in rows)
        {
            if (row == null) continue;
            if (packs.Count == 0) { result.Add(row); continue; }
            var parts = FolderLayoutWatch.Normalize(row.PackageRoot).Split('/');
            string? key = parts.Length >= 2 && parts[0].Equals(FolderLayoutWatch.Root, StringComparison.OrdinalIgnoreCase) ? LayerKey(parts[1], packs) : null;
            if (key == null) { result.Add(row); continue; }
            foreach (string guid in row.Guids.Where(g => !string.IsNullOrWhiteSpace(g))) packOf[guid.Trim()] = key;
            if (parts.Length == 2) continue;
            result.Add(new FolderLayoutWatch.Row
            {
                PackageRoot = parts[0] + "/" + string.Join("/", parts.Skip(2)), Guids = row.Guids, Name = row.Name, GroupId = row.GroupId
            });
        }
        return result;
    }

    /// <summary>第一次见到或比上次快照更新过的包。<paramref name="seen"/> null = 没有记过包（首次检查，或旧版快照）。</summary>
    internal static HashSet<string> Updated(IReadOnlyList<Pack> packs, IDictionary<string, string>? seen)
        => new(packs.Where(p => seen == null || !seen.TryGetValue(p.Key, out var stamp) || stamp != p.Stamp).Select(p => p.Key), Ci);

    /// <summary>去掉属于 <paramref name="updated"/> 这些包的模组的变动。新建文件夹一项里包的模组去掉、只剩玩家自己的模组
    /// （子文件夹也只留装着这些模组的）；改名一项只有全是包的模组时才去掉。</summary>
    internal static List<FolderLayoutWatch.Change> Quiet(List<FolderLayoutWatch.Change> changes, IReadOnlyList<Pack> packs, ISet<string> updated, IDictionary<string, string> packOf)
    {
        var silent = new HashSet<string>(Ci);
        foreach (var pack in packs.Where(p => updated.Contains(p.Key))) silent.UnionWith(pack.Members);
        foreach (var pair in packOf) if (updated.Contains(pair.Value)) silent.Add(pair.Key);
        if (silent.Count == 0) return changes;
        bool Silent(FolderLayoutWatch.Package p) => p.Guids.Any(silent.Contains);
        var result = new List<FolderLayoutWatch.Change>();
        foreach (var change in changes)
        {
            var keep = change.Packages.Where(p => !Silent(p)).ToList();
            if (keep.Count == 0) continue;
            if (change.Kind == FolderLayoutWatch.Kind.NewFolder && keep.Count < change.Packages.Count)
            {
                change.Packages = keep;
                change.Folders = change.Folders.Where(f => keep.Any(p => Within(p.Container, f))).ToList();
                change.Signature = "new|" + change.Folder + "|" + string.Join(",", keep.Select(m => m.Key));
            }
            result.Add(change);
        }
        return result;
    }

    private static bool Within(string path, string parent)
        => path.Equals(parent, StringComparison.OrdinalIgnoreCase) || path.StartsWith(parent + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>整条检查（概览页与夹具共用）：去掉商店安装层 → 建布局 → 比对 → 去掉新到 / 更新过的整合包自己的变动。</summary>
    internal static List<FolderLayoutWatch.Change> Detect(IEnumerable<FolderLayoutWatch.Row> rows, FolderLayoutWatch.Snapshot? previous, IDictionary<string, string>? seenStamps,
        IReadOnlyList<OverviewGroup> groups, IReadOnlyList<Pack> packs, out FolderLayoutWatch.Layout layout)
    {
        var packOf = new Dictionary<string, string>(Ci);
        layout = FolderLayoutWatch.Build(Unwrap(rows, packs, packOf));
        var changes = FolderLayoutWatch.Detect(layout, previous, groups);
        if (packs.Count == 0 || changes.Count == 0) return changes;
        var updated = Updated(packs, seenStamps);
        return updated.Count == 0 ? changes : Quiet(changes, packs, updated, packOf);
    }
}
