#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using PEAKLib.UI;
using PEAKLib.UI.Elements;
using TMPro;
using UnityEngine;

namespace ModConfigEnhance;

/// <summary>
/// 模组设置页左栏工具行上的两个按钮（2.16.0 起从「搜索」标签右侧挪到列表上方）：
///   · 导出翻译：把 ModConfig 会显示出来的全部文本 —— 模组名、分区名、选项名、选项说明、下拉框选项 ——
///     按模组分块写成 XUnity AutoTranslator 词典格式（<c>原文=</c>，等号右边留给译文）；
///   · 查漏翻：按当前语言组判断（整句译文与 r: 正则规则都算已翻），只导出还没有译文的原文。
/// 工具行第三格「仅导出已选」勾上时，只导出左栏导出列勾选的模组（默认全勾，去勾的记在 cfg 里）。
/// 导出文件放在 BepInEx\config\ModConfigEnhance\export\，翻好后改名扔进 Translation\<语言>\Text\ 即生效。
///
/// 枚举规则照抄 ModConfig 1.8.1 的 ProcessModEntries / GetModConfigEntries：同样跳过带 Hidden 标签的项、
/// 同样只收它支持的类型、模组名同样过一遍它的 FixNaming，保证导出的原文与屏幕上显示的逐字一致。
/// KeyCode 型选项的「可选」不导出：那是一百多个键名，屏幕上显示的是按键图标，不是文字。
/// </summary>
internal static class ModConfigTranslationExport
{
    private static readonly Color ExportColor = new Color(0.185f, 0.394f, 0.6226f);
    private static readonly Color CheckColor = new Color(0.4006706f, 0.6039216f, 0.1411764f);
    private static readonly Color XUnityColor = new Color(0.3918986f, 0.1843137f, 0.6235294f);
    private static readonly Color FolderColor = new Color(0.55f, 0.36f, 0.16f);

    /// <summary>工具行文字统一 13 号（与表头「导出 / 置顶」同号）。</summary>
    internal const float ToolbarFontSize = 13f;

    /// <summary>选项清单超过这个条数就不导出（按键名清单之类）。</summary>
    private const int MaxChoices = 40;


    internal static string ExportDirectory => Loc.ExportDirectory;


    /// <summary>
    /// 工具行里的一格按钮（左上锚、左上轴）。按钮模板高 67 左右，压到工具行高度后两条虚线要按比例缩回去。
    /// </summary>
    internal static PeakMenuButton MakeToolbarButton(RectTransform page, string name, bool untranslatedOnly, float left, float top, float width, float height)
    {
        Color color = untranslatedOnly ? CheckColor : ExportColor;
        PeakMenuButton button = MakeButton(page, name, untranslatedOnly ? "BTN_UNTRANSLATED" : "BTN_EXPORT", color, left, top, width, height, () => Run(untranslatedOnly));
        button.gameObject.AddComponent<ModConfigSidebarWidgets.TipTarget>().Key = untranslatedOnly ? "TIP_UNTRANSLATED_V2" : "TIP_EXPORT";
        return button;
    }

    /// <summary>
    /// 第二行：「显示原文 / 显示译文」把本模组负责显示的模组文字在原文与译文之间切换（导出前看一眼原文、或对照译文效果）；
    /// 「重载翻译」把磁盘上的语言文件重新读一遍；「打开目录」。翻译由本模组自己完成，不依赖 XUnity。
    /// </summary>
    internal static void MakeXUnityButtons(RectTransform page, float left, float top, float width, float height, float gap)
    {
        float third = (width - gap * 2f) / 3f;
        PeakMenuButton toggle = MakeButton(page, "MCE_XUnityToggle", ToggleKey(), XUnityColor, left, top, third, height, null);
        toggle.OnClick(() =>
        {
            Loc.ToggleOriginal();
            toggle.SetLocalizationIndex(Loc.Index(ToggleKey()));
            Notify(Loc.Get(Loc.ShowingOriginal ? "NOTICE_SHOWING_ORIGINAL_V2" : "NOTICE_SHOWING_TRANSLATED"));
        });
        toggle.gameObject.AddComponent<XUnityToggleLabel>().Button = toggle;
        toggle.gameObject.AddComponent<ModConfigSidebarWidgets.TipTarget>().Key = "TIP_TOGGLE_ORIG_V2";

        // 重载 = 把磁盘上的语言文件重新读一遍：界面词条重新应用，模组文字按新内容重画。
        // 这样用户改 language\zh-cn.txt 也能立刻见效，不必重新选一次语言。
        PeakMenuButton reload = MakeButton(page, "MCE_XUnityReload", "BTN_RELOAD", XUnityColor, left + third + gap, top, third, height, () =>
        {
            Loc.ApplyResult result = Loc.Apply(Plugin.LanguageFile.Value, notify: false, refresh: true);
            string message = result.Success ? Loc.Get("NOTICE_RELOADED_V2") + "\n" + result.Message : result.Message;
            Notify(message, result.Warning);
        });
        reload.gameObject.AddComponent<ModConfigSidebarWidgets.TipTarget>().Key = "TIP_RELOAD_V2";

        PeakMenuButton openDir = MakeButton(page, "MCE_OpenFolder", "BTN_OPEN_FOLDER", FolderColor, left + (third + gap) * 2f, top, third, height, OpenRootFolder);
        openDir.gameObject.AddComponent<ModConfigSidebarWidgets.TipTarget>().Key = "TIP_OPEN_DIR";
    }

