#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;

namespace ModConfigEnhance;

internal static class ManagerSettings
{
    private sealed class Item
    {
        internal readonly string Page;
        internal readonly Func<string> Label;
        internal readonly Func<string> Description;
        internal readonly string[] Tags;

        internal Item(string page, Func<string> label, Func<string> description, string[] tags)
        {
            Page = page;
            Label = label;
            Description = description;
            Tags = tags;
        }
    }

    private static readonly Dictionary<(string Section, string Key), Item> Definitions = new();
    private static readonly Dictionary<ConfigEntryBase, Item> Registered = new();
    internal static bool PagesEnabled { get; set; }

    static ManagerSettings()
    {
        Define("1. Layout", "Tree sidebar", "Mod settings", "Tree", 20, "Layout", "",
            () => Loc.T("Tree sidebar", "树形侧栏", "樹狀側欄"),
            () => Loc.T("Browse mods and sections in the left sidebar. Turn this off and restart to restore the original layout.", "左侧按模组和分区浏览。关闭后收起相关选项，重启游戏后恢复原版布局。", "左側依模組與分區瀏覽。關閉後收起相關選項，重新啟動遊戲後恢復原版配置。"));
        Define("1. Layout", "Description panel", "Mod settings", "Info", 10, "", "Tree",
            () => Loc.T("Description panel", "配置说明面板", "設定說明面板"),
            () => Loc.T("Show the description, default and range on hover. Requires the tree sidebar and a restart.", "悬停时显示说明、默认值和范围。需要树形侧栏，重启游戏后生效。", "游標移入時顯示說明、預設值和範圍。需要樹狀側欄，重新啟動遊戲後生效。"));
        Define("1. Layout", "Colour theme", "Mod settings", "Theme", 10, "Layout", "",
            () => Loc.T("UI theme", "界面主题", "介面主題"),
            () => Loc.T("Purple at night uses TimeTheme to switch between day and night colors. The settings page updates immediately.", "夜间紫色根据 TimeTheme 的昼夜状态自动切换。设置页立即换色。", "夜間紫色依 TimeTheme 的日夜狀態自動切換。設定頁立即換色。"));
        Define("2. Localization", "UI localization", "Mod settings", "Localize", 30, "Language and translation", "",
            () => Loc.T("UI localization", "界面本地化", "介面在地化"),
            () => Loc.T("Translate ModConfig and manager controls. Restart the game to apply.", "为模组设置和管理器界面启用翻译。重启游戏后生效。", "為模組設定和管理器介面啟用翻譯。重新啟動遊戲後生效。"));
        Define("2. Localization", "Hide localization buttons", "Mod settings", "HideTools", 20, "", "Tree",
            () => Loc.T("Hide translation tool buttons", "隐藏翻译工具按钮", "隱藏翻譯工具按鈕"),
            () => Loc.T("Hide export and translation tools immediately. Language selection and refresh stay visible.", "隐藏导出和翻译工具，保留语言选择与刷新按钮。立即生效。", "隱藏匯出和翻譯工具，保留語言選擇與重新整理按鈕。立即生效。"));
        Define("4. Diagnostics", "Double-tap to open logs", "Mod settings", "Logs", 40, "Log window", "",
            () => Loc.T("Double-tap to open logs", "双击快捷键打开日志", "雙擊快捷鍵開啟日誌"),
            () => Loc.T("Double-tap the key to toggle the log window. Ignored while typing.", "快速按两次指定按键打开或关闭日志窗口。输入文字时不会触发。", "快速按兩次指定按鍵開啟或關閉日誌視窗。輸入文字時不會觸發。"));
        Define("4. Diagnostics", "Log window key", "Mod settings", "LogKey", 10, "", "Logs",
            () => Loc.T("Log hotkey", "日志快捷键", "日誌快捷鍵"),
            () => Loc.T("Choose the key to press twice to toggle the log window.", "选择要连续按两次的按键。", "選擇要連按兩次的按鍵。"));
        Define("4. Diagnostics", "Double-tap interval", "Mod settings", "Interval", 20, "", "Logs",
            () => Loc.T("Double-tap interval", "双击间隔", "雙擊間隔"),
            () => Loc.T("Maximum time between the two presses, in seconds.", "两次按键之间允许的最长时间，单位为秒。", "兩次按鍵之間允許的最長時間，單位為秒。"));
    }

    private static void Define(string section, string key, string page, string id, int order, string group,
        string parent, Func<string> label, Func<string> description)
    {
        var tags = new List<string> { "MCE.Id=" + id, "MCE.Order=" + order.ToString(CultureInfo.InvariantCulture) };
        if (group.Length != 0)
        {
            tags.Add("MCE.Group=" + group);
            if (group == "Layout") tags.Add("MCE.Collapsible=true");
        }
        if (parent.Length != 0)
        {
            tags.Add("MCE.Parent=" + parent);
            tags.Add("MCE.ShowIf=" + parent);
        }
        if (id == "Profile") tags.Add("MCE.Advanced=true");
        Definitions.Add((section, key), new Item(page, label, description, tags.ToArray()));
    }

