# BepInEx 配置联动 / Configuration linkage

[图文接入指南](docs/guide-zh.md) · [Illustrated guide](docs/guide-en.md) · [日志接入](docs/guide-zh.md#logs) · [Custom logs](docs/guide-en.md#logs)

## 简体中文

### 管理器自身设置示例

IGMM 将设置分为「界面与语言」「模组管理」「日志与高级」，MCE 的设置集中在一页。关闭树形侧栏或日志快捷键后，相关子项收起并保留原值。点击父项左侧箭头可单独收起子项，开关状态不变。IGMM 的「入口位置」和「外部管理器」默认收起。搜索可用当前显示名称或原配置键。

两边的 `src/ManagerSettings.cs` 用 `MCE.Parent`、`MCE.ShowIf` 和分组标签描述关系。仅管理器自己的分区会重新排列。配置文件、方案和恢复默认仍使用原始节名、键和默认值。第三方模组可直接使用下面的标签，无需引用管理器。

### 分页提示和语言

本页直接高亮，橙黄表示出现，黄绿表示隐藏，青蓝表示改值。高亮约 1.4 秒后留下微弱底色。跨页提示使用空心圆环，查看前反向操作可抵消。进入目标页会先呈现原布局，等原版逐行加载和淡入完成后再回放，未播完切走会保留提示。旧布局只用于显示，配置值立即生效。

说明底部的「影响」和「受控于」标签从已编译条件获取关联项。悬停查看全名与条件，点击可跨页定位。超长名称按中文 18 个或英文 16 个字符截断，含省略号。加号展开剩余项。手柄按 Y 进入标签，左右移动，A 确认，B 返回。

每个配置文件可在一个字符串选项上加 `PEAK.Language`，使用 `Game`、`Manager`、`中文`、`繁體中文`、`English`。在同一个 Tags 数组放入可选的 `Action<string>`，管理器在主线程传入 `zh-CN`、`zh-TW` 或 `en`，停用时传入空字符串。回调只刷新本模组文字，保持存储键固定。无管理器时插件自行读取语言选项，Manager 回退到游戏语言。原版 ModConfig 使用原有键名。

标签只改变显示，保留原来的配置地址、可选值和序列化格式。在 `ConfigDescription.Tags` 中按需填写。

- `PEAK.Bilingual` 识别「中文 (English)」形式的标题、分区和组名，说明按中英文分行。
- `PEAK.Label=名称|Name`、`PEAK.Section=界面|UI`、`PEAK.Group=外观|Appearance`、`PEAK.Description=说明|Description` 可指定成对的文本。竖线第一次出现的位置用于分隔。
- `PEAK.Option.Hold=按住|Hold` 翻译对应选项及默认值，保留原枚举和选项次序。显示原文时绕过这些标签。原版 ModConfig 继续显示原有设置。

配置行显示时，管理器会重新读取模组提供的显示名称并套用当前翻译。高级分组展开、条件恢复和搜索显示共用这套逻辑。若名称为空或是 `LOC: 0` 一类占位文本，会回退到配置键。模组无需自行刷新标题，也无需修改节名或键名。

本仓库源码实现协议 **v2**。MCE 与 IGMM 都读取 `ConfigDescription.Tags` 中的普通字符串。模组作者只需要引用 BepInEx。在没有兼容管理器的环境中，BepInEx 照常绑定、读取和保存配置。

```csharp
Config.Bind("Display", "Show distance", true,
    new ConfigDescription("Show the distance label.", null, "MCE.Id=ShowDistance"));
Config.Bind("Appearance", "Distance color", "Default",
    new ConfigDescription("Color of the distance label.", null,
        "MCE.ShowIf=ShowDistance", "MCE.Group=Colors", "MCE.Order=20"));
```

| 标签 | 作用 |
| --- | --- |
| `MCE.Id=ShowDistance` | 为其他表达式提供同一模组内唯一的引用名，可以跨原始分区。 |
| `MCE.ShowIf=表达式`、`MCE.HideIf=表达式` | 表达式为真时，ShowIf 允许显示，HideIf 隐藏。两种规则同时存在时，显示要求两者均满足。 |
| `MCE.EnableIf=表达式`、`MCE.DisableIf=表达式` | 表达式为真时，EnableIf 允许编辑，DisableIf 禁用。禁用覆盖输入、默认和清空。 |
| `MCE.Group=Colors` | 在当前显示页内将项目放到组标题下。语言文件可用 `Colors` 原文作为翻译键。 |
| `MCE.Advanced=true` | 放进独立的高级折叠区。默认收起，每个管理器记住该模组各分区和各组的状态。 |
| `MCE.Order=20` | 在当前组或未分组区内按有符号 32 位整数升序排。相同值沿用原顺序。 |

除可重复的 `MCE.SetIf` 外，每种标签在一个配置项中只写一次。表达式可以用稳定的 Id 或原始 `[Section/Key]`，后者逐字匹配，支持像 `["Style/Local"/"Marker size"]` 这样的引号写法。Id 以英文字母或下划线开头，可续英文字母、数字、下划线、连字符和句点，最多 64 个字符。标签名、Id、原始名称、枚举成员名和字符串值区分大小写。

布尔值可写 `Enabled`、`!Enabled` 或 `Enabled==true`。逻辑优先级是括号、`!`、`&&`、`||`，例如 `PastelNames||(ShowDistance&&PastelDistance)`。用 `Mode==Hold` 比较枚举，用 `Style!='Compact'` 比较字符串。单引号或双引号中的同种引号与反斜杠可用反斜杠转义。数字支持 `==`、`!=`、`<`、`<=`、`>`、`>=`，小数点写 `.`。一个表达式最多 1024 字符、64 项和 16 层嵌套。表达式仅读取配置值。引用目标自身的显隐规则不会参与计算。

重复 Id、未知引用、无效规则和未知协议标签会按配置项警告一次，并让出错项恢复普通的可见、可编辑状态。原生 `"Hidden"` 和 ModConfig 的原生可见性约束始终生效。搜索可展开命中的高级项，并把命中的条件隐藏项置灰，附上生效规则。清空搜索恢复记忆的折叠状态。

### v2 动态布局

若旧配置的存储分区和玩家使用习惯不同，可给每项附加 `PEAK.Page=1. 常用设置|1. General`。同页统一使用同一对中英文标题。英文部分是稳定的页面标识，切换语言时保持不变。只有显示和导航改变，`[Section/Key]` 仍按原始配置引用。保留 `PEAK.Section` 供不支持分页的管理器回退。重复或无效的 Page 标签会回退到原分区。

例如，给原本位于 Weather 和 Audio 的两项都加上该标签，它们会一起显示在“1. 常用设置”。条件仍写 `[Weather/Enabled]`。跨原始分区指定父项时，请使用唯一的 `MCE.Id`。

```csharp
config.Bind("Display", "Mode", DisplayMode.Toggle,
    new ConfigDescription("Choose the active mode.", null, "MCE.Id=Mode"));
config.Bind("Display", "Toggle seconds", 3f,
    new ConfigDescription("Toggle duration.", null, "MCE.Parent=Mode",
        "MCE.ShowIf=Mode==Toggle"));
config.Bind("Display", "Hold seconds", 1f,
    new ConfigDescription("Hold duration.", null, "MCE.Parent=Mode",
        "MCE.ShowIf=Mode==Hold"));
```

- `MCE.Parent=Mode` 将同一显示页的子项排在控制项下，继承其显隐和可编辑状态。父开关的值需要另写 `MCE.ShowIf=Master`。父项优先按 Id 解析，也可引用同一原始分区、同父级的已有组名，此时省略子项的 Group。跨页时仍继承条件，子项留在自己的显示页。逻辑上最多 16 层，显示时每层缩进 24 单位，最多两层。
- 同组子项可省略 Group。重复父组原始名称时沿用当前组，不再生成同名标题。不同子组仍显示小标题。多个高级入口按所属分支分开计数，可用 `PEAK.Group=场景加载|Scene loading` 等标签注明用途。只给确实需要收起的组加折叠标签。
- `MCE.Collapsible=true` 让具名组可折叠，普通组初始展开。无组名的父项可用它折叠子树。`MCE.Advanced=true` 只折叠同父同组的微调项。折叠不影响生效状态。共用项应置于共同祖先下，显式合并条件。
- `MCE.Hidden=true` 将该项及有效子树永久移出管理器搜索与列表。不要把它当作隐私保护。原版 ModConfig 无法识别 v2 标签。
- 显隐本身保留原值。IGMM 设置界面读取编辑值，运行时辅助库在延迟生效期间读取已交付值。未应用方案的编辑只改草稿。未加载模组没有可用标签时沿用原始参数编辑。

### 改值与无管理器兼容

**回退约定**　保留原始分区、键、类型、范围和默认值。让名称在平铺列表中可以独立理解，在 `ConfigDescription` 写明单位、生效条件、是否保留值和刷新时机。仅加布局标签不需要新增 MC、MCE 或 IGMM 硬依赖。内部项若要同时从原版 MC 和增强界面隐藏，给每个内部项保留原生 `"Hidden"` 并加 `"MCE.Hidden=true"`。不要永久隐藏普通条件项，也不要在 cfg 存放秘密。

**[四环境回归](docs/guide-zh.md#compat)**　分别测试无 MC、仅原版 MC、MC + MCE、MC + IGMM。MCE 与 IGMM 互斥。使用同一业务 DLL，检查新建配置和旧配置重载。验证失效分支不影响运行、恢复后沿用保存值、预设和互斥只写一次，IGMM 草稿不改运行值。按环境分别留存配置差异、截图和实际读值。缺测要注明原因。

`MCE.SetIf=Preset=>Size=16` 在条件引用的配置发生变化且条件满足时写入同一 ConfigFile 的目标。目标支持 Id 或原始地址，值支持布尔、有限数字、枚举成员和带引号的字符串。一次性预设可重复声明多个目标。首次绑定、搜索、折叠不会触发写值。重新载入中实际变更的来源会参与计算。目标超范围、冲突、普通循环和 IGMM 运行中的延迟目标会跳过并告警。成对互斥使用 `MCE.SetIf=Primary=>Secondary=false` 和 `MCE.SetIf=Secondary=>Primary=false`，两个目标只接受这对规则，同帧最后打开的一方胜出。

仅用标签时，无管理器环境沿用普通配置。需要独立逻辑时将 [核心](src/ConfigLinkageCore.cs) 和 [运行时](src/ConfigLinkageRuntime.cs) 一起编入插件，引用 `ModConfigEnhance` 命名空间。绑定完毕后创建 `new ConfigLinkageRuntime(Config, message => Logger.LogWarning(message))`，在主线程 LateUpdate 调用 `Flush()`，销毁时调用 `Dispose()`。每个文件一个实例。管理器注册该文件时自动接管写值。业务读取用 `runtime.IsEffective(entry)` 或 `runtime.GetEffective(entry, fallback)`，直接读取 `entry.Value` 始终得到保存值。无需引用管理器 DLL。v1 作者可以继续使用原标签。

折叠状态保存在管理器的 `config-linkage-ui.json`。MCE 使用 `BepInEx/config/ModConfigEnhance/cache/`，IGMM 使用 `BepInEx/config/InGameModManager/data/runtime/`，沿用既有目录迁移回退规则。

完整样例位于 [Example](examples/ConfigLinkage/ConfigLinkageExample.cs)。在仓库根目录执行 `dotnet build examples/ConfigLinkage/ConfigLinkageExample.csproj -c Release` 即可编译，产物位于样例目录自己的 `bin`。样例使用独立 GUID，包含模式时长、跨分区、共用样式、高级项和原生隐藏项。

## English

### Example from the managers' own settings

IGMM has three pages for interface and language, mod management, and logs and advanced settings. MCE uses one page. Turning off the tree sidebar or log shortcut hides its child settings and preserves their values. Use the arrow beside a parent to collapse its children without changing the switch. IGMM initially folds Entry position and External manager. Search accepts display names and original keys.

Both projects use `MCE.Parent`, `MCE.ShowIf` and group tags in `src/ManagerSettings.cs`. Only the manager's own page assignments change. Configuration files, profiles and resets keep the original sections, keys and defaults. Other mods can use the tags below without referencing either manager.

### Page notifications and language

Amber marks a newly visible setting, yellow-green marks a disappearing one and cyan marks a value change. Highlights fade to a subtle tint. Rings beside other sections persist until the destination has loaded its rows and replayed the changes. Reverting a pending change cancels it. Playback never restores old configuration values.

Hover a relationship tag for the full name and condition. Select it to navigate across sections. Labels include an ellipsis within 18 Chinese or 16 English characters. Use +N to see the remaining links. On a controller use Y to enter, left or right to move, A to select and B to return.

Mark one string setting per file with `PEAK.Language`. Choices are `Game`, `Manager`, `中文`, `繁體中文` and `English`. An optional `Action<string>` in the same Tags array receives `zh-CN`, `zh-TW` or `en` on the main thread, and an empty string on teardown. Keep storage keys stable and fall back to the game language for Manager without a host. Vanilla ModConfig continues to show the original keys.

These optional strings in `ConfigDescription.Tags` leave storage keys, enum order and serialization intact.

- `PEAK.Bilingual` selects one language from “中文 (English)” titles, sections and groups. Put Chinese and English description text on separate lines.
- Use `PEAK.Label=名称|Name`, `PEAK.Section=界面|UI`, `PEAK.Group=外观|Appearance` and `PEAK.Description=说明|Description` for explicit text. The first vertical bar separates languages.
- `PEAK.Option.Hold=按住|Hold` labels the option and its default. Show original bypasses the labels. Standard ModConfig continues to expose the native settings.

When a setting appears, the manager reads its display name and applies the current translation. Expanding advanced groups, revealing conditional settings and showing search results use the same path. Empty names and placeholders such as `LOC: 0` fall back to the configuration key. Plugins can keep their original section and key names without refreshing labels themselves.

This source tree implements protocol **v2**. MCE and IGMM read ordinary strings in `ConfigDescription.Tags`. A plugin only needs its BepInEx reference. BepInEx continues to bind, load and save entries when a compatible manager is absent.

| Tag | Effect |
| --- | --- |
| `MCE.Id=ShowDistance` | Gives a setting a unique reference name within its plugin, including across original sections. |
| `MCE.ShowIf=expression`, `MCE.HideIf=expression` | ShowIf requires a true result. HideIf hides the entry on a true result. An entry with both tags must pass both rules to appear normally. |
| `MCE.EnableIf=expression`, `MCE.DisableIf=expression` | EnableIf requires a true result. DisableIf locks the entry on a true result, including the input, Default and Clear. |
| `MCE.Group=Colors` | Adds a group within the current display page. Language packs can translate the raw group title using `Colors` as the key. |
| `MCE.Advanced=true` | Adds an entry to a separate advanced foldout. The manager remembers its state per plugin, section and group. Foldouts start collapsed. |
| `MCE.Order=20` | Sorts entries in a group or the ungrouped list by signed 32-bit integer. Ties keep the original order. |

Only `MCE.SetIf` may repeat on one setting. A reference can be an Id or an exact original `[Section/Key]` address. Quote a part to include delimiters, as in `["Style/Local"/"Marker size"]`. An Id starts with an ASCII letter or underscore and can also contain digits, hyphens and periods, up to 64 characters. Tag names, Ids, raw names, enum members and string values are case-sensitive.

Write `Enabled`, `!Enabled` or `Enabled==true` for Boolean conditions. Parentheses and `!` bind before `&&`, then `||`. For example, use `PastelNames||(ShowDistance&&PastelDistance)`. Use `Mode==Hold` for enums and `Style!='Compact'` for strings. Within single or double quotes, escape that quote character or a backslash with a backslash. Numbers support `==`, `!=`, `<`, `<=`, `>` and `>=`, with an invariant decimal point. Expressions allow up to 1024 characters, 64 terms and 16 levels of nesting. A reference reads the source value directly. Its own visibility and enabled state have no effect on the result.

Duplicate Ids, unknown references, invalid rules and unrecognized protocol tags log one warning for the affected entry and fall back to the default visible, editable state. Native `"Hidden"` and the native ModConfig visibility rules still apply. Search expands matching advanced entries and displays matching conditionally hidden entries in a disabled state with the applicable rule. Clearing search restores the remembered foldouts.

### Dynamic layout in v2

Use `PEAK.Page=1. 常用设置|1. General` on each entry to organize existing settings without moving stored keys. Use the same pair throughout the page. The English half is its stable identity. References still use the original `[Section/Key]`. Retain `PEAK.Section` for older managers. Duplicate or malformed Page tags fall back to the original section.

For example, apply this tag to entries stored under Weather and Audio. Both appear on “1. General”. Conditions still use `[Weather/Enabled]`. Use a unique `MCE.Id` to identify a parent in another stored section.

- Use `MCE.Parent=Mode` with `MCE.ShowIf=Mode==Toggle`. Give Hold its own condition. Parent links inherit visibility and editability. Use an explicit condition for the parent's value. An Id wins over a group name. To join an existing unambiguous group in the same stored section under one parent by group name, omit Group. Only children on the same display page are indented. Other children inherit conditions on their own page. The hierarchy supports 16 levels. Indentation stops after two 24-unit steps.
- A child can omit Group or repeat the enclosing group key without creating another heading. Use a different key for a distinct subgroup. Advanced entries have a local count and fold state. When several branches share a group, use labels such as `PEAK.Group=场景加载|Scene loading` to identify each one. Reserve optional foldouts for groups worth collapsing.
- `MCE.Collapsible=true` adds a foldout to a named group or an ungrouped parent's children. Regular groups start open. `MCE.Advanced=true` creates a local foldout under the same parent and group. Folding preserves effectiveness. Put shared controls under a common ancestor with a combined condition.
- `MCE.Hidden=true` removes the entry and its linked descendants from the manager's list and search. Vanilla ModConfig does not honor v2 tags. Visibility changes preserve stored values. IGMM previews edited values while runtime consumers keep delivered values until activation. Inactive profile edits stay in the draft. Unloaded plugins retain raw editing when tags are unavailable.

### Assignments and standalone plugins

**Fallback rules.** Preserve original sections, keys, types, ranges and defaults. Use names that make sense in a flat list. Document units, conditions, retained values and update timing in `ConfigDescription`. Layout tags alone require no new hard dependency on MC, MCE or IGMM. To hide internal entries in both stock MC and enhanced menus, keep the native `"Hidden"` tag and add `"MCE.Hidden=true"` to each internal entry. Keep ordinary conditional entries accessible and secrets out of cfg files.

**[Four-environment regression checks](docs/guide-en.md#compat).** Test without MC, with stock MC only, with MC + MCE and with MC + IGMM. Never load MCE and IGMM together. Use the same mod DLL with fresh and existing configurations. Verify that inactive settings have no effect, reactivation uses saved values, presets and exclusions write once, and IGMM drafts leave live values unchanged. Record configuration differences, screenshots and effective values separately for each environment. Explain any missing tests.

`MCE.SetIf=Preset=>Size=16` assigns a literal to an Id or raw address in the same ConfigFile when a referenced setting changes and the condition holds. Use booleans, finite numbers, enum members or quoted strings. Repeat for multiple targets. Binding, searching and folding do not write. Changes during reload can trigger rules. Invalid ranges, conflicts, general cycles and deferred IGMM runtime targets are skipped with a warning. For two exclusive switches use only `MCE.SetIf=Primary=>Secondary=false` and `MCE.SetIf=Secondary=>Primary=false` on those targets. The last switch enabled in a batch wins.

For standalone behavior compile [the core](src/ConfigLinkageCore.cs) and [the runtime](src/ConfigLinkageRuntime.cs) into the plugin and import the `ModConfigEnhance` namespace. After all bindings create one `new ConfigLinkageRuntime(Config, message => Logger.LogWarning(message))` per file. Call `Flush()` from LateUpdate on the main thread and `Dispose()` on destruction. A registered manager takes over writes for that file. Use `runtime.IsEffective(entry)` or `runtime.GetEffective(entry, fallback)` for gameplay. Direct `entry.Value` reads still return stored values. No manager DLL reference is needed. Existing v1 tags remain supported.

The manager stores foldouts in its own `config-linkage-ui.json`. MCE uses `BepInEx/config/ModConfigEnhance/cache/` and IGMM uses `BepInEx/config/InGameModManager/data/runtime/` with its existing directory migration fallback.

The [complete example](examples/ConfigLinkage/ConfigLinkageExample.cs) uses a dedicated plugin GUID and covers toggle and hold durations, cross-section references, shared styles, advanced groups and a native hidden entry. Run `dotnet build examples/ConfigLinkage/ConfigLinkageExample.csproj -c Release` at the repository root to compile it into the example's own `bin` directory.
