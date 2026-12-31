#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ModConfigEnhance.Overview;

/// <summary>
/// 1.1.1.a（用户 2026-11-20 要求）：快速连按两次 `（反引号，可在快捷键设置页改键）开关日志窗口，任何场景都可用。
///   · 读键用旧 Input（<c>Input.GetKeyDown</c>）：打字保护（TypingGuard）在输入框聚焦时会让它返回「没按」，手柄组合键也注入到这里。
///   · 不触发：任何 TMP / 旧版输入框聚焦中、PeakTextChat 聊天框正在输入、快捷键设置页正在录键。
///   · 打开：模组概览页开着且没有别的对话框 → 与工具行「日志」钮同一入口 <see cref="LogWindow.Open"/>（页面的仓库与模组清单）；
///     其余场景（主菜单、机场、局内、暂停菜单、模组设置页）→ 自建一块覆盖画布（<see cref="LogOverlayHost"/>）当对话框父级，
///     仍调用同一个 <see cref="LogWindow.Open"/>，不另写第二套日志窗口。
///   · 已开着时同一手势关闭。与 IGMM 同装时 MCE 整个不加载（Plugin.Awake），这里天然只有一边响应。
/// </summary>
internal static class LogHotkey
{
    private static bool _installed;
    internal static void Install(Harmony harmony)
    {
        if (_installed) return;
        _installed = true;
        var host = new GameObject("MCE_LogHotkey");
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.hideFlags = HideFlags.HideAndDontSave;
        host.AddComponent<Driver>();
        LogOverlayHost.InstallPatches(harmony);
        Plugin.Log.LogInfo($"[日志快捷键] 已启用：快速连按两次 {Plugin.LogHotkeyKey.Value}（间隔 {LogHotkeyTap.ClampInterval(Plugin.LogHotkeyInterval.Value):0.##} 秒）开关日志窗口；开关：{(Plugin.LogHotkeyEnabled.Value ? "开" : "关")}。");
    }

    internal sealed class Driver : MonoBehaviour
    {
        private readonly LogHotkeyTap _tap = new();
        private void Update()
        {
            if (!Plugin.LogHotkeyEnabled.Value) return;
            KeyCode key = Plugin.LogHotkeyKey.Value;
            if (key == KeyCode.None || !Input.GetKeyDown(key)) return; // 平时每帧只到这里，不分配内存
            if (Blocked(out string reason))
            {
                _tap.Reset();
                Plugin.Log.LogDebug("[日志快捷键] 忽略：" + reason);
                return;
            }

            if (!_tap.Press(Time.unscaledTimeAsDouble, Plugin.LogHotkeyInterval.Value)) return;
            try { Toggle(); }
            catch (Exception ex) { Plugin.Log.LogError("[日志快捷键] 开关日志窗口失败：" + ex); }
        }
    }

    /// <summary>正在打字 / 聊天 / 录键时不算数。</summary>
    private static bool Blocked(out string reason)
    {
        reason = "";
        if (TypingGuard.Active || TypingGuard.FieldFocusedNow()) { reason = "输入框聚焦"; return true; }
        var eventSystem = EventSystem.current;
        GameObject? selected = eventSystem != null ? eventSystem.currentSelectedGameObject : null;
        if (selected != null)
        {
            var legacy = selected.GetComponent<InputField>();
            if (legacy != null && legacy.isFocused) { reason = "输入框聚焦"; return true; }
        }

        if (ChatTyping()) { reason = "聊天框输入中"; return true; }
        var page = ActivePage();
        if (page != null && page.IsRecording) { reason = "快捷键设置页录键中"; return true; }
        if (OverviewHotkeyView.ComboRecordingActive) { reason = "手柄组合键录制中"; return true; }
        return false;
    }

