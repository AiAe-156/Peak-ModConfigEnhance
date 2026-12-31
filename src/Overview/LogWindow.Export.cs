#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ModConfigEnhance.Diagnostics;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ModConfigEnhance.Overview;

/// <summary>
/// 1.1.1.a：日志导出面板重做（用户 2026-11-20 要求按新界面风格）。原来是贴在「导出……」钮下方的一块小面板，
/// 三个范围钮只靠颜色区分选中、说明藏在悬停提示里。现在是盖在日志窗口上的对话框（仍是 <c>_options</c> 这一层，
/// 手柄导航 / B 关闭 / 焦点归还沿用 WireLayer、CloseTopLayer）：
///   · 表单：标题 + 一句说明；分段式范围选择（选中的一段蓝底并带 ✓，下方一行说明，强调反馈问题选「全部日志」）；
///     「附带版本与模组信息」开关与常显的遮盖说明；保存位置（鼠标：保存对话框；手柄：固定导出文件夹，直接显示路径）；主 / 次按钮。
///   · 进度：正在导出、来源、目标、已用时间（每秒更新一次）；可「在后台继续」。
///   · 结果：成功显示路径、大小，可打开所在文件夹 / 复制路径；失败显示原因，可重试。
/// 导出语义不变：默认范围 2（全部）；看历史时导出那一次的副本；自定义日志页签只导出当前来源；日志正文原样打包。
/// </summary>
internal sealed partial class LogWindow
{
    private enum ExportStage { Form, Running, Done, Failed }
    private ExportStage _exportStage = ExportStage.Form;
    private RectTransform? _exportDialog;
    private TextMeshProUGUI? _exportScopeNote, _exportElapsed;
    private int _exportElapsedShown = -1;
    private string _exportFailure = "", _exportSourcesText = "";
    private static Color ExportInset => ModConfigLook.Surface(new Color(.065f, .08f, .095f, 1));

    private void ShowExportOptions()
    {
        // 正在导出时再点「导出……」：直接回到进度页，不重复开始。
        ShowExportStage(_export != null ? ExportStage.Running : ExportStage.Form);
    }

    /// <summary>建（或重建）导出对话框的某一页。外层遮罩 <c>_options</c> 只建一次，换页只换里面的对话框，WireLayer 不会把它当新层。</summary>
    private void ShowExportStage(ExportStage stage)
    {
        _exportStage = stage;
        if (_options == null)
        {
            _options = OverviewUi.Panel("LogExportOptions", _panel, ModConfigLook.Surface(new Color(0, 0, 0, .55f)));
            OverviewUi.Fill(_options);
        }
        if (_exportDialog != null) { _exportDialog.gameObject.SetActive(false); Destroy(_exportDialog.gameObject); }
        _exportScopeNote = null; _exportElapsed = null; _exportElapsedShown = -1; _exportChoices.Clear();
        float width = Mathf.Min(780, _panel.rect.width - 60), height = Mathf.Min(stage == ExportStage.Form ? 590 : 400, _panel.rect.height - 60);
        var dialog = OverviewUi.Panel("ExportDialog", _options, OverviewUi.Brown);
        dialog.anchorMin = dialog.anchorMax = dialog.pivot = new Vector2(.5f, .5f); dialog.anchoredPosition = Vector2.zero; dialog.sizeDelta = new Vector2(width, height);
        _exportDialog = dialog;
        Button primary = stage switch
        {
            ExportStage.Running => BuildExportRunning(dialog),
            ExportStage.Done => BuildExportDone(dialog),
            ExportStage.Failed => BuildExportFailed(dialog),
            _ => BuildExportForm(dialog),
        };
        PublicationNavigation.Invalidate(_options);
        // WireLayer 只在新层出现时选第一个控件；同一层换页由这里把手柄焦点放到主按钮上。
        if (GamepadSupport.IsGamepad && primary != null) EventSystem.current?.SetSelectedGameObject(primary.gameObject);
    }

