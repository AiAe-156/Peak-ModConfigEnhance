<a id="overview"></a>

[MCE home](../README.md#english) · [简体中文](guide-zh.md) / **English**　　[Setup](#setup) · [Example plugin](../examples/ConfigLinkage/ConfigLinkageExample.cs) · [Fallback and testing](#compat) · [Quick reference](#reference)

# Integrating your mod with MCE and IGMM

Add **linked settings, localization and custom logs** to your PEAK mod. Use any one of these features or combine them.

| Feature | What it does | Implementation |
| --- | --- | --- |
| [Linked settings](#effects) | Show, group or disable controls, link pages and update values when a setting changes. | [Switch and slider](#start) |
| [Localization](#translations) | Translate labels, descriptions and choices while keeping the original configuration keys. | [Language selector](#language) |
| [Custom logs](#log-window) | Let players view your mod’s own files or events in the in-game log window. | [Register a source](#logs) |

**How do tags and the log API differ?** Tags on BepInEx settings tell the manager which controls are related and how to display their text. The log API provides methods for registering your mod’s existing logs with the manager.

<a id="setup"></a>
## How to integrate

Players enable either MCE or IGMM. Your mod needs no reference to either manager DLL. The settings examples use linkage v2. When updating a mod, preserve existing sections, keys, ranges, defaults and other tags.

[Switches](#start) · [Modes](#modes) · [Groups and links](#groups) · [Assignments](#writes) · [Localization](#language) · [Log API](#logs) · [Build the sample](#example)

<a id="start"></a>
### 01　Connect a switch to a slider

Turn off Weather effects and Rain intensity folds away. Ambient sound moves up. Turn weather back on and the slider returns to **65**, the player’s setting. The default stays at **80**.

![Rain intensity folds away when weather is off. Ambient sound moves up. The slider returns at 65.](images/weather-en.gif)

[Still image](images/weather-en.png)　Settings illustrations come from a bilingual UI demo. The log window is an in-game screenshot.

Add `using BepInEx.Configuration;` at the top of the file. Put these bindings in your plugin’s `Awake()`, or append the tags to existing `ConfigDescription` objects.

```csharp
var weather = Config.Bind("Weather", "Enabled", true,
    new ConfigDescription("Enable weather effects.", null,
        "MCE.Id=Weather", "PEAK.Label=天气效果|Weather effects"));

var intensity = Config.Bind("Weather", "Rain intensity", 80,
    new ConfigDescription("Rain intensity (0–100). Used only while weather is on. Turning it off keeps this value. / 降雨强度（0–100）。仅开启天气时生效，关闭后保留此值。",
        new AcceptableValueRange<int>(0, 100),
        "MCE.Parent=Weather", "MCE.ShowIf=Weather",
        "PEAK.Label=降雨强度|Rain intensity"));

Config.Bind("Weather", "Ambient sound", true,
    new ConfigDescription("Play ambient sound.", null,
        "PEAK.Label=环境音效|Ambient sound"));
```

- **Give the switch a name.** `MCE.Id=Weather` stays the same when the player changes languages.
- **Place the slider.** `MCE.Parent=Weather` indents it under the switch. It inherits the parent’s visibility and editability.
- **Show it only when needed.** `MCE.ShowIf=Weather` reads the switch’s value. The parent relationship alone does not check whether a switch is on.

**Apply rainfall in your mod.** Store `weather` and `intensity` in fields to use them outside `Awake()`. Calculate rainfall with `weather.Value ? intensity.Value : 0`. Hiding a slider only affects its presentation. Reading `intensity.Value` still returns 65.

**Try it.** Turn weather off and search for “Rain intensity”. A conditional match can appear dimmed with an explanation. Clearing search restores the previous layout. To keep internal settings out of the manager’s list and search, use `MCE.Hidden=true`. Stock ModConfig may still show them, so keep secrets out of configuration entries.

<a id="modes"></a>
### 02　Switch controls with an enum

Declare `private enum DisplayMode { AlwaysOn, Toggle, Hold }` inside the class and add the bindings to `Awake()`. Every mode uses the shortcut, so keep it outside the conditional branches.

Use the original enum name in `Mode==Hold`. If you cannot add an Id, use the exact original address, for example `[Display/Display mode]==Hold`. Switching modes preserves both durations independently.

<details>
<summary>Show C# example · Three modes, two durations and one shared shortcut</summary>

```csharp
Config.Bind("Display", "Display mode", DisplayMode.AlwaysOn,
    new ConfigDescription("Choose a mode.", null, "MCE.Id=Mode",
        "PEAK.Label=显示模式|Display mode",
        "PEAK.Option.AlwaysOn=常显|Always on",
        "PEAK.Option.Toggle=切换|Toggle", "PEAK.Option.Hold=按住|Hold"));

Config.Bind("Display", "Toggle seconds", 3f,
    new ConfigDescription("Duration after a tap.",
        new AcceptableValueRange<float>(0.25f, 10f),
        "MCE.Parent=Mode", "MCE.ShowIf=Mode==Toggle",
        "PEAK.Label=切换显示时长|Toggle seconds"));

Config.Bind("Display", "Hold seconds", 1f,
    new ConfigDescription("Duration after release.",
        new AcceptableValueRange<float>(0.25f, 10f),
        "MCE.Parent=Mode", "MCE.ShowIf=Mode==Hold",
        "PEAK.Label=松手保持时长|Hold seconds"));

Config.Bind("Display", "Shortcut", UnityEngine.KeyCode.F8,
    new ConfigDescription("Available in every mode.", null,
        "PEAK.Label=快捷键|Shortcut"));
```

</details>

<a id="groups"></a>
### 03　Combine conditions, groups and cross-page links

To reorganize an existing file, add `PEAK.Page=1. 常用设置|1. General` to each entry on that page. Use the same pair throughout. The English part is the page identifier. Keep `PEAK.Section` for the original section title. Older managers and standard ModConfig keep the stored sections. Continue to use the original `[Section/Key]` in conditions.

Give each marker switch its own Id. Set `MCE.ShowIf=Overhead||Edge` on shared settings so either switch can reveal them. Add `MCE.DisableIf=Privacy` to the controls that should lock. The manager generates [cross-page links](#links) directly from these conditions.

`MCE.Group` groups entries on the same display page. Lower `Order` values come first. Add `MCE.Collapsible=true` to let players collapse a named group. `Advanced` folds fine adjustments within that group. Folding preserves their effect. Empty groups disappear automatically.

Sketch the group, main switch, dependent rows and fine adjustments first. In the complete example, the main switch has `MCE.Group=Preset controls` and `MCE.Id=Master`. Its child uses `MCE.Parent=Master` and `MCE.ShowIf=Master`. The group title appears once, even if the child repeats the same group key. Keep independently active shortcuts outside the branch.

Single settings rarely need a foldout. The number next to Advanced counts currently visible settings. Give each branch a distinct label when several branches contain fine adjustments. Indentation stops after two levels. Deeper parent conditions still apply.

<details>
<summary>Show C# example · Share style controls across two sections</summary>

This snippet omits [translation tags](#language) to keep the conditions easy to read.

```csharp
Config.Bind("Visibility", "Show overhead", true,
    new ConfigDescription("Show overhead markers.", null, "MCE.Id=Overhead"));
Config.Bind("Visibility", "Show edge", false,
    new ConfigDescription("Show edge markers.", null, "MCE.Id=Edge"));
Config.Bind("Visibility", "Privacy mode", false,
    new ConfigDescription("Lock style controls.", null, "MCE.Id=Privacy"));

Config.Bind("Style", "Marker style", "Compact",
    new ConfigDescription("Shared marker style.", null,
        "MCE.Id=Style", "PEAK.Page=标记外观|Marker appearance", "MCE.Group=Markers", "MCE.Order=10",
        "MCE.ShowIf=Overhead||Edge", "MCE.DisableIf=Privacy"));

Config.Bind("Style", "Marker scale", 1f,
    new ConfigDescription("Scale compact markers.",
        new AcceptableValueRange<float>(0.25f, 3f),
        "MCE.Id=Scale", "PEAK.Page=标记外观|Marker appearance", "MCE.Group=Markers", "MCE.Order=20",
        "MCE.HideIf=!(Overhead||Edge)", "MCE.EnableIf=!Privacy&&Style=='Compact'"));

Config.Bind("Style", "Wide marker gap", 12,
    new ConfigDescription("Spacing for large markers.",
        new AcceptableValueRange<int>(0, 36),
        "PEAK.Page=标记外观|Marker appearance", "MCE.Group=Markers", "MCE.Advanced=true",
        "MCE.ShowIf=(Overhead||Edge)&&Scale>=1.5"));
```

</details>

**Test the boundaries.** Set scale to 1.75 and turn privacy mode on. Style, scale and their reset buttons should be disabled, including for gamepad input. Turn privacy mode off and reduce scale below 1.5. The gap and the empty Advanced group should disappear. To lock spacing in privacy mode too, add `MCE.DisableIf=Privacy` to the gap.

**If a parent is missing**　The three style controls appear on Marker appearance and remain stored under Style. Use a unique parent Id across stored sections. Group names resolve only in the same stored section under one parent. Children on other pages inherit conditions without indentation.

<a id="writes"></a>
### 04　Make switches mutually exclusive with SetIf

Enabling one channel should switch the other off. This requires a change to the stored value. Give each switch a rule targeting the other.

| Action | Primary | Secondary |
| --- | --- | --- |
| Initial state | Off | Off |
| Enable Primary | On | Off |
| Then enable Secondary | Off | On |

Both switches can be off. If both turn on in the same frame, the last one wins. If exactly one option must be active, use an enum as in section 02.

<details>
<summary>Show C# example · Paired assignment rules</summary>

```csharp
Config.Bind("Layout", "Primary", false,
    new ConfigDescription("Turn off Secondary.", null,
        "MCE.Id=Primary", "MCE.SetIf=Primary=>Secondary=false"));
Config.Bind("Layout", "Secondary", false,
    new ConfigDescription("Turn off Primary.", null,
        "MCE.Id=Secondary", "MCE.SetIf=Secondary=>Primary=false"));
```

</details>

`MCE.SetIf=Preset=>Size=16` writes to a target in the same configuration file when a source changes and the condition holds. Repeat the tag for additional targets. Initial binding, searching and folding never trigger writes. Conflicting writes, ordinary cycles, out-of-range values and deferred targets in a running IGMM session are skipped with a warning. If gameplay depends on this behavior, see [standalone support](#compat).

<a id="language"></a>
### 05　Translate choices and add a language selector

Section 02 uses `PEAK.Option.Hold=按住|Hold` for the option and its default label. The stored value remains `Hold`. Paired text tags follow the manager’s language. To offer an independent language setting, add one selector per configuration file.

```csharp
Config.Bind("General", "Language", "Manager",
    new ConfigDescription("Language for this mod.",
        new AcceptableValueList<string>("Game", "Manager", "中文", "繁體中文", "English"),
        "PEAK.Language", "PEAK.Label=界面语言|Language",
        "PEAK.Section=通用|General",
        "PEAK.Description=仅影响本模组。|Applies to this mod only."));
```

`Game` follows the game. `Manager` follows the manager. For your own HUD, you can add an `Action<string>` to the same tag array. It receives `zh-CN`, `zh-TW` or `en` on the main thread, and an empty string on release. Without a host, read the selector yourself and let `Manager` fall back to the game language. Keep bindings and saved keys stable in the callback.

<a id="logs"></a>
### 06　Register a custom source with the log API

Choose one registration method for the data your mod already maintains. Check the [custom log window](#log-window) and avoid forwarding the same events twice.

| Existing data | `MceLogApi` method | Additional arguments |
| --- | --- | --- |
| Dedicated file | `RegisterFile` | Absolute path to a file safe to share |
| Numbered text lines | `RegisterTextSnapshot` | A function returning `IReadOnlyDictionary<long,string>` and a function returning the epoch string |
| Structured events | `RegisterSnapshot` | A function returning `IReadOnlyList<MceLogRecord>` |
| Live events | `CreateChannel` | Capacity, default 2,000 and maximum 10,000. Call `Write(record)` on the channel. |

The first three arguments are your plugin GUID, a stable source ID and a display name. Pass the fourth argument explicitly when invoking `CreateChannel` through reflection. Use record types from the active host’s assembly. Background callbacks must return thread-safe copies and avoid Unity calls. Increment text line numbers within each epoch and change the epoch when clearing the buffer.

<details>
<summary>Show C# example · Register an existing events.log with the one active host</summary>

Add `using BepInEx;` and place these members in your plugin class. Merge the method bodies if you already have `Start` or `OnDestroy`. Use the actual path of your existing log. This example skips registration on older hosts without `IsActive` and leaves your original logging intact.

```csharp
private System.IDisposable? _logSource;

private void Start() => TryRegisterLog();

private void TryRegisterLog()
{
    if (_logSource != null) return;
    try
    {
        var ids = new[] { "com.aiae.ingamemodmanager", "com.aiae.modconfigenhance" };
        System.Type? host = null;
        foreach (var id in ids)
        {
            if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(id, out var info))
                continue;
            var type = info.Instance?.GetType();
            var active = type?.GetProperty("IsActive",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (active == null || active.PropertyType != typeof(bool)) return;
            if (active.GetValue(null) is not true) continue;
            if (host != null) return;
            host = type;
        }

        var api = host?.Assembly.GetType("ModConfigEnhance.Diagnostics.MceLogApi");
        if (api?.GetField("ApiVersion")?.GetValue(null) is not 1) return;
        var signature = new[] { typeof(string), typeof(string), typeof(string), typeof(string) };
        var register = api.GetMethod("RegisterFile", signature);
        if (register == null || !register.IsStatic ||
            !typeof(System.IDisposable).IsAssignableFrom(register.ReturnType)) return;

        var file = System.IO.Path.Combine(Paths.ConfigPath, Info.Metadata.GUID, "events.log");
        if (!System.IO.File.Exists(file)) return;
        _logSource = (System.IDisposable?)register.Invoke(null,
            new object[] { Info.Metadata.GUID, "events", Info.Metadata.Name, file });
    }
    catch (System.Exception error)
    {
        Logger.LogWarning("Optional log source unavailable: " + error.GetType().Name);
    }
}

private void OnDestroy() => _logSource?.Dispose();
```

</details>

**File created on the first event?** Call `TryRegisterLog()` again on the main thread after flushing or closing the first write. It skips an existing registration. To replace a source or change paths, call `_logSource?.Dispose()`, set it to `null`, then register again with the same GUID and source ID. An in-flight callback can still finish, so return independent copies.

**How do I number a snapshot?** Keep one `Epoch` per buffer generation. Return increasing `Sequence` values such as 1, 2, 3. Keep 2 when editing that event and use 4 for the next event. Change `Epoch` before restarting at 1 after a clear or rebuild. All zeros identify a single event. If clearing can race with reads, copy the records and their generation together in a structured snapshot or use `CreateChannel` for automatic numbering.

**Check what players can export.** File registration exposes raw content. Use a redacted snapshot for logs containing chat, player identifiers or private paths. Dispose of the registration before replacing it and when your plugin unloads.

<a id="effects"></a>
## More examples in the UI

### Each mode shows its own controls

Switching from Toggle to Hold replaces the duration control. Each mode keeps its own duration, and all three modes share the shortcut.

![Hold mode shows Hold seconds. The shortcut remains available.](images/modes-en.png)

| Mode | Duration shown | Shortcut |
| --- | --- | --- |
| Always on | None | Available |
| Toggle | Toggle seconds | Available |
| Hold | Hold seconds | Available |

[Implement mode switching](#modes) · [Make two switches turn each other off](#writes)

### Shared controls, disabled settings and advanced groups

Overhead and edge markers share a style group. It stays visible while either marker is on. Here, privacy mode lets players see style and scale but prevents editing or resetting them. Wide marker gap appears under Advanced once scale reaches 1.5.

![Privacy mode locks style and scale. At a scale of 1.75, the advanced gap remains editable.](images/groups-en.png)

**Choosing a behavior**　Hide options that have no purpose in the current mode. Disable controls when players still need to see the value. Fold settings that remain in effect but rarely need attention. All three preserve stored values. An explicit assignment rule can change another setting.

[Group and disable controls](#groups)

<a id="links"></a>
### Follow a setting across pages

Hover over Overhead markers to see three affected settings. Select “Style · Marker scale” to jump to the Style page. The **Requires** chip on the target leads back to the controlling setting.

![The Affects row on the Visibility page links to three settings on the Style page.](images/links-en.png)

With edge markers off, turn overhead markers off. A hollow ring marks the Style page. When you visit, the manager waits for the rows to finish loading before replaying changes. Reversing the change before visiting can cancel the notification.

- Amber marks additions, yellow-green marks removals and cyan marks value changes.
- Hover over a chip for the full condition. Expand `+N` for more. On a gamepad, press **Y** to enter the strip, move left or right, **A** to select and **B** to return.

[Generate links from the same conditions](#groups)

<a id="translations"></a>
### One setting in two languages

Labels, choices and defaults change together. “Hold” and “按住” refer to the same enum value. Changing languages preserves the player’s duration and shortcut.

| English | 简体中文 |
| --- | --- |
| ![Hold, Hold seconds and Shortcut](images/modes-en.png) | ![The same controls in Simplified Chinese](images/modes-zh.png) |

[Add localization](#language)

<a id="log-window"></a>
### Read a custom log in game

Players can open **Runtime Logs → Custom logs**, choose your source and filter by keyword or level. For ordinary startup messages and errors, the existing BepInEx log is usually enough.

![The in-game log window with Custom logs in the top toolbar.](../图片/log-window-en.jpg)

[Choose a log API and register a source](#logs)

<a id="compat"></a>
## Compatibility and testing

| Player environment | Expected behavior |
| --- | --- |
| No ModConfig (MC) | Keep BepInEx and your mod’s required dependencies. There is no MC settings menu. Quit, edit the mod’s cfg under `BepInEx/config/` and restart to verify the effect. |
| Stock MC only | Players see the original sections. Conditional and advanced settings may all appear together. Players can edit inactive settings in advance. |
| MC + MCE (v2) | Check pages, indentation, visibility, disabled controls, search and advanced groups. Restoring a control preserves its value. |
| MC + IGMM (v2) | Repeat the MCE checks. Profile edits affect the draft. Cancelling leaves live values unchanged. Applied changes take effect at the documented time. |
| Older manager | New tags may be ignored or produce warnings. Keep original keys and useful descriptions. |
| Inactive or failed host, or ambiguous instances | Keep normal functionality and logging. Skip optional registration. |

### Make the original settings usable on their own

Both MCE and IGMM require MC. Test them separately. For layout tags alone, keep ordinary `Config.Bind` calls and avoid adding hard dependencies on any of the three plugins. Check your manifest, plugin dependencies and startup code. If your mod already requires MC, document its minimum requirements and unsupported environments.

- **Name settings for a flat list.** Group new settings by task and keep related entries together. “Right margin (pixels)” makes sense without a parent label. Preserve existing sections, keys, types, ranges and defaults. Use `ConfigDescription` to explain conditions, units, retained values and when changes take effect in each supported language. Check the stock UI and cfg comments.
- **Check conditions where values are used.** Cover gameplay code, shortcuts, caches and reloads. With weather off, effective rainfall is 0 even if the saved intensity is 65. Collapsing an advanced group leaves the feature active.
- **Separate internal and conditional settings.** To hide internal entries in both interfaces, keep existing tags and add stock MC’s `"Hidden"` and `"MCE.Hidden=true"`. Check the list and search. Keep ordinary conditional settings accessible. Hiding an entry does not protect its cfg contents.
- **Run presets and exclusions once.** If gameplay relies on assignments, use the standalone runtime below or equivalent logic. Avoid duplicate writes when a host takes over. Handle conflicts in hand-edited files and reloads explicitly. Initial binding does not trigger `SetIf`.

UI tags require no host detection. For log integration, check `ModConfigEnhance.Plugin.IsActive`, `MceLogApi.ApiVersion` and method signatures. A plugin version string alone cannot tell you which interfaces are available.

**For standalone assignments**, compile matching versions of the [core](../src/ConfigLinkageCore.cs) and [runtime](../src/ConfigLinkageRuntime.cs) into your plugin. Import `ModConfigEnhance`. After binding all entries, create one `ConfigLinkageRuntime` per `ConfigFile`. Call `Flush()` on the main thread in `LateUpdate` and `Dispose()` on destruction. A compatible manager takes over writes when it registers the file. Read effective settings with `IsEffective(entry)` or `GetEffective(entry, fallback)`. The [example plugin](../examples/ConfigLinkage/ConfigLinkageExample.cs) shows the full lifecycle.

<a id="example"></a>
### Build the example plugin

Use a checkout containing both the [sample project](../examples/ConfigLinkage/ConfigLinkageExample.csproj) and `src`. With a .NET SDK supporting C# 12, run this from the MCE repository root. Replace the path with your PEAK folder containing BepInEx. Keep the trailing slash.

```powershell
dotnet build examples/ConfigLinkage/ConfigLinkageExample.csproj -c Release "-p:GameDir=D:/Games/PEAK/"
```

The build produces `examples/ConfigLinkage/bin/Release/netstandard2.1/ConfigLinkageExample.dll` without installing it. The sample models display modes, marker styles and presets. It draws no actual markers. The weather switch is a separate example in this guide.

**Test all four environments** whenever you add or change a rule. Use separate installations with the same mod DLL, language and required dependencies. Use the same MC build in the three environments that include it. Start with empty configurations, then load copies of the same older cfg with non-default values. Compare keys, types, ranges, defaults and saved values. Check for missing or duplicate entries.

1. Try the weather example in section 01. Set intensity to 65, turn weather off and verify that rainfall is 0. While weather is off, change intensity to 37 in stock MC or the cfg. Reload or restart. Rainfall should remain 0 until you enable weather, then return to 37. In an enhanced UI, you can set 37 while weather is on, then turn it off and restart.
2. Cycle through each mode in your mod. Check shortcuts, focus, searching and clearing search, resetting defaults and switching profiles. Count writes for presets and mutually exclusive settings. Verify the effect in game or log the effective value. Screenshots only establish what the UI shows.
3. Record loaded versions, the DLL hash, configuration differences, screenshots and evidence of actual behavior for each environment. Report PASS, FAIL with steps to reproduce, or BLOCKED with the reason. A result from one environment cannot stand in for another.

<a id="reference"></a>
## Quick reference

| Purpose | Syntax or entry point |
| --- | --- |
| References | `MCE.Id=Weather` or `[Weather/Enabled]`. Cross-section references work in the same file. |
| Visibility | `MCE.ShowIf=Weather`, `MCE.HideIf=Privacy` |
| Editability | `MCE.EnableIf=Weather`, `MCE.DisableIf=Privacy` |
| Display page | `PEAK.Page=标记外观\|Marker appearance` keeps the stored address |
| Hierarchy and groups | `MCE.Parent=Weather`, `MCE.Group=Markers`, `MCE.Order=10` |
| Folding and permanent hiding | `MCE.Collapsible=true`, `MCE.Advanced=true`, `MCE.Hidden=true` |
| Assignments | `MCE.SetIf=Preset=>Size=16`, repeatable |
| Translation | `PEAK.Label`, `PEAK.Section`, `PEAK.Group`, `PEAK.Description` and `PEAK.Option.<value>` take `Chinese\|English` pairs |
| Bilingual originals | `PEAK.Bilingual` recognizes “中文 (English)” and separate description lines |
| Language | `PEAK.Language` with an optional `Action<string>` |
| Host and logs | `ModConfigEnhance.Plugin.IsActive` · [Log API v1](#logs) |

Conditions support `!`, `&&`, `||`, parentheses, `==`, `!=` and numeric comparisons. Quote strings as in `Style=='Compact'`. Identifiers, keys and values are case-sensitive. Duplicate IDs, unknown references and invalid expressions normally warn once and leave affected entries editable. Existing permanent visibility restrictions still apply. See the [protocol reference](../CONFIG-LINKAGE.md#english) for syntax and limits.

[Back to features](#overview) · [简体中文版](guide-zh.md) · [Back to README](../README.md#english)