    // PeakTextChat（BepInEx 插件 com.borealityy.peaktextchat）：IMGUI 模式下输入不经过 TMP 输入框，读它自己的 isBlockingInput。
    private static bool _chatResolved;
    private static FieldInfo? _chatInstance, _chatBlocking;
    private static bool ChatTyping()
    {
        try
        {
            if (!_chatResolved)
            {
                _chatResolved = true;
                if (Chainloader.PluginInfos.ContainsKey("com.borealityy.peaktextchat"))
                {
                    var type = AccessTools.TypeByName("PeakTextChat.TextChatDisplay");
                    _chatInstance = type != null ? AccessTools.Field(type, "instance") : null;
                    _chatBlocking = type != null ? AccessTools.Field(type, "isBlockingInput") : null;
                }
            }

            if (_chatInstance == null || _chatBlocking == null) return false;
            var display = _chatInstance.GetValue(null) as UnityEngine.Object;
            return display != null && _chatBlocking.GetValue(display) is bool typing && typing;
        }
        catch (Exception ex)
        {
            _chatInstance = null; _chatBlocking = null;
            Plugin.Log.LogDebug("[日志快捷键] 读取聊天框状态失败，之后不再检查：" + ex.Message);
            return false;
        }
    }

    private static OverviewPage? ActivePage()
    {
        var parent = OverviewUi.ModalParent;
        if (parent == null) return null;
        var page = parent.GetComponent<OverviewPage>();
        return page != null && page.isActiveAndEnabled ? page : null;
    }

    private static void Toggle()
    {
        var current = LogWindow.Current;
        if (current != null)
        {
            if (LogOverlayHost.Owns(current)) LogOverlayHost.CloseAll();
            else OverviewUi.CloseModal();
            Plugin.Log.LogInfo("[日志快捷键] 已关闭日志窗口。");
            return;
        }

        var page = ActivePage();
        if (page != null)
        {
            // 概览页上已经开着别的对话框（分组编辑、确认框、菜单……）：不覆盖它，免得丢掉未保存的编辑。
            if (!page.IsBound || OverviewUi.HasModal || OverviewGroupEditor.AnyOpen || WindowPopover.AnyOpen || ModConfigDropdownHost.AnyOpen)
            {
                Plugin.Log.LogInfo("[日志快捷键] 概览页上有其他对话框或页面还在加载，这次不打开日志窗口。");
                return;
            }

            LogWindow.Open(page.Repository, page.Mods);
            Plugin.Log.LogInfo("[日志快捷键] 已在模组概览页上打开日志窗口。");
            return;
        }

        if (OverviewUi.ModalParent != null || OverviewUi.HasModal)
        {
            Plugin.Log.LogInfo("[日志快捷键] 另有对话框占用，这次不打开日志窗口。");
            return;
        }

        LogOverlayHost.OpenOverlay();
    }
}

/// <summary>
/// 1.1.1.a：没有模组概览页时日志窗口的父级。一块屏幕覆盖画布（排序 30000，返回保护提示在 32000 之上），
/// 打开期间把 <see cref="OverviewUi.ModalParent"/> 指向它，关闭后还原（同设置页紧凑下拉 ModConfigDropdownHost 的换父级做法）。
/// 同对象上挂一个游戏的 <see cref="MenuWindow"/>：开着时显示鼠标、挡住角色操作（GUIManager 按 AllActiveWindows 判断）。
/// 返回：键盘 Esc / 手柄 B 由本对象处理；游戏自己的暂停（局内 Esc）、暂停菜单与主菜单的返回在补丁里拦下改成「关日志窗口这一层」，
/// 同一帧只处理一次。窗口关掉（关闭钮 / 再次双击 / 返回）后整块画布销毁。
/// </summary>
internal sealed class LogOverlayHost : MonoBehaviour
{
    private static LogOverlayHost? _current;
    private static OverviewRepository? _repo;
    private static List<OverviewMod>? _mods;
    private static int _backFrame = -1;
    private RectTransform? _host;
    private LogOverlayWindow? _window;
    private bool _opened, _closing;
    private int _waitFrames;
    private bool _popoverLastFrame;