    private void CloseExportPanel()
    {
        if (_options != null) { _options.gameObject.SetActive(false); Destroy(_options.gameObject); }
        _options = null; _exportDialog = null; _exportScopeNote = null; _exportElapsed = null; _exportChoices.Clear();
    }

    // ── 表单 ──────────────────────────────────────────────────────
    private Button BuildExportForm(RectTransform dialog)
    {
        float w = dialog.rect.width, inner = w - 48;
        OverviewUi.SaveDialogHeader(dialog, T("Export logs", "导出日志", "匯出日誌"),
            T("Pack the logs into one ZIP to attach to a bug report. Whole files are exported; the current search and filters do not apply.",
              "把日志打包成一个 ZIP，方便附在问题反馈里。导出的是完整文件，不受当前的搜索和筛选影响。",
              "把日誌打包成一個 ZIP，方便附在問題回報裡。匯出的是完整檔案，不受目前的搜尋和篩選影響。"));
        string fileName = ExportFileName(DateTime.Now);
        // 主按钮先建：手柄打开面板时焦点落在它上面，直接按 A 就用默认设置导出。
        var primary = OverviewUi.SaveDialogAction(dialog, GamepadSupport.IsGamepad ? T("Export to the export folder", "导出到导出文件夹", "匯出到匯出資料夾")
            : T("Choose location and export", "选择位置并导出", "選擇位置並匯出"), BeginExport, 20, 220, UiActionRole.Commit);
        OverviewUi.SaveDialogAction(dialog, T("Cancel", "取消", "取消"), CloseExportPanel, 252, 110, UiActionRole.Neutral);

        float y = 122;
        Caption(dialog, T("What to export", "导出范围", "匯出範圍"), y); y += 26;
        var strip = OverviewUi.Panel("ScopeStrip", dialog, ExportInset); OverviewUi.Place(strip, 24, y, inner, 48);
        string[] labels = _tab == "custom"
            ? new[] { T("Current custom log", "当前自定义日志", "目前自訂日誌") }
            : new[] { T("BepInEx log", "BepInEx 日志", "BepInEx 日誌"), T("Game log", "游戏日志", "遊戲日誌"), T("All logs (recommended)", "全部日志（推荐）", "全部日誌（推薦）") };
        float segment = (inner - 12 - (labels.Length - 1) * 4) / labels.Length;
        for (int i = 0; i < labels.Length; i++)
        {
            int scope = i; string label = labels[i];
            var button = OverviewUi.Button(strip, label, () => SetExportScope(scope), segment, 38, UiActionRole.Neutral);
            OverviewUi.Place((RectTransform)button.transform, 6 + i * (segment + 4), 5, segment, 38);
            var caption = button.GetComponentInChildren<TMP_Text>(true);
            if (caption != null) { caption.enableAutoSizing = true; caption.fontSizeMin = 12; caption.fontSizeMax = 17; }
            _exportChoices.Add(button);
        }
        y += 56;
        _exportScopeNote = OverviewUi.Text(dialog, "", 15); _exportScopeNote.textWrappingMode = TextWrappingModes.Normal;
        OverviewUi.Place(_exportScopeNote.rectTransform, 24, y, inner, 44); y += 46;
        if (_tab != "custom" && _history > 0)
        {
            var history = OverviewUi.Text(dialog, string.Format(T("Viewing history ({0}): the copy saved for that run is exported.", "正在看历史（{0}）：导出的是那一次启动保存的副本。", "正在看歷史（{0}）：匯出的是那一次啟動儲存的副本。"), HistoryName(_history)), 14);
            history.color = OverviewUi.Gold; OverviewUi.Place(history.rectTransform, 24, y, inner, 22);
        }
        y += 26;
        Divider(dialog, y); y += 14;

        var check = OverviewUi.Check(dialog, _includeMetadata, value => _includeMetadata = value); OverviewUi.Place((RectTransform)check.transform, 24, y, 28, 28);
        var metaLabel = OverviewUi.Text(dialog, T("Include version and mod information (recommended)", "附带版本与模组信息（推荐）", "附帶版本與模組資訊（推薦）"), 18);
        OverviewUi.Place(metaLabel.rectTransform, 62, y + 1, inner - 40, 28); metaLabel.raycastTarget = true;
        metaLabel.gameObject.AddComponent<LogHeaderClick>().Clicked = _ => { _includeMetadata = !_includeMetadata; OverviewUi.SyncCheck(check, _includeMetadata); };
        y += 32;
        var metaNote = OverviewUi.Text(dialog, T(
            "Adds 运行信息.json: game, BepInEx and ModConfig Enhance versions, the mod list (loaded this run / enabled next start) and core components. No configuration values. Personal folders in it become %USERPROFILE% / %USERNAME%; the log text itself is exported as is and may contain paths.",
            "另附一份 运行信息.json：游戏、BepInEx 与 ModConfig Enhance 版本，模组清单（本次是否加载、下次启动是否启用）与基础组件，不含任何配置值。其中的个人路径会换成 %USERPROFILE% / %USERNAME%；日志正文按原文导出，可能含有路径。",
            "另附一份 运行信息.json：遊戲、BepInEx 與 ModConfig Enhance 版本，模組清單（本次是否載入、下次啟動是否啟用）與基礎組件，不含任何設定值。其中的個人路徑會換成 %USERPROFILE% / %USERNAME%；日誌內文按原文匯出，可能含有路徑。"), 14);
        metaNote.color = OverviewUi.Muted; metaNote.textWrappingMode = TextWrappingModes.Normal;
        OverviewUi.Place(metaNote.rectTransform, 62, y, inner - 40, 62); y += 70;

        Caption(dialog, T("Save to", "保存位置", "儲存位置"), y); y += 26;
        var where = OverviewUi.Panel("Destination", dialog, ExportInset); OverviewUi.Place(where, 24, y, inner, 58);
        string destinationText = GamepadSupport.IsGamepad
            ? string.Format(T("The save dialog cannot be used with a controller; the ZIP goes straight to the export folder:\n{0}", "手柄无法操作保存对话框，将直接存到固定的导出文件夹：\n{0}", "手把無法操作儲存對話框，將直接存到固定的匯出資料夾：\n{0}"), SafeFallbackPath(fileName))
            : string.Format(T("You choose the folder in the Windows save dialog. File name:\n{0}", "在 Windows 保存对话框里选择位置。文件名：\n{0}", "在 Windows 儲存對話框裡選擇位置。檔名：\n{0}"), fileName);
        var whereText = OverviewUi.Text(where, destinationText, 14); whereText.textWrappingMode = TextWrappingModes.Normal; whereText.overflowMode = TextOverflowModes.Ellipsis;
        OverviewUi.Fill(whereText.rectTransform, 8);
        SetExportScope(_tab == "custom" ? 0 : Mathf.Clamp(_scope, 0, labels.Length - 1));
        return primary;
    }

