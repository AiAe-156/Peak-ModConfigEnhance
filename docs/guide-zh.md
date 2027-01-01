<a id="overview"></a>

[MCE 首页](../README.md#中文说明) · **简体中文** / [English](guide-en.md)　　[接入步骤](#setup) · [完整示例](../examples/ConfigLinkage/ConfigLinkageExample.cs) · [回退与验收](#compat) · [接入速查](#reference)

# MCE 与 IGMM 模组接入指南

你可以为 PEAK 模组添加**配置联动、多语言显示和独立日志**。三项功能可以单独使用，也可以组合使用。

| 功能 | 它能做什么 | 接入示例 |
| --- | --- | --- |
| [配置联动](#effects) | 让选项随开关或模式变化，支持分组、禁用、跨页定位和自动改值。 | [开关与滑块](#start) |
| [多语言显示](#translations) | 为同一配置提供多种语言的标题、说明和选项，保留原来的配置键。 | [语言选择器](#language) |
| [独立日志](#log-window) | 把模组自己的文件或事件记录接入游戏内日志窗口，方便玩家单独查看。 | [注册日志源](#logs) |

**配置标签和日志 API 有什么区别？** 标签写在 BepInEx 配置项上，告诉管理器哪些选项有关联、文字怎么显示。日志 API 是一组注册方法，供模组把已有的日志交给管理器展示。

<a id="setup"></a>
## 如何接入

玩家启用 MCE 或 IGMM 其中一个即可，模组无需引用管理器 DLL。以下配置示例使用联动协议 v2。已有配置请保留分区、键、范围、默认值和其他标签。

[开关联动](#start) · [模式切换](#modes) · [分组与跨页](#groups) · [自动改值](#writes) · [多语言](#language) · [日志 API](#logs) · [构建示例](#example)

<a id="start"></a>
### 01　让开关控制滑块

关闭“天气效果”时，“降雨强度”原位收起，“环境音效”上移。重新打开后，强度仍是玩家设置的 **65**，默认值为 **80**。

![关闭天气效果后，降雨强度原位收起，环境音效上移。重新打开后强度仍为 65。](images/weather-zh.gif)

[查看静态图](images/weather-zh.png)　设置界面来自双语教学预览，日志窗口为游戏实拍。

在文件顶部添加 `using BepInEx.Configuration;`。把以下三项放入插件的 `Awake()`，或把相应标签追加到已有的 `ConfigDescription` 末尾。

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

- **谁控制**　`MCE.Id=Weather` 给开关一个固定名称。即使界面换了语言，条件也能找到它。
- **排在哪里**　`MCE.Parent=Weather` 把滑块缩进到开关下。父项本身被隐藏或禁用时，子项跟随。
- **什么时候显示**　`MCE.ShowIf=Weather` 读取开关的布尔值。只写 `Parent` 无法表达开关关掉时要隐藏。

**在模组里应用雨量**　如果需要在 `Awake()` 外使用这两项，把 `weather` 和 `intensity` 保存为字段。计算雨量时读取 `weather.Value ? intensity.Value : 0`。隐藏滑块只会改变界面，直接读取 `intensity.Value` 仍然得到 65。

**试一下**　关掉天气效果，搜索“降雨强度”。条件隐藏项可以作为灰色结果出现，附带条件。清空搜索后恢复原布局。要从列表和搜索中永久移除内部项，可用 `MCE.Hidden=true`。原版 ModConfig 不保证隐藏，敏感信息不要放在这里。

<a id="modes"></a>
### 02　用枚举切换参数

在类里声明 `private enum DisplayMode { AlwaysOn, Toggle, Hold }`。在 `Awake()` 绑定下列选项。这里三种模式都会用到快捷键，所以它独立于模式分支。

用枚举原名 `Mode==Hold` 写条件。旧项目无法加 Id 时，可以精确引用 `[Display/Display mode]==Hold`。切换模式后，原来的两个时长分别保留。

<details>
<summary>查看 C# 示例 · 三种模式、两个时长和一个共用快捷键</summary>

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
### 03　组合条件、分组和跨页导航

保留旧配置文件时，可为每项添加 `PEAK.Page=1. 常用设置|1. General`。相同页面使用相同的中英文对，英文部分用作稳定的页面标识。`PEAK.Section` 继续提供原分区的译名。旧管理器和原版 ModConfig 仍使用原分区，条件里的 `[Section/Key]` 也保持原样。

让头顶标记和边缘标记各自拥有一个 Id。共用的样式项写 `MCE.ShowIf=Overhead||Edge`，任意一项开启就显示。给需要锁定的行加 `MCE.DisableIf=Privacy`。管理器从这些条件生成[跨页关联标签](#links)，无需手动注册导航按钮。

`MCE.Group` 给同一显示页的选项分组，`Order` 越小越靠前。普通组需要手动折叠时，加 `MCE.Collapsible=true`。`Advanced` 只收起本组微调项，折叠不改变生效状态。最后一项隐藏后，空组也会收起。

先列出功能组、主开关、子项和低频微调项。以完整示例的预设控制为例，给主开关写 `MCE.Group=Preset controls` 和 `MCE.Id=Master`，给下属选项写 `MCE.Parent=Master` 和 `MCE.ShowIf=Master`。只出现一个功能标题。子项沿用同名组时也能得到这个布局。独立生效的快捷键留在分支外。

单项组一般不需要折叠。高级入口上的数字表示当前可见的配置数量。多个分支都有微调项时，分别写清分支名称。视觉缩进最多两层，更深的父子条件仍会生效。

<details>
<summary>查看 C# 示例 · 两个分区共用一组样式设置</summary>

为方便阅读条件，这段代码省略了[翻译标签](#language)。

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

**避免误藏**　把缩放调至 1.75，再打开隐私模式。样式、缩放及其默认按钮应一起禁用，手柄也不能改值。把缩放降到 1.5 以下前先关闭隐私模式，此时间距行和空的高级分组会消失。想让隐私模式同时锁定间距，可给它也加 `MCE.DisableIf=Privacy`。

**找不到父项时**　上例的三个样式选项显示在“标记外观”页，存盘位置仍为 Style。跨原始分区请用唯一 Id 指定父项。用组名寻找父项时，只能匹配同一原始分区内、父级一致的组。跨页会继承条件，只有同页才缩进。

<a id="writes"></a>
### 04　用 SetIf 让两个开关互相关闭

“打开主通道就关闭备用通道”需要写入另一个配置值。给两个布尔项各写一条反向规则。

| 操作 | 主通道 | 备用通道 |
| --- | --- | --- |
| 初始 | 关 | 关 |
| 打开主通道 | 开 | 关 |
| 再打开备用通道 | 关 | 开 |

这对规则允许全关。同一帧内最后开启的一项胜出。若要求始终选中一个，用第 02 节的枚举更直接。

<details>
<summary>查看 C# 示例 · 成对互斥规则</summary>

```csharp
Config.Bind("Layout", "Primary", false,
    new ConfigDescription("Turn off Secondary.", null,
        "MCE.Id=Primary", "MCE.SetIf=Primary=>Secondary=false"));
Config.Bind("Layout", "Secondary", false,
    new ConfigDescription("Turn off Primary.", null,
        "MCE.Id=Secondary", "MCE.SetIf=Secondary=>Primary=false"));
```

</details>

`MCE.SetIf=Preset=>Size=16` 在来源变化且条件满足时写入同一配置文件的目标。可以重复声明不同目标。首次绑定、搜索和折叠不会触发写值。冲突、普通循环、超范围赋值和 IGMM 运行中的延迟目标会跳过并告警。业务逻辑依赖此行为时，请看[无管理器兼容](#compat)。

<a id="language"></a>
### 05　翻译选项并添加语言选择器

第 02 节通过 `PEAK.Option.Hold=按住|Hold` 翻译枚举的显示值及默认值，存盘仍是 `Hold`。只需跟随管理器时，使用成对的文字标签即可。需要让玩家为本模组单独选择语言时，每个配置文件加一个选择器。

```csharp
Config.Bind("General", "Language", "Manager",
    new ConfigDescription("Language for this mod.",
        new AcceptableValueList<string>("Game", "Manager", "中文", "繁體中文", "English"),
        "PEAK.Language", "PEAK.Label=界面语言|Language",
        "PEAK.Section=通用|General",
        "PEAK.Description=仅影响本模组。|Applies to this mod only."));
```

`Game` 跟随游戏，`Manager` 跟随管理器。若模组还有自己的 HUD，可在同一标签数组放一个 `Action<string>`。它在主线程收到 `zh-CN`、`zh-TW`、`en`，管理器释放时收到空串。没有宿主时由模组读取选择器，`Manager` 可回退到游戏语言。不要在回调里重建配置或改写键名。

<a id="logs"></a>
### 06　用日志 API 注册独立来源

按模组已有的数据选择一种注册方式。在[自定义日志窗口](#log-window)检查来源，避免把同一条日志重复转发。

| 已有数据 | `MceLogApi` 方法 | 还要传什么 |
| --- | --- | --- |
| 专用文件 | `RegisterFile` | 可公开的文件绝对路径 |
| 带行号的文本 | `RegisterTextSnapshot` | 返回 `IReadOnlyDictionary<long,string>` 的函数和返回世代字符串的函数 |
| 结构化记录 | `RegisterSnapshot` | 返回 `IReadOnlyList<MceLogRecord>` 的函数 |
| 持续产生的事件 | `CreateChannel` | 容量，默认 2,000，上限 10,000。对返回通道调用 `Write(record)` |

前三个参数依次是自己的插件 GUID、稳定的来源 ID、显示名。反射调用 `CreateChannel` 要显式传第四个参数。使用宿主程序集中的记录类型，后台回调只返回线程安全的副本，避免调用 Unity。文本行号在同一世代递增，清空后更换世代。

<details>
<summary>展开可复制的 C# 示例 · 将现有 events.log 注册给唯一启用的宿主</summary>

示例只依赖 `using BepInEx;`。把成员放进插件类，已有 `Start` 或 `OnDestroy` 时合并方法体。将路径换成插件实际维护的文件。示例遇到缺少 `IsActive` 的旧宿主会保留原日志并跳过注册。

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

**第一次写日志才创建文件？** 在主线程写完第一条并关闭或刷新文件后，再调一次 `TryRegisterLog()`。它会跳过已注册的来源。更换日志路径或重建来源时先调用 `_logSource?.Dispose()`，再将它设为 `null` 并重新注册。同一 GUID 和来源 ID 可以复用。已开始的回调可能仍在运行，返回独立副本。

**快照如何编号？** 同一批记录使用同一个 `Epoch`，按 `Sequence` 递增返回，例如 1、2、3。修订第 2 条时保留编号，新增的下一条用 4。清空或重建缓冲区时换一个新的 `Epoch`，再从 1 开始。全部填 0 会把多条事件当作同一条。若可能在读取时清空，优先用一次复制编号和内容的结构化快照，或让 `CreateChannel` 自动编号。

**导出前考虑隐私。** 文件会暴露原始内容。若含聊天、玩家标识或个人路径，优先使用脱敏快照。插件销毁或重新注册前释放返回对象，避免重复来源。

<a id="effects"></a>
## 更多效果图

### 切换模式时只显示有用的参数

从“切换”改为“按住”，时长设置随之替换。两个时长各自保存，三种模式都能使用快捷键。

![按住模式只显示松手保持时长，快捷键仍然可见。](images/modes-zh.png)

| 选择 | 玩家看到的时长行 | 快捷键 |
| --- | --- | --- |
| 常显 | 无 | 保留 |
| 切换 | 切换显示时长 | 保留 |
| 按住 | 松手保持时长 | 保留 |

[接入模式切换](#modes) · [让两个开关互相关闭](#writes)

### 共用设置、禁用和高级分组

头顶和边缘标记共用一组样式。只要还有一种标记开启，样式组就保留。下图开启了隐私模式，玩家能看见样式和缩放，无法改动或重置它们。缩放达到 1.5 后，高级组才会出现“大标记间距”。

![隐私模式下标记样式和缩放置灰。缩放达到 1.75 时，高级组中的间距仍可调。](images/groups-zh.png)

**怎么选**　当前模式用不到的选项可以隐藏。需要让玩家知道当前值时用禁用。仍在生效、很少调整的参数适合折叠。三者都会保留原值，只有明确的改值规则才会写入其他选项。

[接入分组和禁用](#groups)

<a id="links"></a>
### 跨页查看关联项

悬停“头顶标记”，说明框列出它影响的三个选项。点“样式 · 标记缩放”可以跳到另一页，目标项的“受控于”标签可以带玩家返回。

![在可见性页查看头顶标记，说明框列出样式页的三个关联项。](images/links-zh.png)

边缘标记关闭时，再关掉头顶标记，“样式”页旁会出现空心圆环。打开该页后，管理器等逐行载入结束，再回放变化。查看前反向操作可以抵消提示。

- 橙黄表示新增，黄绿表示隐藏，青蓝表示改值。
- 悬停标签可查看完整条件，展开 `+N` 查看剩余项。手柄按 **Y** 进入关联条，左右选择，**A** 确认，**B** 返回。

[用同一组条件生成关联标签](#groups)

<a id="translations"></a>
### 同一设置的两种语言

切换语言后，标题、选项和默认值一起变化。图中的“按住”和“Hold”对应同一个枚举值，切换语言不会改动玩家设置的时长或快捷键。

| 简体中文 | English |
| --- | --- |
| ![按住、松手保持时长和快捷键](images/modes-zh.png) | ![Hold、Hold seconds 和 Shortcut](images/modes-en.png) |

[接入多语言显示](#language)

<a id="log-window"></a>
### 在游戏内查看独立日志

玩家打开“运行日志 → 自定义日志”，就能选择模组注册的来源，再按关键字或等级筛选。只有普通启动提示和报错时，现有的 BepInEx 日志就够用。

![游戏内运行日志窗口。顶部的自定义日志按钮用于选择模组独立来源。](../图片/log-window-zh.jpg)

[选择日志接口并注册来源](#logs)

<a id="compat"></a>
## 兼容性与验证

| 玩家环境 | 作者应保证的行为 |
| --- | --- |
| 无 ModConfig（MC） | 保留 BepInEx 和模组必要前置。游戏中没有 MC 设置入口。退出后编辑 `BepInEx/config/` 下的模组 cfg，重启后验证效果。 |
| 仅原版 MC | 按原始分区展示。条件项和高级项可能同时可见。玩家可以预先修改暂不生效的参数。 |
| MC + MCE（v2） | 检查分页、缩进、条件显隐、置灰、搜索和高级折叠。恢复显示后保留原值。 |
| MC + IGMM（v2） | 重复 MCE 的检查。编辑方案只改草稿，取消后运行值不变，应用后按约定时机生效。 |
| 旧版管理器 | 新标签可能被忽略或产生警告，保留原始键名和清晰的说明。 |
| 宿主未激活、初始化失败或同时检测到多个不明确的实例 | 继续原有功能和日志，跳过可选注册。 |

### 让原版配置也能独立使用

MCE 和 IGMM 都需要 MC，两者分开测试。只为增强布局添加标签时，保留普通的 `Config.Bind`，不要新增这三者的硬依赖。检查发布清单、插件依赖和启动代码。如果模组本来就需要 MC，明确写出最低要求和不支持的环境。

- **按平铺列表命名。** 新设置按用途分区，相关项放在一起。“右侧边距（像素）”脱离父项也能看懂。保留旧 Section、Key、类型、范围和默认值。用 `ConfigDescription` 补充条件、单位、保留值和生效时机，按支持的语言提供说明。检查原版界面和 cfg 注释。
- **在读取处判断条件。** 检查实际使用参数的代码、快捷键、缓存和重载路径。关闭天气时有效雨量为 0，保存的强度仍可为 65。折叠高级区不会停用功能。
- **区分内部项和条件项。** 内部项需要在两种界面都隐藏时，保留已有标签并加入原版 MC 的 `"Hidden"` 和 `"MCE.Hidden=true"`，在列表和搜索中验证。普通条件项不要永久隐藏。隐藏不保护 cfg 内容。
- **预设和互斥只执行一次。** 业务依赖自动改值时，使用下述独立运行时或等效逻辑。宿主接管后停止重复写入。单独处理手改 cfg 的冲突和重载，首次绑定不会触发 `SetIf`。

只做界面联动无需检测宿主。日志对接可查询 `ModConfigEnhance.Plugin.IsActive` 和 `MceLogApi.ApiVersion`，并检查方法签名。不要用插件版本号推断接口。

**没有管理器也要执行改值规则时**，将同一版本的 [解析核心](../src/ConfigLinkageCore.cs) 和 [运行时](../src/ConfigLinkageRuntime.cs) 编入插件，引入 `ModConfigEnhance` 命名空间。每个 `ConfigFile` 绑定完成后创建一个 `ConfigLinkageRuntime`，主线程 `LateUpdate` 调 `Flush()`，销毁时 `Dispose()`。兼容宿主注册该文件后接管写值。用 `IsEffective(entry)` 或 `GetEffective(entry, fallback)` 查询生效值。生命周期代码见[完整插件](../examples/ConfigLinkage/ConfigLinkageExample.cs)。

<a id="example"></a>
### 构建完整示例

下载包含 [示例项目](../examples/ConfigLinkage/ConfigLinkageExample.csproj) 和 `src` 的同一份源码。使用支持 C# 12 的 .NET SDK，在 MCE 仓库根目录执行下列命令。将路径换成已装 BepInEx 的 PEAK 根目录，保留末尾的斜杠。

```powershell
dotnet build examples/ConfigLinkage/ConfigLinkageExample.csproj -c Release "-p:GameDir=D:/Games/PEAK/"
```

产物为 `examples/ConfigLinkage/bin/Release/netstandard2.1/ConfigLinkageExample.dll`，构建不会自动安装。插件模拟显示模式、标记样式和预设，不会生成真实游戏标记。天气开关是本指南的独立小例子。

**四环境回归**　每次新增或修改联动，用同一份业务 DLL、相同语言和必要前置准备四个独立环境。装 MC 的三组使用同一构建。先从空配置启动，再分别载入同一份带非默认值的旧 cfg，核对原始键、类型、范围、默认值和保存值，检查缺项或重复项。

1. 用第 01 节的天气示例验证读值。强度设为 65，关闭天气，确认实际雨量为 0。保持关闭，在 MC 或 cfg 中把强度改为 37，重载或重启后雨量仍为 0。重新开启后应为 37。增强界面中可先在开启时设为 37，再关闭并重启。
2. 对实际模组逐个切换模式，检查快捷键、焦点、搜索与清空、恢复默认和方案切换。测试预设、互斥时记录写入次数。通过实际效果或读值日志确认生效，截图只能证明显示。
3. 每组分别记录加载版本、DLL 哈希、配置差异、截图和生效证据。标明通过（PASS）、失败（FAIL，附复现步骤）或缺测（BLOCKED，附原因）。一组通过不能代替另一组。

<a id="reference"></a>
## 接入速查

| 用途 | 写法或入口 |
| --- | --- |
| 引用 | `MCE.Id=Weather`、`[Weather/Enabled]`。在同一文件内可跨分区。 |
| 显隐 | `MCE.ShowIf=Weather`、`MCE.HideIf=Privacy` |
| 可编辑性 | `MCE.EnableIf=Weather`、`MCE.DisableIf=Privacy` |
| 显示分页 | `PEAK.Page=标记外观\|Marker appearance`，不改变存盘地址 |
| 层级与分组 | `MCE.Parent=Weather`、`MCE.Group=Markers`、`MCE.Order=10` |
| 折叠与永久隐藏 | `MCE.Collapsible=true`、`MCE.Advanced=true`、`MCE.Hidden=true` |
| 改值 | `MCE.SetIf=Preset=>Size=16`，允许多条 |
| 翻译 | `PEAK.Label`、`PEAK.Section`、`PEAK.Group`、`PEAK.Description`、`PEAK.Option.<原值>` 使用 `中文\|English` 配对 |
| 双语原文 | `PEAK.Bilingual` 识别“中文 (English)”和分行说明 |
| 语言 | `PEAK.Language` 与可选 `Action<string>` |
| 宿主与日志 | `ModConfigEnhance.Plugin.IsActive` · [日志 API v1](#logs) |

条件支持 `!`、`&&`、`||`、括号、`==`、`!=` 及数字大小比较。字符串写 `Style=='Compact'`。标识符、键名和值区分大小写。重复 Id、未知引用或错误表达式通常会告警一次，出错项回退到可编辑状态，原有永久隐藏限制仍生效。更多语法与边界见[协议参考](../CONFIG-LINKAGE.md)。

[回到功能一览](#overview) · [查看英文版](guide-en.md) · [返回 README](../README.md#中文说明)