    /// <summary>
    /// 游戏的窗口登记（只改几个开关属性）。不覆写 Update / Open：项目引用的是 publicize 过的游戏程序集，
    /// 覆写在真实程序集里是 protected / internal 的方法会改变访问级别，所以开关逻辑放在 <see cref="LogOverlayHost"/> 里。
    /// </summary>
    internal sealed class LogOverlayWindow : MenuWindow
    {
        public override bool openOnStart => true;
        public override bool selectOnOpen => false;
        public override bool closeOnPause => false;
        public override bool closeOnUICancel => false;
        public override bool blocksPlayerInput => true;
        public override bool showCursorWhileOpen => true;
        public override bool autoHideOnClose => false;
    }

    internal static bool IsOpen => _current != null;
    internal static bool Owns(LogWindow window) => _current != null && _current._host != null && window != null && window.transform.IsChildOf(_current._host);

    internal static void OpenOverlay()
    {
        if (_current != null) return;
        var root = new GameObject("MCE_LogOverlay", typeof(RectTransform));
        var canvas = root.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 30000;
        var scaler = root.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1f;
        root.AddComponent<GraphicRaycaster>();
        var host = root.AddComponent<LogOverlayHost>();
        host._window = root.AddComponent<LogOverlayWindow>();
        host._host = OverviewUi.Rect("Host", root.transform); OverviewUi.Fill(host._host);
        _current = host;
        if (EventSystem.current == null) Plugin.Log.LogWarning("[日志快捷键] 当前场景没有 EventSystem，日志窗口可能无法点击。");
    }

    /// <summary>关掉日志窗口与本画布（再次双击时用；不经过返回保护）。</summary>
    internal static void CloseAll()
    {
        var host = _current; if (host == null) return;
        host.Teardown();
    }

