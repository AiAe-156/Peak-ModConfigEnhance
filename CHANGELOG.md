# 更新日志 / Changelog

## 1.1.3

### 中文

#### 新增

- 新增设置联动。已适配的模组可按用途分页，开启功能后，相关选项和高级参数会在下方展开。
- 点击说明面板中的标签可跳转到关联设置。其他页面有变化时，侧栏会显示空心圆环，打开后可查看哪些选项出现、隐藏或改了值。
- 支持为已适配的模组单独选择语言。
- 切换预设后，相关设置会立即刷新，无需重新打开页面。
- 翻译工具支持按模组区分同名词条，可导入译文、合并个人翻译文件、查看冲突或撤销整理。
- 从概览点击齿轮可直接定位到对应模组。新建分组时会显示所属上级。
- 打开日志窗口时自动定位到最新一条。
- 滑块的调节精度会随数值范围变化，方便用手柄微调较小的数值。

#### 修复

- 修复了队友进出房间时，设置页或模组概览意外关闭的问题。
- 修复了部分侧栏分组显示不全，以及用鼠标或手柄切换选项时提示音重复播放的问题。
- 修复了部分兼容版本的 ModConfig 无法从概览跳转到设置页的问题。

### English

#### Added

- Supported mods can group settings by task and reveal related options when a feature is enabled. Advanced controls appear alongside the settings they affect.
- Select a tag in the description panel to jump to a related setting. A hollow ring in the sidebar marks pages with changes. Open one to see which settings appeared, disappeared or changed value.
- Choose a language for each supported mod.
- Applying a preset refreshes the affected settings without reopening the page.
- Give the same term different translations in different mods. Import translations, merge personal files, review conflicts or undo a merge.
- Select the gear in the overview to locate a mod in the sidebar. The new group dialog shows the parent group.
- The log window opens at the latest entry.
- Slider precision now adapts to the range, making small adjustments easier with a controller.

#### Fixed

- Fixed settings and the mod overview closing unexpectedly when players joined or left.
- Fixed incomplete sidebar groups and menu sounds playing twice when moving between options with a mouse or controller.
- Fixed the overview failing to open settings on some compatible versions of ModConfig.

## 1.1.1 — 2026-11-25

### 新增 / Added

- **双击 ` 打开日志窗口**：任何场景快速按两次反引号键（数字 1 左边）开关日志窗口，打字时不触发；可在「4. 诊断」里关掉或改键。
- **文件夹变动提醒**：在游戏外移动、改名或新建 `plugins` 里的文件夹后，模组概览会列出变动，由你勾选要同步的分组改动；不会自动套用，也不移动文件。整合包安装和更新带来的变化不提醒。
- **整合包可附带手柄组合预设**，你自己录的组合优先。

### 更改 / Changed

- **整合包更新保留你的分组**：整合包更新只覆盖它自带的分组，你自己建的分组和放进去的模组保留。旧分组首次启动时自动转换。
- **搜索支持拼音**：全拼、首字母、中文加拼音混输都能搜到；停止输入后才刷新，用输入法打字不再卡顿。
- **日志导出面板重做**：居中对话框，显示保存位置和导出进度，可用手柄操作；附带信息里的个人路径遮得更彻底。
- 「导出翻译」「查漏翻」显示各模组的条目统计；「查漏翻」也包括没有配置项的模组和已停用的模组。

### 修复 / Fixed

- 模组设置页「Everything」筛选下拉有时超出左栏。
- 在游戏里改的模组名称和译文，不会再被整合包更新冲掉。
- 整合包改名后不再出现两套分组，你放进去的模组和自建的分组都保留。
- 游戏内暂停菜单的设置页没有「模组概览」入口，模组设置页的「跳转到快捷键设置页」点了没反应。

---

- Added: **double-tap ` to open the log window** anywhere (the key left of 1); it does nothing while you type. Turn it off or change the key under `4. Diagnostics`.
- Added: **folder change notice**. After you move, rename or add folders under `plugins` outside the game, the overview lists the changes and lets you pick which group changes to apply; nothing is applied automatically and no file is moved. Changes from installing or updating a modpack are not reported.
- Added: **modpacks can ship controller combo presets**; your own combos win.
- Changed: **modpack updates keep your groups**. A pack update only overwrites the groups it ships; groups you created and the mods in them stay. Existing groups are converted on first launch.
- Changed: **pinyin search** (full pinyin, initials, or mixed with Chinese); results refresh after you stop typing, so typing with an IME no longer stutters.
- Changed: **redesigned log export panel**: a centred dialog showing the save location and progress, usable with a controller; personal paths in the attached information are masked more thoroughly.
- Changed: **Export translations** and **Untranslated** show per-mod entry counts; **Untranslated** also covers mods without config entries and disabled mods.
- Fixed: the **Everything** filter dropdown on the mod settings page could stick out past the sidebar.
- Fixed: names and translations you change in the game are no longer wiped by a modpack update.
- Fixed: renaming a modpack no longer leaves two sets of groups; your mods and your own groups are kept.
- Fixed: the in-game pause menu's settings page had no **Mod overview** entry, so **Go to keybindings** on the mod settings page did nothing there.