    private void SetExportScope(int scope)
    {
        // 自定义日志页签只有一段：显示它选中，但不改记住的范围（切回 BepInEx / 游戏页签仍是原来的选择）。
        if (_tab != "custom") _scope = scope;
        int shown = _tab == "custom" ? 0 : _scope;
        for (int i = 0; i < _exportChoices.Count; i++)
        {
            var button = _exportChoices[i]; if (button == null) continue;
            bool on = i == shown;
            UiActionStyle.Set(button, on ? UiActionRole.Edit : UiActionRole.Neutral);
            UiActionStyle.Select(button, on);
            var caption = button.GetComponentInChildren<TMP_Text>(true);
            if (caption != null) { string text = caption.text.StartsWith("✓ ", StringComparison.Ordinal) ? caption.text.Substring(2) : caption.text; caption.text = on ? "✓ " + text : text; caption.fontStyle = on ? FontStyles.Bold : FontStyles.Normal; }
        }
        if (_exportScopeNote != null) _exportScopeNote.text = ScopeDescription(shown);
    }

    private string ScopeDescription(int scope)
    {
        if (_tab == "custom")
            return string.Format(T("Exports the selected custom log source ({0}).", "导出当前选中的自定义日志来源（{0}）。", "匯出目前選中的自訂日誌來源（{0}）。"), _custom?.Name ?? "—");
        return scope switch
        {
            0 => T("BepInEx's LogOutput.log: every mod's loading messages, warnings, errors and output.", "BepInEx 的 LogOutput.log：各模组的加载信息、警告、报错与输出都在这里。", "BepInEx 的 LogOutput.log：各模組的載入資訊、警告、錯誤與輸出都在這裡。"),
            1 => T("The game's own Player.log: Unity and game messages and crashes. Mods rarely write here.", "游戏自己的 Player.log：Unity 引擎与游戏本体的信息和崩溃，模组的输出很少在这里。", "遊戲自己的 Player.log：Unity 引擎與遊戲本體的資訊和當機，模組的輸出很少在這裡。"),
            _ => T("Both files. Choose this when reporting a bug: mod output is in the BepInEx log, engine errors and crashes are in the game log.", "两份都打包。反馈问题时请选这个：模组的输出在 BepInEx 日志里，引擎错误和崩溃在游戏日志里。", "兩份都打包。回報問題時請選這個：模組的輸出在 BepInEx 日誌裡，引擎錯誤和當機在遊戲日誌裡。"),
        };
    }

