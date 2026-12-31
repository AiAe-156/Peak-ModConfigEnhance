#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Bootstrap;

namespace ModConfigEnhance;

internal static partial class Loc
{
    private static readonly Dictionary<ConfigFile,string> Owners = new();
    internal static string Owner(ConfigEntryBase entry)
    {
        if (Owners.TryGetValue(entry.ConfigFile,out var id)) return id;
        foreach (var plugin in Chainloader.PluginInfos.Values)
            if (plugin.Instance != null) Owners[plugin.Instance.Config] = plugin.Metadata.GUID;
        return Owners.TryGetValue(entry.ConfigFile,out id) ? id : "";
    }

    internal static string ScopedKey(string guid,string text) =>
        "@mod(" + guid + ") " + text.Replace("\r\n","\n").Replace('\r','\n').Trim();

    internal static string Specific(string guid,string text)
    {
        if (ShowingOriginal || string.IsNullOrEmpty(guid) || string.IsNullOrWhiteSpace(text)) return "";
        return SelectedLanguageGroup?.Entries.TryGetValue(ScopedKey(guid,text),out var v)==true ? v : "";
    }

    internal static string ForEntry(ConfigEntryBase? entry,string original,string? fallback=null)
    {
        if (entry==null||ShowingOriginal) return fallback ?? original;
        string value=Specific(Owner(entry),original);
        return value.Length!=0 ? value : fallback ?? TranslateExternal(original);
    }

    internal static bool Collides(string guid,string name) =>
        Chainloader.PluginInfos.Values.Any(p=>p.Metadata.GUID!=guid &&
            (p.Metadata.Name==name || Plugin.FixNaming(p.Metadata.Name)==name));

    internal static IEnumerable<string> NameKeys(string guid,string raw,string label)
    {
        bool scoped = Collides(guid,raw) || Collides(guid,label) ||
            new[]{raw,label}.Any(n=>SelectedLanguageGroup?.Entries.ContainsKey(ScopedKey(guid,n))==true);
        foreach (string name in new[]{raw,label}.Distinct(StringComparer.Ordinal))
            if (!string.IsNullOrWhiteSpace(name)) yield return scoped ? ScopedKey(guid,name) : name;
    }

    internal static IEnumerable<(string Raw,string Label)> NamePairs()
    {
        var names=Chainloader.PluginInfos.Values.Select(p=>(Guid:p.Metadata.GUID,Raw:p.Metadata.Name,
            Label:Plugin.FixNaming(p.Metadata.Name))).ToArray();
        foreach(var n in names)
        {
            if(n.Raw==n.Label)continue;
            yield return (ScopedKey(n.Guid,n.Raw),ScopedKey(n.Guid,n.Label));
            if(!names.Any(o=>o.Guid!=n.Guid && (o.Raw==n.Raw || o.Label==n.Raw || o.Raw==n.Label || o.Label==n.Label)))
                yield return (n.Raw,n.Label);
        }
    }

    internal static bool IsTranslationTemplate(string name)
    {
        string stem = System.IO.Path.GetFileNameWithoutExtension(name);
        return new[]{"待翻译_","未翻译_","待翻譯_","未翻譯_","ToTranslate_","Untranslated_","Translated_","当前译文_","目前譯文_"}
            .Any(prefix=>stem.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
    }
}