## 1.1.0 — 2026-11-16

### 新增 / Added

- **模组概览页**：游戏「设置」菜单里「模组设置」正下方新增「模组概览」按钮，分「模组列表」「快捷键设置」「模组设置」三个页签。
- **模组列表**：列出所有已安装的模组（含已停用的），悬停看完整依赖链；双击名称或简介可修改，各页面同步显示。
- **分组**：自己的显示分组，最多 3 层、可配颜色，模组列表、快捷键设置页和设置页侧栏共用；只用于显示，不移动任何文件夹。第一次打开可按 `plugins` 的文件夹结构一键生成。
- **日志窗口**：实时查看 BepInEx、游戏和自定义日志，可筛选、搜索，可看最近 3 次启动的历史日志，一键导出 ZIP（不含配置值，去掉个人路径）。其他模组可把自己的日志接进来（见 README「给模组作者」）。
- **快捷键设置页**：所有模组的快捷键集中一页，键盘 / 手柄两栏，录完立即写进该模组的配置；重复键会标出来，也包括与游戏自身操作相同的键。
- **手柄组合键**：只认键盘的快捷键也能录手柄键或组合键（最多 4 个），只在游戏中生效；先按住的键游戏仍会读到，只有最后一个键被屏蔽。
- 概览页两个页签的手柄操作已统一，详见 README。
- 模组设置页表头新增「跳转到快捷键设置页」按钮。
- **与 In-Game Mod Manager 同时安装时，本模组整个不加载**，只在日志里留一条警告。
- 新增的个人文件（分组、快捷键、手柄组合键、缓存）都在 `config\ModConfigEnhance\` 下，详见 README。

### 更改 / Changed

- **配色与版面**：设置页改为跟随游戏设置菜单的深蓝配色（原来是棕色），新增紫色主题（月亮按钮切换，装了 TimeTheme 可夜里自动变紫）；版面更紧凑，一屏看到更多模组和选项；每个选项旁显示默认值；快捷键重复改为角标，可跳到对方。
- **搜索与下拉**：搜索也匹配模组名、分区名、配置键名和说明；选项不超过 12 个的下拉框改为紧凑小列表。
- **手柄（设置页）**：文本框按 A 才开始输入，Steam 大屏幕 / Deck 下弹出屏幕键盘；右摇杆滚动选项；焦点框更清楚，焦点移动有轻微提示音；进入右栏时不再落在「默认」按钮上，避免误重置。
- **翻译改由本模组自己完成，不再依赖 XUnity AutoTranslator**（依赖列表已移除）：「显示原文 / 显示译文」「重载翻译」「补漏翻」始终可用；语言文件新增正则规则 `r:"正则"=译文`；旧版语言文件缺新词条时不再回落成英文。
- 依赖的 PEAKLib.UI 升到 1.7.2。

### 修复 / Fixed

- 适配 PEAK 3.1.0：小数参数不再显示成整数，输入时小数点不再被吞掉。
- 内建语言文件被清空或只剩注释时改用内置译文，不再导致语言应用失败。
- 从暂停菜单先进入设置页时，纸面抖动不再失效；原文以反斜杠结尾时，语言文件的转义不再出错。

### 移除 / Removed

- 选项「经典棕色配色」，由「配色主题」取代。
- 选项「Switch XUnity language with the language file」「Disable XUnity machine translation」；本模组不再改动 XUnity 的任何设置。**以前被清空的机翻端点不会自动恢复**，需要请自行填回。旧版写进 XUnity 词典目录的 `ModConfigEnhance_<码>.txt` 会一次性移到 `language\_xunity-mirror-backup_<日期>\`。

---

- **New Mod overview page**: a **Mod overview** button right below **Mod Settings** in the game's Settings menu, with **Mod list**, **Keybindings** and **Mod Settings** tabs.
- **Mod list**: every installed mod, disabled ones included, with the full dependency chain on hover; double-click a name or description to change it, and every page shows the change.
- **Groups**: your own display groups, up to 3 levels with colours, shared by the mod list, the keybindings page and the settings page sidebar; display-only, never moves a folder. The first time, groups can be built in one click from your `plugins` folder layout.
- **Log window**: live BepInEx, game and custom logs with filters and search, the logs of the last 3 launches, and a one-click ZIP export (no config values, personal paths removed). Other mods can plug their own logs in (see "For mod authors" in the README).
- **Keybindings page**: every mod's keybinds on one page, keyboard and controller columns; a recorded key is written to the mod's config at once; duplicates are flagged, including keys the game itself uses.
- **Controller combos**: keyboard-only keybinds can get a controller button or combo (up to 4), in game only; the buttons held first still reach the game, only the last one is blocked.
- Controller controls on the overview page are the same on both tabs; see the README.
- A **Go to keybindings** button in the mod settings page header.
- **When In-Game Mod Manager is installed too, this mod does not load at all** and leaves one warning in the log.
- New personal files (groups, keybindings, controller combos, cache) all live in `config\ModConfigEnhance\`; see the README.
- Changed: **colours and layout**. The settings page follows the game's dark-blue settings colours (it used to be brown); a purple theme is added (moon button; with TimeTheme it can turn purple at night); the layout is tighter so more mods and options fit on screen; each option shows its default value; duplicate keybinds get a badge that jumps to the other option.
- Changed: **search and dropdowns**. Search also matches mod names, section names, config keys and descriptions; dropdowns with up to 12 choices open as a compact list.
- Changed: **controller on the settings page**. A text box starts typing on A, with the Steam on-screen keyboard on Big Picture / Deck; the right stick scrolls the options; the focus frame is clearer and moving it plays a soft click; entering the right panel no longer lands on **Default**, so a press of A can't reset a value by accident.
- Changed: **translation is now done by this mod itself, and XUnity AutoTranslator is no longer needed** (removed from the dependency list). **Show original / translated**, **Reload texts** and **Untranslated** are always available; language files accept regex rules `r:"regex"=translation`; a language file from an older version no longer falls back to English for new entries.
- Changed: the PEAKLib.UI dependency is now 1.7.2.
- Fixed: PEAK 3.1.0 support — decimal parameters no longer show as whole numbers, and typing a decimal point no longer gets swallowed.
- Fixed: an empty or comment-only built-in language file now falls back to the built-in texts instead of failing.
- Fixed: the paper wobble no longer stays off when the settings page is first opened from the pause menu; line escaping in language files when an original text ends with a backslash.
- Removed: the **Classic brown colours** option, replaced by **Colour theme**.
- Removed: the options **Switch XUnity language with the language file** and **Disable XUnity machine translation**; this mod no longer changes any XUnity setting. An endpoint emptied by an older version is **not** restored automatically; fill it in again if you want it back. Dictionaries older versions wrote into XUnity's folder (`ModConfigEnhance_<code>.txt`) are moved once into `language\_xunity-mirror-backup_<date>\`.

## 1.0.2 — 2026-09-18

### 修复 / Fixed

- 依赖列表里的 XUnity AutoTranslator 换成仍在维护的 `RTLC-XUnity_AutoTranslator-5.6.11`；1.0.1 写的 `Hayrizan-XUnity_AutoTranslator-5.6.1` 在 Thunderstore 上已标记弃用。两个包里的插件本体都是 XUnity 5.6.1，本模组的反射对接不受影响，已装 XUnity 的用户无需操作。

---

- The XUnity AutoTranslator dependency now points at the maintained `RTLC-XUnity_AutoTranslator-5.6.11`; the `Hayrizan-XUnity_AutoTranslator-5.6.1` listed in 1.0.1 is marked deprecated on Thunderstore. Both packages ship the same XUnity 5.6.1 plugin, so the reflection bridge is unaffected and existing installs need no action.

## 1.0.1 — 2026-09-18

### 更改 / Changed

- XUnity AutoTranslator 列入依赖（`Hayrizan-XUnity_AutoTranslator-5.6.1`）：只是让模组管理器一起装上，不装也不会出问题——翻译工具（补漏翻 / 显示原文 / 词典镜像）置灰，其余功能照常。
- 「Disable XUnity machine translation」默认改为**开启**：装有 XUnity 时每次启动清空它的机翻端点（`AutoTranslatorConfig.ini` 的 `Endpoint` / `FallbackEndpoint`），并清空各语言目录的机翻缓存 `_AutoGeneratedTranslations*.txt`（每个文件旁留一份 `.bak`）。依赖在线机翻的话请在首次启动前把它关掉。README 与生成的 readme.md 新增「本模组会改动 XUnity AutoTranslator 的一项设置」一节，cfg 选项说明同步。

---

- XUnity AutoTranslator added to the dependency list (`Hayrizan-XUnity_AutoTranslator-5.6.1`) so the mod manager installs it alongside; nothing breaks without it — the translation tools (Untranslated / Show original / dictionary mirroring) are greyed out, everything else works.
- "Disable XUnity machine translation" is now **on by default**: with XUnity installed, every startup empties its machine-translation endpoints (`Endpoint` / `FallbackEndpoint` in `AutoTranslatorConfig.ini`) and the `_AutoGeneratedTranslations*.txt` caches in every language folder (a one-time `.bak` copy is kept). Turn it off before the first launch if you rely on live machine translation. README and the generated readme.md gained a "This mod changes an XUnity AutoTranslator setting" section; the cfg description was updated to match.