    internal static ConfigEntry<T> BindManager<T>(this ConfigFile file, string section, string key, T value, string description)
        => file.BindManager(section, key, value, new ConfigDescription(description));

    internal static ConfigEntry<T> BindManager<T>(this ConfigFile file, string section, string key, T value, ConfigDescription description)
    {
        if (!Definitions.TryGetValue((section, key), out var item))
            return file.Bind(section, key, value, description);
        var entry = file.Bind(section, key, value, new ConfigDescription(description.Description,
            description.AcceptableValues, description.Tags.Concat(item.Tags).ToArray()));
        Registered[entry] = item;
        return entry;
    }

    internal static bool Owns(ConfigEntryBase entry) => Registered.ContainsKey(entry);

    // Ungrouped children inherit their parent's group in the rendered layout.
    internal static string? InheritedGroup(ConfigEntryBase entry)
    {
        if (!Registered.TryGetValue(entry, out var item)) return null;
        string? parent = item.Tags.FirstOrDefault(tag => tag.StartsWith("MCE.Parent=", StringComparison.Ordinal));
        if (parent == null || item.Tags.Any(tag => tag.StartsWith("MCE.Group=", StringComparison.Ordinal))) return null;
        string id = "MCE.Id=" + parent.Substring("MCE.Parent=".Length);
        foreach (var pair in Registered)
            if (pair.Key.ConfigFile == entry.ConfigFile && Page(pair.Key) == Page(entry) && pair.Value.Tags.Contains(id))
                return pair.Value.Tags.FirstOrDefault(tag => tag.StartsWith("MCE.Group=", StringComparison.Ordinal))?.Substring("MCE.Group=".Length);
        return null;
    }

    internal static string Page(ConfigEntryBase entry)
    {
        if (!PagesEnabled) return entry.Definition.Section;
        if (Registered.TryGetValue(entry, out var item)) return item.Page;
        return TaggedPage(entry.Description.Tags) ?? entry.Definition.Section;
    }

    internal static string? TaggedPage(object[] tags)
    {
        const string prefix = "PEAK.Page=";
        string? page = null;
        foreach (var tag in tags)
        {
            if (tag is not string text || !text.StartsWith(prefix, StringComparison.Ordinal)) continue;
            int split = text.IndexOf('|', prefix.Length);
            if (page != null || split <= prefix.Length || split == text.Length - 1 ||
                text.IndexOf('|', split + 1) >= 0 || text.Contains('\n') || text.Contains('\r')) return null;
            if (string.IsNullOrWhiteSpace(text.Substring(prefix.Length, split - prefix.Length))) return null;
            page = text.Substring(split + 1).Trim();
            if (page.Length == 0) return null;
        }
        return page;
    }

    internal static string Display(ConfigEntryBase entry, string field, string original)
    {
        if (!Registered.TryGetValue(entry, out var item)) return original;
        if (field == "Label") return item.Label();
        if (field == "Description") return item.Description();
        if (field.StartsWith("Option.", StringComparison.Ordinal))
        {
            if (entry.SettingType == typeof(bool))
            {
                if (original.Equals("On", StringComparison.OrdinalIgnoreCase) || original.Equals("True", StringComparison.OrdinalIgnoreCase))
                    return Loc.T("On", "开", "開");
                if (original.Equals("Off", StringComparison.OrdinalIgnoreCase) || original.Equals("False", StringComparison.OrdinalIgnoreCase))
                    return Loc.T("Off", "关", "關");
            }
            if (entry.SettingType.IsEnum)
                return original.Replace(" ", "").ToLowerInvariant() switch
                {
                    "followmouse" => Loc.T("Follow mouse", "跟随鼠标", "跟隨滑鼠"),
                    "fixed" => Loc.T("Fixed", "固定位置", "固定位置"),
                    "blue" => Loc.T("Blue", "蓝色", "藍色"),
                    "purple" => Loc.T("Purple", "紫色", "紫色"),
                    "purpleatnight" => Loc.T("Purple at night", "夜间紫色", "夜間紫色"),
                    _ => Loc.TranslateExternal(original)
                };
            return original;
        }
        if (field is not ("Group" or "Section")) return original;
        return original switch
        {
            "Mod settings" => Loc.T("Mod settings", "模组设置", "模組設定"),
            "Layout" => Loc.T("Layout", "界面布局", "介面配置"),
            "Language and translation" => Loc.T("Language and translation", "语言与翻译", "語言與翻譯"),
            "Log window" => Loc.T("Log window", "日志窗口", "日誌視窗"),
            _ => Loc.TranslateExternal(original)
        };
    }
}