    /// <summary>打开 config\ModConfigEnhance\（language 与 export 都在里面）。</summary>
    private static void OpenRootFolder()
    {
        try
        {
            Directory.CreateDirectory(Loc.LanguageDirectory);
            Directory.CreateDirectory(Loc.ExportDirectory);
            Application.OpenURL("file:///" + Loc.RootDirectory.Replace('\\', '/'));
        }
        catch (Exception ex)
        {
            Notify(Loc.Format("NOTICE_OPEN_FOLDER_FAILED", ex.Message), warning: true);
        }
    }

    private static string ToggleKey()
    {
        return Loc.ShowingOriginal ? "BTN_SHOW_TRANSLATED" : "BTN_SHOW_ORIGINAL";
    }

    /// <summary>页面重新打开时按当前「显示原文」状态刷一次按钮文字。</summary>
    private sealed class XUnityToggleLabel : MonoBehaviour
    {
        internal PeakMenuButton? Button;

        private void OnEnable()
        {
            if (Button != null)
            {
                Button.SetLocalizationIndex(Loc.Index(ToggleKey()));
            }
        }
    }

    /// <summary><paramref name="termKey"/> 是 Loc 词条键：按钮文字挂 LocalizedText，切语言即时跟着变。</summary>
    internal static PeakMenuButton MakeButton(RectTransform page, string name, string termKey, Color color, float left, float top, float width, float height, Action? onClick)
    {
        Loc.EnsureRegistered();
        PeakMenuButton button = MenuAPI.CreateMenuButton(name).ParentTo(page);
        button.SetAnchorMin(new Vector2(0f, 1f))
            .SetAnchorMax(new Vector2(0f, 1f))
            .SetPivot(new Vector2(0f, 1f))
            .SetSize(new Vector2(width, height))
            .SetPosition(new Vector2(left, -top))
            .SetLocalizationIndex(Loc.Index(termKey))
            .SetColor(color); // 虚线色由 PEAKLib 按底色自动取深一档，与「返回」按钮同一套规则
        if (onClick != null)
        {
            button.OnClick(() => onClick());
        }

        ModConfigSidebarWidgets.FitBorders(button);
        button.gameObject.AddComponent<ModConfigSidebarWidgets.ThemeAsOption>();
        button.gameObject.AddComponent<GamepadSupport.FocusHighlight>(); // 手柄焦点框
        button.Text.rectTransform.offsetMin = new Vector2(4f, 4f);
        button.Text.rectTransform.offsetMax = new Vector2(-4f, -4f);
        button.Text.enableAutoSizing = false;
        button.Text.fontSize = ToolbarFontSize;
        button.Text.textWrappingMode = TextWrappingModes.NoWrap;
        button.Text.overflowMode = TextOverflowModes.Overflow;
        ModConfigSidebarWidgets.FitCaption(button.Text); // 1.0.4：放不下时缩字，不出框
        return button;
    }

    // ── 执行 ────────────────────────────────────────────────────────

