#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using BepInEx.Configuration;
using PEAKLib.ModConfig;
using PEAKLib.ModConfig.Components;

namespace ModConfigEnhance;

internal static class LinkageLanguage
{
    private sealed class Binding
    {
        internal ConfigEntryBase Selector = null!;
        internal Action<string>? Publish;
        internal string? Last;
    }
    private static readonly Dictionary<ConfigFile,Binding> Files = new();
    internal static int Revision { get; private set; }
    internal static void Register(ConfigFile file)
    {
        var selector = file.Select(pair => pair.Value).FirstOrDefault(entry =>
            entry.Description.Tags.Contains("PEAK.Language"));
        if (Files.TryGetValue(file, out var old))
        {
            if (ReferenceEquals(old.Selector, selector)) return;
            Files.Remove(file);
            Revision++;
            try { old.Publish?.Invoke(""); }
            catch (Exception ex) { Plugin.Log.LogWarning(ex.Message); }
        }
        if (selector != null)
            Files[file] = new Binding { Selector = selector,
                Publish = selector.Description.Tags.OfType<Action<string>>().FirstOrDefault() };
    }

    internal static void Tick()
    {
        foreach (var item in Files.Values)
        {
            string code = Code(item.Selector);
            if (item.Last == code) continue;
            item.Last = code;
            Revision++;
            try { item.Publish?.Invoke(code); }
            catch (Exception ex) { Plugin.Log.LogWarning("[PEAK.Language] " + ex.Message); }
        }
    }

    internal static void Release()
    {
        foreach (var item in Files.Values)
            try { item.Publish?.Invoke(""); } catch (Exception ex) { Plugin.Log.LogWarning(ex.Message); }
        Files.Clear();
    }

    internal static string Code(ConfigEntryBase entry)
    {
        if (Files.TryGetValue(entry.ConfigFile,out var item))
        {
            string? raw = item.Selector.BoxedValue?.ToString();
            if (raw is "English" or "en") return "en";
            if (raw is "中文" or "简体中文" or "zh-CN") return "zh-CN";
            if (raw is "繁體中文" or "zh-TW") return "zh-TW";
            if (raw == "Game")
                return LocalizedText.CURRENT_LANGUAGE switch
                {
                    LocalizedText.Language.SimplifiedChinese => "zh-CN",
                    LocalizedText.Language.TraditionalChinese => "zh-TW",
                    _ => "en"
                };
        }
        return Loc.UiLanguage switch { Loc.UiLang.ZhCn => "zh-CN", Loc.UiLang.ZhTw => "zh-TW", _ => "en" };
    }

    internal static string Words(ConfigEntryBase entry,string english,string chinese,string traditional) =>
        Code(entry) switch { "zh-CN"=>chinese,"zh-TW"=>traditional,_=>english };

    internal static string Text(ConfigEntryBase entry, string field, string original, object[]? tags = null)
    {
        if (Loc.ShowingOriginal) return original;
        tags ??= entry.Description.Tags;
        if (ManagerSettings.Owns(entry)) return ManagerSettings.Display(entry, field, original);
        if (field == "Section" && ManagerSettings.PagesEnabled && ManagerSettings.TaggedPage(tags) != null)
            field = "Page";
        string code = Code(entry);
        var display = LinkageText.Resolve(tags,field,original,code != "en");
        if (code == "zh-TW" && Files.ContainsKey(entry.ConfigFile))
            display = LinkageTraditional.Convert(display);
        return display;
    }
    internal static bool Adapted(ConfigEntryBase? entry) => entry != null && (ManagerSettings.Owns(entry) || Files.ContainsKey(entry.ConfigFile));
    internal static string Meta(ConfigEntryBase entry, string key)
    {
        if (Adapted(entry) && !Loc.ShowingOriginal)
            return key switch
            {
                "META_DEFAULT" => Words(entry,"Default","默认","預設"),
                "META_RANGE" => Words(entry,"Range","范围","範圍"),
                "META_OPTIONS" => Words(entry,"Options","选项","選項"),
                _ => Loc.Get(key)
            };
        return Loc.Get(key);
    }
    internal static string Name(ConfigEntryBase entry) => Text(entry,"Label",entry.Definition.Key);

    // Search keeps the original keys as aliases. Resolve display text at query time so
    // language changes and the original-text toggle can't leave stale results.
    internal static IEnumerable<string> SearchFields(ConfigEntryBase entry)
    {
        var tags = entry.Description.Tags;
        if (tags.Contains("Hidden")) yield break;
        if (!Adapted(entry) && !tags.Any(tag => tag is string s && (s == "PEAK.Bilingual" ||
            s.StartsWith("PEAK.Label=", StringComparison.Ordinal) || s.StartsWith("PEAK.Page=", StringComparison.Ordinal) ||
            s.StartsWith("MCE.Group=", StringComparison.Ordinal)))) yield break;
        yield return Name(entry);
        yield return Text(entry, "Description", entry.Description.Description ?? "");
        yield return Text(entry, "Section", ManagerSettings.Page(entry));
        if (ManagerSettings.InheritedGroup(entry) is string inherited)
            yield return Group(entry, tags, inherited);
        foreach (var tag in tags)
            if (tag is string group && group.StartsWith("MCE.Group=", StringComparison.Ordinal))
                yield return Group(entry, tags, group.Substring("MCE.Group=".Length));
    }

    internal static string Group(ConfigEntryBase entry, object[] tags,string name) =>
        Adapted(entry) ? Text(entry,"Group",name,tags) :
            Overview.OverviewLanguageBridge.Translate(Text(entry,"Group",name,tags));

    internal static string Title(IBepInExProperty property, string original)
    {
        var entry = property.ConfigBase;
        if (entry == null || Loc.ShowingOriginal) return original;
        var tags = entry.Description.Tags;
        return Text(entry,"Label",tags.Contains("PEAK.Bilingual") ? entry.Definition.Key : original);
    }

    internal static string Option(ConfigEntryBase? entry, string original)
    {
        if (entry == null || Loc.ShowingOriginal) return original;
        if (entry.Description.Tags.Contains("PEAK.Language"))
            return original switch
            {
                "Game" => Words(entry,"Follow game","跟随游戏","跟隨遊戲"),
                "Manager" => Words(entry,"Follow manager","跟随管理器","跟隨管理器"),
                "中文" => "简体中文", _ => original
            };
        if (entry.SettingType == typeof(bool))
        {
            if (original.Equals("On",StringComparison.OrdinalIgnoreCase) || original.Equals("True",StringComparison.OrdinalIgnoreCase))
                return Words(entry,"On","开","開");
            if (original.Equals("Off",StringComparison.OrdinalIgnoreCase) || original.Equals("False",StringComparison.OrdinalIgnoreCase))
                return Words(entry,"Off","关","關");
        }
        return Text(entry,"Option." + original,original);
    }

    internal static string Section(ModSettingsMenu menu,string original)
    {
        if (Loc.ShowingOriginal || menu.settings == null || menu.ModTabs?.selectedButton == null) return original;
        string category = menu.ModTabs.selectedButton.category;
        foreach (IBepInExProperty property in menu.settings)
        {
            if (property?.ConfigBase == null || ManagerSettings.Page(property.ConfigBase) != original ||
                property.GetCategory() != category) continue;
            return Loc.ForEntry(property.ConfigBase,original,Adapted(property.ConfigBase) ? Text(property.ConfigBase,"Section",original) : Loc.TranslateExternal(Text(property.ConfigBase,"Section",original)));
        }
        return Loc.TranslateExternal(original);
    }
}