    private void Update()
    {
        if (_closing) return;
        if (!_opened)
        {
            // 新画布要等一帧 CanvasScaler 算好尺寸，否则日志窗口按 100×100 的默认尺寸缩到最小。
            if (++_waitFrames < 2 && (_host == null || _host.rect.width < 400)) return;
            OpenWindow();
            return;
        }

        if (LogWindow.Current == null || !OverviewUi.HasModal) { Teardown(); return; }
        bool popoverOpen = WindowPopover.AnyOpen;
        var pad = Gamepad.current;
        bool back = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !_popoverLastFrame) // Esc 关菜单由 WindowPopover 自己处理
            || (pad != null && GamepadSupport.IsGamepad && pad.buttonEast.wasPressedThisFrame);
        _popoverLastFrame = popoverOpen;
        if (back) Back();
    }

    private void OpenWindow()
    {
        _opened = true;
        var previous = OverviewUi.ModalParent;
        if (previous != null) { Plugin.Log.LogInfo("[日志快捷键] 对话框父级已被占用，取消打开。"); Teardown(); return; }
        try
        {
            if (_repo == null) _repo = new OverviewRepository();
            if (_mods == null)
            {
                try { _mods = new OverviewCatalogue().Scan(_repo); }
                catch (Exception ex) { Plugin.Log.LogWarning("[日志快捷键] 扫描模组清单失败，改用本次已加载的插件：" + ex.Message); _mods = LoadedOnly(_repo); }
            }

            OverviewUi.ModalParent = _host;
            LogWindow.Open(_repo, _mods);
            if (LogWindow.Current == null) { Plugin.Log.LogWarning("[日志快捷键] 日志窗口没有建成。"); Teardown(); return; }
            Plugin.Log.LogInfo("[日志快捷键] 已打开日志窗口（独立覆盖层）。");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError("[日志快捷键] 打开日志窗口失败：" + ex);
            Teardown();
        }
    }

    private static List<OverviewMod> LoadedOnly(OverviewRepository repo)
    {
        var rows = new List<OverviewMod>();
        foreach (var plugin in Chainloader.PluginInfos.Values)
        {
            if (plugin?.Metadata == null) continue;
            string raw = plugin.Metadata.Name ?? plugin.Metadata.GUID;
            rows.Add(new OverviewMod
            {
                Id = plugin.Metadata.GUID, Guid = plugin.Metadata.GUID, Name = raw, RawName = raw, SettingDisplayName = Plugin.FixNaming(raw),
                PluginVersion = plugin.Metadata.Version?.ToString() ?? "", Location = plugin.Location ?? "", Loaded = true,
                PluginGuids = { plugin.Metadata.GUID }, Rule = repo.GetRule(plugin.Metadata.GUID),
            });
        }
        return rows;
    }

    /// <summary>一次返回：先关窗口里的面板 / 菜单，再关窗口（手柄要连按两次 B，同概览页）。同一帧只处理一次。</summary>
    internal static void Back()
    {
        if (_current == null || _backFrame == Time.frameCount) return;
        _backFrame = Time.frameCount;
        if (!OverviewUi.TryCloseTopModal()) _current.Teardown();
    }

    private void Teardown()
    {
        if (_closing) return;
        _closing = true;
        if (_host != null && OverviewUi.ModalParent == _host) { OverviewUi.CloseModal(); OverviewUi.ModalParent = null; }
        if (_window != null && _window.isOpen) _window.Close();
        if (_current == this) _current = null;
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        // 场景切换等直接销毁：同样还原对话框父级（MenuWindow 自己的 OnDestroy 会把窗口从 AllActiveWindows 移除）。
        if (_host != null && OverviewUi.ModalParent == _host) { OverviewUi.CloseModal(); OverviewUi.ModalParent = null; }
        if (_current == this) _current = null;
    }

    // ── 返回键：游戏的暂停 / 菜单返回在日志覆盖层开着时改成关它 ─────────────
    internal static void InstallPatches(Harmony harmony)
    {
        Patch(harmony, typeof(GUIManager), "UpdatePaused", nameof(PausePrefix));
        Patch(harmony, typeof(PauseMenuHandler), "Update", nameof(PauseMenuPrefix));
        Patch(harmony, typeof(MainMenuPageHandler), "Update", nameof(MainMenuPrefix));
    }

    private static void Patch(Harmony harmony, Type type, string method, string prefix)
    {
        try
        {
            var target = AccessTools.Method(type, method);
            if (target == null) { Plugin.Log.LogWarning($"[日志快捷键] 找不到 {type.Name}.{method}，该处的返回键不拦截。"); return; }
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(LogOverlayHost), prefix));
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[日志快捷键] {type.Name}.{method} 挂不上：{ex.Message}"); }
    }

    /// <summary>局内按 Esc（pauseWasPressed）：覆盖层开着时不开暂停菜单，改为关日志窗口这一层。</summary>
    private static void PausePrefix()
    {
        if (_current == null) return;
        var character = Character.localCharacter;
        if (character == null || character.input == null || !character.input.pauseWasPressed) return;
        character.input.pauseWasPressed = false;
        Back();
    }

    /// <summary>暂停菜单开着时：它的返回（Esc / 返回键）只关日志窗口这一层，不翻页、不关暂停菜单。</summary>
    private static bool PauseMenuPrefix(PauseMenuHandler __instance)
    {
        if (_current == null) return true;
        var character = Character.localCharacter;
        bool pause = character != null && character.input != null && character.input.pauseWasPressed;
        bool back = __instance.backButton != null && __instance.backButton.action != null && __instance.backButton.action.WasPressedThisFrame();
        if (pause || back)
        {
            if (pause && character != null && character.input != null) character.input.pauseWasPressed = false;
            Back();
        }
        return false; // 这个 Update 只处理返回；覆盖层开着时整个跳过
    }

    /// <summary>主菜单：返回键这一帧改成关日志窗口这一层，并跳过这一帧的菜单 Update（下一帧照常）。</summary>
    private static bool MainMenuPrefix(MainMenuPageHandler __instance)
    {
        if (_current == null) return true;
        var reference = __instance.BackReference;
        if (reference == null || reference.action == null || !reference.action.WasPerformedThisFrame()) return true;
        Back();
        return false;
    }
}