    internal static void Run(bool untranslatedOnly)
    {
        try
        {
            List<ModTexts> mods = Collect();
            var shared=new HashSet<string>(mods.Where(m=>m.Guid!="package").SelectMany(m=>
                m.Sections.SelectMany(sec=>sec.Texts.Prepend(sec.Section)).Concat(new[]{m.Name,m.RawName,m.Description})
                .Select(x=>x.Trim()).Distinct(StringComparer.Ordinal))
                .GroupBy(t=>t,StringComparer.Ordinal).Where(g=>g.Count()>1).Select(g=>g.Key),StringComparer.Ordinal);
            foreach(var mod in mods)mod.Shared=shared;
            if (ModConfigSidebarWidgets.ExportSelectedOnly)
            {
                // 本模组自己的选项永远在（导出文件同时是本模组的语言文件）
                mods.RemoveAll(mod => mod.Guid != Plugin.PluginGuid && !ModConfigSidebarWidgets.ShouldExport(mod.Name));
            }

            // 当前语言组里有整句译文、或被 r: 正则规则命中的都算已翻（同码变体组各算各的，别组的译文不认）。
            Func<string, bool> isTranslated = untranslatedOnly ? text => Loc.HasTranslation(text) || Loc.HasBuiltInConfigText(text) : _ => false;
            bool liveQuery = untranslatedOnly;

            string file = Write(mods, untranslatedOnly, isTranslated, liveQuery, out int written, out int skipped, out int noNeed, out ExportCounts counts);
            string summary = untranslatedOnly
                ? Loc.Format("NOTICE_UNTRANSLATED", written, skipped, noNeed)
                : Loc.Format("NOTICE_EXPORTED", written);
            if (ModConfigSidebarWidgets.ExportSelectedOnly)
            {
                summary += Loc.Format("NOTICE_SELECTED_MODS", mods.Count);
            }

            // 2026-11-23（用户要求）：说明这些条目来自多少个模组、各占多少。
            summary += "\n" + counts.Describe(mods.Count);
            Notify(summary + "\n" + file);
            Plugin.Log.LogInfo($"[翻译导出] {summary.Replace("\n", " ")} → {file}");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[翻译导出] 失败: {ex}");
            Notify(Loc.Get("NOTICE_EXPORT_FAILED"), warning: true);
        }
    }

    internal static void Notify(string text, bool warning = false)
    {
        ModConfigDescriptionPanel.Current?.ShowNotice(text, warning);
    }

    // ── 收集 ────────────────────────────────────────────────────────

    private sealed class ModTexts
    {
        internal List<(string Section,string Key,string DescriptionKey)> Hotkeys=new();
        internal string RawName = "";
        internal HashSet<string> Shared=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,string> Context=new(StringComparer.Ordinal);
        internal string Name = "";
        internal string Guid = "";
        internal string Version = "";
        internal string Description = "";
        /// <summary>分区 → 该分区的原文（选项名、说明、下拉选项），顺序保留。</summary>
        internal List<(string Section, List<string> Texts)> Sections = new List<(string, List<string>)>();
    }

