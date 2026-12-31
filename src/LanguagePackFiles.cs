#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace ModConfigEnhance;

/// <summary>
/// 1.1.1.a（2026-11-25，M3，用户定）：整合包带的语言文件 <c>&lt;语言&gt;_&lt;包键&gt;.txt</c> 是包的文件，
/// 包更新时会被整个覆盖。玩家在 MCE 里改的名称 / 译文一律只写进玩家自己的文件（同组的基础文件或玩家自建的分包），
/// 绝不写进包文件；合并时先铺包文件，再铺玩家的文件，所以玩家的改动优先于包。
/// 包键取自 <c>groups\_pack-&lt;包键&gt;.json</c> 的 <c>pack</c> 字段（读不到时用文件名）。
/// 纯逻辑，不引用 Unity / BepInEx（夹具 验证/包语言文件_20261125/ 直接链接本文件）。
/// </summary>
internal static class LanguagePackFiles
{
    private const string GroupsFolder = "groups", PackListPrefix = "_pack-"; // 与 Overview.GroupFileStore 相同

    /// <summary><paramref name="configRoot"/>（config\ModConfigEnhance）下已装整合包的包键。</summary>
    internal static HashSet<string> PackKeys(string configRoot)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string directory = Path.Combine(configRoot, GroupsFolder);
        try
        {
            if (!Directory.Exists(directory)) return keys;
            foreach (string file in Directory.GetFiles(directory, PackListPrefix + "*.json"))
            {
                string key = "";
                try { key = ((string?)(JToken.Parse(File.ReadAllText(file, Encoding.UTF8).TrimStart('﻿')) as JObject)?["pack"] ?? "").Trim(); }
                catch (Exception) { }
                if (key.Length == 0) key = Path.GetFileNameWithoutExtension(file).Substring(PackListPrefix.Length).Trim();
                if (key.Length > 0) keys.Add(key);
            }
        }
        catch (Exception) { }
        return keys;
    }

    /// <summary>文件名是 <c>&lt;组名&gt;_&lt;包键&gt;.txt</c>（第一个 _ 之后整段等于某个包键，或等于 IGMM 写文件名时用的 <see cref="SafeName"/>）。</summary>
    internal static bool IsPackFile(string path, ICollection<string> packKeys)
    {
        if (packKeys.Count == 0) return false;
        string? suffix = Suffix(path);
        return suffix != null && (packKeys.Contains(suffix) || packKeys.Any(k => SafeName(k).Equals(suffix, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>文件名（不含扩展名）第一个 _ 之后的部分；没有就是 null。</summary>
    internal static string? Suffix(string path)
    {
        string stem = Path.GetFileNameWithoutExtension(path);
        int separator = stem.IndexOf('_');
        return separator > 0 && separator < stem.Length - 1 ? stem.Substring(separator + 1) : null;
    }

    /// <summary>IGMM 导出时把包键放进文件名的写法（<c>MceGroupFiles.SafeName</c>，与 GroupFileStore.FileName 同一算法，不含扩展名）。</summary>
    internal static string SafeName(string value)
    {
        var clean = new StringBuilder(value.Length);
        foreach (char c in value) clean.Append(c < 128 && (char.IsLetterOrDigit(c) || c == '-' || c == '_') ? c : '_');
        string name = clean.ToString().TrimStart('_');
        if (name.Length > 48) name = name.Substring(0, 48);
        if (name != value || name.Length == 0)
        {
            uint hash = 2166136261; foreach (char c in value) hash = (hash ^ c) * 16777619;
            name = (name.Length == 0 ? "group" : name) + "-" + hash.ToString("x8");
        }
        return name;
    }

    /// <summary>合并顺序：包文件在前，玩家的文件在后（后铺的覆盖前面的）；各自保持原来的先后。</summary>
    internal static List<string> MergeOrder(IEnumerable<string> paths, ICollection<string> packKeys)
        => paths.Select((path, index) => (path, index)).OrderBy(p => IsPackFile(p.path, packKeys) ? 0 : 1).ThenBy(p => p.index).Select(p => p.path).ToList();

    /// <summary>玩家改动可以写的文件：去掉包文件，<paramref name="defaultPath"/>（玩家的基础文件）放最后，键哪里都没有时追加到它。</summary>
    internal static List<string> EditTargets(IEnumerable<string> personalPaths, string defaultPath, ICollection<string> packKeys)
        => personalPaths.Where(p => !IsPackFile(p, packKeys) && !string.Equals(Path.GetFullPath(p), Path.GetFullPath(defaultPath), StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).Concat(new[] { defaultPath }).ToList();
}