    // ── 进度 / 结果 ───────────────────────────────────────────────
    private Button BuildExportRunning(RectTransform dialog)
    {
        OverviewUi.SaveDialogHeader(dialog, T("Exporting…", "正在导出……", "正在匯出……"),
            T("Large logs take a few seconds. You can close this panel; the status line reports the result.", "日志较大时需要几秒钟。可以先关掉这个面板，完成后状态栏会提示。", "日誌較大時需要幾秒鐘。可以先關掉這個面板，完成後狀態列會提示。"));
        var keep = OverviewUi.SaveDialogAction(dialog, T("Continue in background", "在后台继续", "在背景繼續"), CloseExportPanel, 20, 200, UiActionRole.Neutral);
        ExportBody(dialog, string.Format(T("Sources: {0}\nTo: {1}", "来源：{0}\n目标：{1}", "來源：{0}\n目標：{1}"), _exportSourcesText, _exportDestination));
        _exportElapsed = OverviewUi.Text(dialog, "", 15); _exportElapsed.color = OverviewUi.Muted;
        OverviewUi.Place(_exportElapsed.rectTransform, 24, dialog.rect.height - 68 - 34, dialog.rect.width - 48, 24);
        TickExportPanel();
        return keep;
    }

    private Button BuildExportDone(RectTransform dialog)
    {
        OverviewUi.SaveDialogHeader(dialog, T("Export complete", "导出完成", "匯出完成"),
            T("The ZIP is saved and ready to attach to a bug report.", "ZIP 已保存，可以直接附在问题反馈里。", "ZIP 已儲存，可以直接附在問題回報裡。"));
        string path = _exportDestination;
        var open = OverviewUi.SaveDialogAction(dialog, T("Open folder", "打开所在文件夹", "開啟所在資料夾"), () => OpenFolder(path), 20, 190, UiActionRole.Commit);
        OverviewUi.SaveDialogAction(dialog, T("Copy path", "复制路径", "複製路徑"), () => GUIUtility.systemCopyBuffer = path, 222, 130, UiActionRole.Edit);
        OverviewUi.SaveDialogAction(dialog, T("Done", "完成", "完成"), CloseExportPanel, 364, 100, UiActionRole.Neutral);
        string size = "";
        try { size = FormatSize(new FileInfo(path).Length); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        string text = path + (size.Length > 0 ? "\n" + string.Format(T("Size: {0}", "大小：{0}", "大小：{0}"), size) : "");
        if (_exportFallbackNote != null)
            text += "\n" + T("The save dialog was not available (controller, or the system could not open it), so the fixed export folder was used.", "保存对话框没有打开（手柄操作或系统打不开），已存到固定的导出文件夹。", "儲存對話框沒有開啟（手把操作或系統打不開），已存到固定的匯出資料夾。");
        ExportBody(dialog, text);
        return open;
    }

    private Button BuildExportFailed(RectTransform dialog)
    {
        OverviewUi.SaveDialogHeader(dialog, T("Export failed", "导出失败", "匯出失敗"),
            T("No ZIP was written. The reason is below; you can try again.", "没有写出 ZIP。原因如下，可以重试。", "沒有寫出 ZIP。原因如下，可以重試。"));
        var retry = OverviewUi.SaveDialogAction(dialog, T("Try again", "重试", "重試"), () => ShowExportStage(ExportStage.Form), 20, 150, UiActionRole.Commit);
        OverviewUi.SaveDialogAction(dialog, T("Close", "关闭", "關閉"), CloseExportPanel, 182, 110, UiActionRole.Neutral);
        ExportBody(dialog, DiagnosticUiLanguage.Text(_exportFailure), attention: true);
        return retry;
    }

    /// <summary>LogWindow.Update 每帧调用；只有进度页开着且秒数变了才改字（每秒一次）。</summary>
    private void TickExportPanel()
    {
        if (_exportStage != ExportStage.Running || _exportElapsed == null || _export == null) return;
        int seconds = Math.Max(0, (int)(DateTime.Now - _exportStarted).TotalSeconds);
        if (seconds == _exportElapsedShown) return;
        _exportElapsedShown = seconds;
        _exportElapsed.text = string.Format(T("Elapsed: {0} s", "已用时 {0} 秒", "已用時 {0} 秒"), seconds);
    }

    /// <summary>后台任务结束（LogWindow.Update 调用）。面板还开在进度页时换成结果页；面板已关就只留状态栏那一行。</summary>
    private void ExportFinished(string? failure)
    {
        _exportFailure = failure ?? "";
        if (_options == null || _exportStage != ExportStage.Running) return;
        ShowExportStage(failure == null ? ExportStage.Done : ExportStage.Failed);
    }

    private void BeginExport()
    {
        if (_export != null) { ShowExportStage(ExportStage.Running); return; }
        try
        {
            _exportStarted = DateTime.Now;
            string fileName = ExportFileName(_exportStarted);
            // 2.4.3: a dialog that cannot open no longer aborts the export; fall back to the fixed export folder and say so.
            string? fallbackNote = null;
            string? destination = null, pickerFailure = null;
            // 1.1.4 (gamepad review): the Win32 save dialog cannot be driven with a controller; use the fixed folder.
            if (GamepadSupport.IsGamepad) pickerFailure = "controller";
            if (pickerFailure != null || !LogSavePicker.TrySelect(fileName, out destination, out pickerFailure))
            {
                destination = LogSavePicker.FallbackPath(_repo.ConfigRootDirectory, fileName);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                fallbackNote = "fixed";
                Plugin.Log.LogWarning("[日志导出] 保存对话框不可用（" + pickerFailure + "），改存到 " + destination);
            }
            if (destination == null) return; // 保存对话框里点了取消：留在表单
            JObject? metadata = _includeMetadata ? _repo.CaptureDiagnosticMetadata(_installedMods) : null;
            if (metadata != null) metadata["exportRequestedAt"] = _exportStarted;
            var sources = new List<LogExportSource>(); var custom = _custom;
            if (_tab == "custom")
            {
                if (custom == null) throw new IOException("未选择自定义日志来源。");
                // Provider snapshot is acquired on the worker, not on the Unity thread.
                sources.Add(new LogExportSource { Name = "自定义日志.log", Path = custom.File });
            }
            else
            {
                // 1.1.0.a（实测修正）：在看历史时导出那一次的副本；那一次没存到的来源跳过（两种都没有时报错）。
                string bep = _history > 0 ? HistoryPath(false) : Path.Combine(BepInEx.Paths.BepInExRootPath, "LogOutput.log");
                if (_scope is 0 or 2 && bep.Length > 0) sources.Add(new LogExportSource { Name = "BepInEx_LogOutput.log", Path = bep });
                if (_scope is 1 or 2) { string path = _history > 0 ? HistoryPath(true) : _tab == "game" ? _path : GamePaths().FirstOrDefault(File.Exists) ?? GamePaths().First(); if (path.Length > 0) sources.Add(new LogExportSource { Name = "PEAK_" + Path.GetFileName(path), Path = path }); }
                if (sources.Count == 0) throw new IOException(T("No log was saved for this run.", "这一次启动没有保存日志。", "這一次啟動沒有儲存日誌。"));
            }
            _exportDestination = destination; _exportSucceeded = false;
            _exportSourcesText = string.Join(", ", sources.Select(s => s.Name));
            _export = Task.Run(() =>
            {
                if (custom != null)
                {
                    MceLogApi.RequireCurrent(custom);
                    if (custom.File.Length == 0) sources[0].Records = MceLogApi.Read(custom);
                    MceLogApi.RequireCurrent(custom);
                }
                LogExport.Save(destination, sources, metadata, () =>
                {
                    if (custom != null) MceLogApi.RequireCurrent(custom);
                });
            });
            _exportFallbackNote = fallbackNote;
            _error = "正在后台导出……";
            ShowExportStage(ExportStage.Running);
        }
        catch (Exception e)
        {
            _error = "导出失败：" + e.Message; _exportFailure = e.Message;
            ShowExportStage(ExportStage.Failed);
        }
    }

    // ── 小工具 ────────────────────────────────────────────────────
    private static string ExportFileName(DateTime at) => "PEAK日志_" + at.ToString("yyyy-MM-dd_HH-mm-ss") + ".zip";

    private string SafeFallbackPath(string fileName)
    {
        try { return LogSavePicker.FallbackPath(_repo.ConfigRootDirectory, fileName); }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { return fileName; }
    }

    private static string FormatSize(long bytes) => bytes >= 1024 * 1024 ? (bytes / 1024d / 1024d).ToString("0.0") + " MB" : Math.Max(1, (bytes + 1023) / 1024) + " KB";

    private static void Caption(RectTransform parent, string text, float y)
    {
        var caption = OverviewUi.Text(parent, text, 15); caption.color = OverviewUi.Muted; caption.fontStyle = FontStyles.Bold;
        OverviewUi.Place(caption.rectTransform, 24, y, parent.rect.width - 48, 22);
    }

    private static void Divider(RectTransform parent, float y)
    {
        var line = OverviewUi.Panel("Divider", parent, ModConfigLook.Surface(new Color(1, 1, 1, .1f)));
        line.GetComponent<Image>().raycastTarget = false; OverviewUi.Place(line, 24, y, parent.rect.width - 48, 1);
    }

    /// <summary>结果页的正文框（深色内嵌、可换行；失败时左侧金色竖条）。</summary>
    private static TextMeshProUGUI ExportBody(RectTransform dialog, string text, bool attention = false)
    {
        var host = OverviewUi.Panel("ExportBody", dialog, ExportInset); OverviewUi.Place(host, 24, 124, dialog.rect.width - 48, Mathf.Max(60, dialog.rect.height - 124 - 68 - 44));
        if (attention)
        {
            var rail = OverviewUi.Rail("Attention", host, OverviewUi.Gold); rail.anchorMin = Vector2.zero; rail.anchorMax = new Vector2(0, 1);
            rail.pivot = Vector2.zero; rail.sizeDelta = new Vector2(3, 0); rail.anchoredPosition = Vector2.zero;
        }
        var body = OverviewUi.Text(host, text, 16); body.textWrappingMode = TextWrappingModes.Normal; body.overflowMode = TextOverflowModes.Ellipsis; body.lineSpacing = 6;
        OverviewUi.Fill(body.rectTransform, 14);
        return body;
    }
}