    private static List<ModTexts> Collect()
    {
        List<ModTexts> result = new List<ModTexts>();
        List<PluginInfo> plugins = new List<PluginInfo>(Chainloader.PluginInfos.Values);
        plugins.Sort((a, b) => string.CompareOrdinal(a.Metadata.Name, b.Metadata.Name));

        foreach (PluginInfo plugin in plugins)
        {
            if (plugin.Instance == null)
            {
                continue;
            }

            ModTexts mod = new ModTexts
            {
                RawName = plugin.Metadata.Name, Name = FixNaming(plugin.Metadata.Name),
                Guid = plugin.Metadata.GUID,
                Version = plugin.Metadata.Version.ToString(),
            };

            foreach (KeyValuePair<ConfigDefinition, ConfigEntryBase> pair in plugin.Instance.Config)
            {
                ConfigEntryBase entry = pair.Value;
                object[]? tags = entry.Description?.Tags;
                if (tags != null && Array.IndexOf(tags, "Hidden") >= 0)
                {
                    continue;
                }

                if(Overview.OverviewHotkeyAdapter.Create(entry)!=null)mod.Hotkeys.Add((entry.Definition.Section,entry.Definition.Key,Loc.HotkeyDescriptionKey(mod.Guid,entry.Definition.Section,entry.Definition.Key)));
                if (!IsSupported(entry))
                {
                    continue;
                }

                List<string> texts = SectionTexts(mod, entry.Definition.Section);
                texts.Add(entry.Definition.Key);
                string description = entry.Description?.Description?.Replace("\r\n","\n").Replace('\r','\n').Trim() ?? "";
                string label=entry.Definition.Key;
                mod.Context[label]="Setting · "+label;
                if(description.Length>0)mod.Context[description]="Description · "+label;
                if (description.Length > 0)
                {
                    texts.Add(description);
                }

                foreach (string choice in Choices(entry))
                {
                    texts.Add(choice); mod.Context[choice]="Option · "+label;
                }
            }

            // 2026-11-23：没有配置项的模组也要导出介绍，否则模组列表的介绍永远进不了漏翻清单。
            mod.Description = ModConfigDescriptionPanel.Panel.ReadModDescription(plugin.Location, showFallback: false);
            if (mod.RawName.Length>0 || mod.Sections.Count > 0 || mod.Description.Length > 0)
            {
                result.Add(mod);
            }
        }

        // 未加载（停用）或说明文件被改名为 manifest.json.old 的包：模组列表照样显示它们的介绍，这里按说明文件补齐。
        try
        {
            var known = new HashSet<string>(result.Select(m => m.Description), StringComparer.Ordinal);
            foreach (string manifest in Directory.EnumerateFiles(Paths.PluginPath, "manifest.json*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase) || f.EndsWith("manifest.json.old", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var data = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(manifest, Encoding.UTF8));
                    string text = ((string?)data["description"] ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
                    if (text.Length == 0 || !known.Add(text)) continue;
                    result.Add(new ModTexts { Name = (string?)data["name"] ?? "", Guid = "package", Version = (string?)data["version_number"] ?? "", Description = text });
                }
                catch (Exception) { }
            }
        }
        catch (Exception ex) { Plugin.Log.LogWarning("[翻译导出] 扫描包说明文件失败: " + ex.Message); }

        return result;
    }

    private static List<string> SectionTexts(ModTexts mod, string section)
    {
        foreach ((string Section, List<string> Texts) item in mod.Sections)
        {
            if (item.Section == section)
            {
                return item.Texts;
            }
        }

        List<string> texts = new List<string>();
        mod.Sections.Add((section, texts));
        return texts;
    }

    /// <summary>与 ModConfig.ProcessModEntries 的分支一致：其余类型它会记 Missing SettingType 且不显示。</summary>
    private static bool IsSupported(ConfigEntryBase entry)
    {
        Type type = entry.SettingType;
        return type == typeof(bool) || type == typeof(float) || type == typeof(double) || type == typeof(int) ||
               type == typeof(string) || type == typeof(KeyCode) || type.IsEnum;
    }

    /// <summary>下拉框里显示的选项文字：枚举名，或字符串型的 AcceptableValueList。KeyCode 走按键控件，不是下拉框。</summary>
    private static IEnumerable<string> Choices(ConfigEntryBase entry)
    {
        if (entry.SettingType == typeof(KeyCode))
        {
            return Array.Empty<string>();
        }

        if (entry.SettingType.IsEnum)
        {
            // InputSystem 的 Key / GamepadButton 之类枚举（peakReconnect 用它存按键）也是一百多个键名，和字符串型按键清单同样跳过。
            string[] names = Enum.GetNames(entry.SettingType);
            return LooksLikeKeyList(names) ? Array.Empty<string>() : names;
        }

        if (entry.SettingType == typeof(string) && entry.Description?.AcceptableValues is AcceptableValueList<string> list)
        {
            return LooksLikeKeyList(list.AcceptableValues) ? Array.Empty<string>() : list.AcceptableValues;
        }

        return Array.Empty<string>();
    }

    private static HashSet<string>? _keyNames;

    /// <summary>KeyCode、InputSystem 的 Key / GamepadButton 的全部名字：用来认出「用字符串存按键」的模组（如 peakReconnect）。</summary>
    private static HashSet<string> KeyNames
    {
        get
        {
            if (_keyNames == null)
            {
                _keyNames = new HashSet<string>(Enum.GetNames(typeof(KeyCode)), StringComparer.OrdinalIgnoreCase);
                foreach (string typeName in new[] { "UnityEngine.InputSystem.Key", "UnityEngine.InputSystem.LowLevel.GamepadButton" })
                {
                    Type? type = HarmonyLib.AccessTools.TypeByName(typeName);
                    if (type != null && type.IsEnum)
                    {
                        _keyNames.UnionWith(Enum.GetNames(type));
                    }
                }
            }

            return _keyNames;
        }
    }

    /// <summary>超过 40 项、或八成以上是按键名的选项清单，不是给人翻的（屏幕上也只显示当前值）。</summary>
    private static bool LooksLikeKeyList(string[] values)
    {
        if (values.Length > MaxChoices)
        {
            return true;
        }

        if (values.Length < 4)
        {
            return false;
        }

        int hits = 0;
        foreach (string value in values)
        {
            if (KeyNames.Contains(value))
            {
                hits++;
            }
        }

        return hits * 5 >= values.Length * 4;
    }

    /// <summary>含中日韩统一表意文字：对中文玩家来说已无需翻译（查漏翻模式下按「无需」计，不列出）。</summary>
    private static bool ContainsCjk(string text)
    {
        foreach (char c in text)
        {
            if ((c >= 0x4E00 && c <= 0x9FFF) || (c >= 0x3400 && c <= 0x4DBF) || (c >= 0x3000 && c <= 0x303F) || (c >= 0xFF00 && c <= 0xFFEF))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>照抄 ModConfigPlugin.FixNaming：camelCase 拆词、压空白、缩写点号复原。</summary>
    private static string FixNaming(string input)
    {
        input = Regex.Replace(input, "([a-z])([A-Z])", "$1 $2");
        input = Regex.Replace(input, "([A-Z])([A-Z][a-z])", "$1 $2");
        input = Regex.Replace(input, "\\s+", " ");
        input = Regex.Replace(input, "([A-Z]\\.)\\s([A-Z]\\.)", "$1$2");
        return input.Trim();
    }

    // ── 写文件 ──────────────────────────────────────────────────────

    /// <summary>一次导出里各部分写出了多少条。</summary>
    private struct ExportCounts
    {
        internal int Interface, Mods, ModEntries;
        internal string Describe(int checkedMods) => Loc.F(
            "ModConfig Enhance interface: {0} · {1} of {2} mods: {3} entries",
            "ModConfig Enhance 界面 {0} 条 · {2} 个模组中有 {1} 个共 {3} 条",
            "ModConfig Enhance 介面 {0} 條 · {2} 個模組中有 {1} 個共 {3} 條",
            Interface, Mods, checkedMods, ModEntries);
    }
    private static string Write(List<ModTexts> mods, bool untranslatedOnly, Func<string, bool> isTranslated, bool liveQuery, out int written, out int skipped, out int noNeed, out ExportCounts counts)
    {
        counts = default;
        Directory.CreateDirectory(ExportDirectory);
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string file = Path.Combine(ExportDirectory,
            (untranslatedOnly
                ? Loc.T("Untranslated_", "未翻译_", "未翻譯_")
                : Loc.T("ToTranslate_", "待翻译_", "待翻譯_")) + stamp + ".txt");

        StringBuilder sb = new StringBuilder();
        string L(string en, string zhCn, string zhTw) => Loc.T(en, zhCn, zhTw);
        void Line(string text) => sb.Append(text).Append('\n');

        Line("// ==============================================================");
        Line("//   ModConfig Enhance " + Plugin.DisplayVersion + " · " + (untranslatedOnly
            ? L("untranslated texts", "未翻译文本", "未翻譯文字")
            : L("texts to translate", "待翻译文本", "待翻譯文字")) + " · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        Line("// ==============================================================");
        Line("//");
        Line(L("// Translators and AI: identical source text may mean different things in different mods. Read the mod, section, setting, description and options together.",
            "// 翻译员与 AI 请注意：相同原文在不同模组中可能具有不同含义。请结合当前模组、分区、配置项、说明和可选值翻译。",
            "// 翻譯員與 AI 請注意：相同原文在不同模組中可能具有不同含義。請結合目前模組、分區、設定項、說明和可選值翻譯。"));
        Line(L("// @mod(GUID) source is specific to that mod. Keep the entire key. Never combine keys across mods. Scoped translations take priority over shared translations.",
            "// @mod(GUID) 原文 是该模组的专属键，优先于通用译文。完整保留等号左侧，不得跨模组合并或套用其他模组的语境。",
            "// @mod(GUID) 原文 是該模組的專屬鍵，優先於通用譯文。完整保留等號左側，不得跨模組合併或套用其他模組的語境。"));
        Line(L("// Keep placeholders, markup and escapes. Leave uncertain terms blank. Use the same translation for both forms of a mod name.",
            "// 保留占位符、富文本和转义符。无法确认的术语请留空，同一模组的原名和加空格名请使用相同译文。",
            "// 保留佔位符、富文字和跳脫字元。無法確認的術語請留空，同一模組的原名和加空格名請使用相同譯文。"));
        Line(L("//   ★ Format: one entry per line — \"original=translation\". Left of = is the original text; write your translation on the right.",
               "//   ★ 基本格式：每行一条「原文=译文」—— = 左边是原文，右边写译文。",
               "//   ★ 基本格式：每行一條「原文=譯文」—— = 左邊是原文，右邊寫譯文。"));
        Line(L("//   ★ Never touch the left side of =: it is the key the dictionary matches character-for-character against on-screen text. Change one character (including writing \\= as =) and the entry can never match — the translation is wasted.",
               "//   ★ 永远不要碰 = 左边：它是词典用来逐字匹配屏幕文字的键，改动任何一个字符（包括把 \\= 写成 =），这条译文就再也对不上原文、等于白翻。",
               "//   ★ 永遠不要碰 = 左邊：它是詞典用來逐字比對螢幕文字的鍵，改動任何一個字元（包括把 \\= 寫成 =），這條譯文就再也對不上原文、等於白翻。"));
        Line(L("//   ★ Inside the original, = and newlines are escaped as \\= and \\n, so a line may contain many \\= (e.g. \"Hold\\=按住显示; Toggle\\=…flag.=\"). The real separator is the first = without a backslash — in a well-formed export, the rightmost one. Use \\= and \\n in your translation too.",
               "//   ★ 原文里的 = 和换行已转义成 \\= 和 \\n，一条里可能有很多个 \\=（如 \"Hold\\=按住显示；Toggle\\=切换…flag.=\"）；真正的分隔符是第一个不带 \\ 的 =，正常导出时就是最右边那个。译文里要用 = 或换行，同样写 \\= 和 \\n。",
               "//   ★ 原文裡的 = 和換行已轉義成 \\= 和 \\n，一條裡可能有很多個 \\=（如 \"Hold\\=按住顯示；Toggle\\=切換…flag.=\"）；真正的分隔符是第一個不帶 \\ 的 =，正常匯出時就是最右邊那個。譯文裡要用 = 或換行，同樣寫 \\= 和 \\n。"));
        Line("//");
        Line(L("//   How to use: see BepInEx\\config\\ModConfigEnhance\\readme.md (translate > save as code[-variant][_part].txt > put in language\\ > Refresh > pick; // display: <name> sets the dropdown label).",
               "//   用法见 BepInEx\\config\\ModConfigEnhance\\readme.md（翻译 → 另存为「语言码[-变体][_分包].txt」→ 放进 language\\ → 刷新 → 选中；首行 // display: 名字 改下拉框显示名）。",
               "//   用法見 BepInEx\\config\\ModConfigEnhance\\readme.md（翻譯 → 另存為「語言碼[-變體][_分包].txt」→ 放進 language\\ → 重新整理 → 選中；首行 // display: 名字 改下拉框顯示名）。"));
        if (untranslatedOnly)
        {
            Line(L("//   Keep existing files. Save additions as a new file such as zh-cn_20_additions.txt, then reload the same language group.",
                   "//   保留已有文件；补翻请另存为 zh-cn_20_补翻.txt，再重载同一语言组。",
                   "//   保留已有檔案；補翻請另存為 zh-tw_20_補翻.txt，再重載同一語言組。"));
        }
        Line("//");
        Line(L("// # Rules for translators / AI", "// # 给翻译者 / AI 的规则", "// # 給翻譯者 / AI 的規則"));
        Line("//");
        Line(L("//   - // lines are comments. \"// ==== Mod (GUID version) ====\" and \"// -- [Section]\" are block markers: don't translate or delete them.",
               "//   · // 开头是注释；「// ==== 模组名 (GUID 版本) ====」与「// -- [分区]」只是分块标记，不用翻、不要删。",
               "//   · // 開頭是註解；「// ==== 模組名 (GUID 版本) ====」與「// -- [分區]」只是分塊標記，不用翻、不要刪。"));
        Line(L("//   - \\n is a line break, \\= an equals sign - keep the same notation. Copy numbers, units, key names, mod names, GUIDs and paths as-is.",
               "//   · \\n 是换行、\\= 是等号，译文保持同样写法；数字、单位、按键名、模组名、GUID、路径照抄。",
               "//   · \\n 是換行、\\= 是等號，譯文保持同樣寫法；數字、單位、按鍵名、模組名、GUID、路徑照抄。"));
        Line(L("//   - Single key / enum names (A, F1, auto, eu, Left) are dropdown choices: usually copy or leave empty.",
               "//   · 单个键名 / 枚举值（A、F1、auto、eu、Left）是下拉框里的选项，一般照抄或留空。",
               "//   · 單個鍵名 / 列舉值（A、F1、auto、eu、Left）是下拉框裡的選項，一般照抄或留空。"));
        Line(L("//   - Each original appears once globally (the dictionary is global); repeats in later mods are not listed.",
               "//   · 同一句原文全局只出现一次（词典是全局的），后面模组里重复的不再列出。",
               "//   · 同一句原文全域只出現一次（詞典是全域的），後面模組裡重複的不再列出。"));
        Line(L("//   - Skipped automatically: KeyCode / key-name lists and choice lists longer than " + MaxChoices + " items.",
               "//   · 已自动跳过：KeyCode / 按键名清单、超过 " + MaxChoices + " 项的选项清单。已是中文或中英双语的行留空即可。",
               "//   · 已自動跳過：KeyCode / 按鍵名清單、超過 " + MaxChoices + " 項的選項清單。已是中文或中英雙語的行留空即可。"));
        if (untranslatedOnly || ModConfigSidebarWidgets.ExportSelectedOnly)
        {
            Line("//");
            Line(L("// # About this export", "// # 本次导出", "// # 本次導出"));
            Line("//");
            if (untranslatedOnly)
            {
                Line(liveQuery
                    ? L("//   Untranslated only. MCE_ keys are checked against the active language group; other texts count as translated when an exact line or an r: regex rule covers them.",
                        "//   只含未翻译条目：MCE_ 键查当前语言组，其余文本有整句译文或被 r: 正则规则命中即算已翻。",
                        "//   只含未翻譯條目：MCE_ 鍵查目前語言組，其餘文字有整句譯文或被 r: 正則規則命中即算已翻。")
                    : L("//   Untranslated only. MCE_ keys are checked against the active language group; other texts fall back to exact matches in Translation .txt files.",
                        "//   只含未翻译条目：MCE_ 键查当前语言组；其余文本退回按 Translation 下 .txt 原文精确匹配。",
                        "//   只含未翻譯條目：MCE_ 鍵查目前語言組；其餘文字退回按 Translation 下 .txt 原文精確比對。"));
                if((Loc.SelectedLanguageGroup?.Code??Loc.FollowStem()).StartsWith("zh",StringComparison.OrdinalIgnoreCase))Line(L("//   Originals that already contain CJK characters count as \"no need\" and are not listed.",
                       "//   已含中文的原文按「无需翻译」计，不列出。",
                       "//   已含中文的原文按「無需翻譯」計，不列出。"));
            }

            if (ModConfigSidebarWidgets.ExportSelectedOnly)
            {
                Line(L("//   Selected only: the " + mods.Count + " mods ticked in the Export column.",
                       "//   仅导出已选：左栏「导出」列勾选的 " + mods.Count + " 个模组。",
                       "//   僅導出已選：左欄「導出」列勾選的 " + mods.Count + " 個模組。"));
            }
        }

        sb.Append('\n');

        // 本模组界面词条：键是稳定 ID，等号右边预填英文，翻完这段就是本模组的语言文件
        Line(L("// ==== ModConfig Enhance UI (MCE_ keys: translate the right side only, never the key) ====",
               "// ==== ModConfig Enhance 界面（MCE_ 键：只翻等号右边，键不要动）====",
               "// ==== ModConfig Enhance 介面（MCE_ 鍵：只翻等號右邊，鍵不要動）===="));
        HashSet<string>? translatedMceTerms = untranslatedOnly ? Loc.CurrentTranslatedTermKeys() : null;
        written = 0;
        skipped = 0;
        noNeed = 0;
        foreach (Loc.Term term in Loc.Terms)
        {
            if (translatedMceTerms != null && translatedMceTerms.Contains(term.Key))
            {
                skipped++;
                continue;
            }

            sb.Append(Loc.KeyPrefix).Append(term.Key).Append('=').Append(Escape(term.English)).Append('\n');
            written++;
        }

        sb.Append('\n');
        counts.Interface = written;

        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        var managerOriginals=new HashSet<string>(seen,StringComparer.Ordinal);
        foreach (ModTexts mod in mods)
        {
            StringBuilder block = new StringBuilder();
            int blockCount = 0;
            foreach(var hotkey in mod.Hotkeys)
            {
                if(untranslatedOnly && Loc.GetHotkeyDescription(mod.Guid,hotkey.Section,hotkey.Key).Length>0){skipped++;continue;}
                block.Append("// Hotkey · ").Append(Escape(hotkey.Section)).Append(" / ").Append(Escape(hotkey.Key)).Append('\n');
                block.Append(hotkey.DescriptionKey).Append("=\n");blockCount++;
            }
            string Key(string text)
            {
                string raw=text.Trim();
                if(raw.Length==0 || mod.Guid=="package") return text;
                string scoped=Loc.ScopedKey(mod.Guid,raw);
                return managerOriginals.Contains(raw)||mod.Shared.Contains(raw)||Loc.SelectedLanguageGroup?.Entries.ContainsKey(scoped)==true?scoped:text;
            }
            bool Covered(string text)
            {
                if(isTranslated(text))return true;
                string prefix="@mod("+mod.Guid+") ";
                return text.StartsWith(prefix,StringComparison.Ordinal)&&isTranslated(text.Substring(prefix.Length));
            }
            if(mod.Guid!="package")
            {
                blockCount+=Emit(block,Key(mod.RawName),seen,Covered,untranslatedOnly,ref skipped,ref noNeed);
                blockCount+=Emit(block,Key(mod.Name),seen,Covered,untranslatedOnly,ref skipped,ref noNeed);
            }
            blockCount += Emit(block, Key(mod.Description), seen, Covered, untranslatedOnly, ref skipped, ref noNeed);
            foreach ((string Section, List<string> Texts) item in mod.Sections)
            {
                StringBuilder sectionBlock = new StringBuilder();
                int sectionCount = Emit(sectionBlock, Key(item.Section), seen, Covered, untranslatedOnly, ref skipped, ref noNeed);
                foreach (string text in item.Texts)
                {
                    int start=sectionBlock.Length;
                    int added=Emit(sectionBlock, Key(text), seen, Covered, untranslatedOnly, ref skipped, ref noNeed);
                    if(added>0 && mod.Context.TryGetValue(text,out var hint))sectionBlock.Insert(start,"// "+Escape(hint)+"\n");
                    sectionCount+=added;
                }

                if (sectionCount > 0)
                {
                    block.Append("// -- [").Append(Escape(item.Section)).Append("]\n").Append(sectionBlock);
                    blockCount += sectionCount;
                }
            }

            if (blockCount > 0)
            {
                sb.Append("// ==== ").Append(Escape(mod.Name)).Append(" (").Append(Escape(mod.Guid)).Append(' ').Append(mod.Version).Append(") ====\n");
                if(mod.Description.Length>0)sb.Append("// About · ").Append(Escape(mod.Description)).Append('\n');
                sb.Append(block).Append('\n');
                written += blockCount; counts.Mods++; counts.ModEntries += blockCount;
            }
        }

        // 统计写在文件末尾的注释里。
        sb.Append("// ").Append(untranslatedOnly
            ? Loc.Format("NOTICE_UNTRANSLATED", written, skipped, noNeed)
            : Loc.Format("NOTICE_EXPORTED", written)).Append('\n');
        sb.Append("// ").Append(counts.Describe(mods.Count)).Append('\n');

        File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
        return file;
    }

    private static int Emit(StringBuilder sb, string text, HashSet<string> seen, Func<string, bool> isTranslated, bool untranslatedOnly, ref int skipped, ref int noNeed)
    {
        if (string.IsNullOrWhiteSpace(text) || !seen.Add(text))
        {
            return 0;
        }

        if (untranslatedOnly)
        {
            if (isTranslated(text))
            {
                skipped++;
                return 0;
            }

            if (ContainsCjk(text) && (Loc.SelectedLanguageGroup?.Code??Loc.FollowStem()).StartsWith("zh",StringComparison.OrdinalIgnoreCase))
            {
                noNeed++;
                return 0;
            }
        }

        sb.Append(Escape(text)).Append("=\n");
        return 1;
    }

    private static string Escape(string text) => Loc.Escape(text);
}
