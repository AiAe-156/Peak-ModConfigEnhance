#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using BepInEx.Configuration;
using PEAKLib.ModConfig.Components;
using UnityEngine;
using UnityEngine.UI;
using Zorro.Settings;
using UnityEngine.EventSystems;

namespace ModConfigEnhance;

internal static partial class ConfigLinkagePage
{
    private static int _lastLanguageRevision;
    private static List<(Row Row, LinkSignal Signal)>? _playback;
    private static int _generation;
    private static bool _revealing;
    private static float _started;
    private static int _step;
    private static float _deadline;
    private static LinkageEntry? _destination;
    private static string? _destinationGuid;
    private static int _destinationFrame;
    internal static int Revision { get; private set; }
    internal static void InvalidatePanel() => Revision++;

    private static ConfigEntryBase Original(LinkageEntry entry) =>
        Owners[entry].Originals[entry];

    internal static int RevealStarted(ModSettingsMenu menu)
    {
        if (menu != _menu) return -1;
        _revealing = true;
        return _generation;
    }

    internal static void RevealFinished(int generation)
    {
        if (generation == _generation) _revealing = false;
    }

    private static void ResetPage()
    {
        ++_generation;
        _revealing = false;
        _playback = null; // Leave unread entries intact until a complete replay.
        InvalidatePanel();
    }

    private static void PreparePlayback()
    {
        if (_playback != null || !IsOpen) return;
        var list = new List<(Row Row,LinkSignal Signal)>();
        foreach (var pair in Rows)
        {
            var signal = Owners[pair.Key].Changes!.Peek(pair.Key);
            if (signal == LinkSignal.None) continue;
            foreach (var row in pair.Value)
            {
                if (row.Cell == null) continue;
                row.Reveal();
                list.Add((row,signal));
            }
        }
        if (list.Count == 0) return;
        list.Sort((a,b) => a.Row.Cell.transform.GetSiblingIndex().CompareTo(b.Row.Cell.transform.GetSiblingIndex()));
        _playback = list;
        _step = 0;
        _started = Time.unscaledTime;
        foreach (var row in Rows.Values.SelectMany(items=>items)) row.Apply(false);
        foreach (var item in list)
            if (item.Signal is LinkSignal.Added or LinkSignal.Removed) item.Row.Preview(item.Signal);
        foreach (var group in Groups) group.Refresh(false);
        var first = list.FirstOrDefault(item=>item.Signal == LinkSignal.Removed).Row;
        if (first != null) ScrollToChange(_menu!,first);
    }

    private static void CancelPlayback(bool settle)
    {
        var list = _playback;
        _playback = null;
        if (list == null || !settle) return;
        foreach (var item in list)
        {
            if (item.Row.Cell != null) item.Row.Refresh(false);
            Owners[item.Row.Entry].Changes!.Take(item.Row.Entry);
        }
        foreach (var group in Groups) group.Refresh(false);
        RefreshDots();
    }

    private static void AdvancePlayback()
    {
        if (_menu == null) return;
        if (_destination != null && Time.frameCount - _destinationFrame > 300 && _playback == null) _destination = null;
        var list = _playback;
        if (list == null && _destination == null) return;
        if (_revealing || _menu.m_fadeInCoroutine != null) return;
        if (list == null) { FinishJump(); return; }
        float now = Time.unscaledTime;
        if (_step == 0)
        {
            if (now - _started < .06f) return;
            // Native FadeIn starts an asymptotic lerp. Wait for the last visible cell as
            // well as the wave coroutine. A disabled/third-party cell must not stall the page.
            if (now - _started < .05f * _menu.m_spawnedCells.Count + 1.4f)
                foreach (var cell in _menu.m_spawnedCells)
                    if (cell != null && cell.isActiveAndEnabled && cell.GetComponent<CanvasGroup>() is { } gate &&
                        gate.alpha < .99f && (gate.interactable || list.Any(item=>item.Row.Cell==cell && item.Signal==LinkSignal.Removed))) return;
            bool hiding = false;
            foreach (var item in list)
            {
                if (item.Signal != LinkSignal.Removed || item.Row.Cell == null) continue;
                if (!hiding) ScrollToChange(_menu,item.Row);
                if (item.Row.Cell.GetComponent<CanvasGroup>() is { } gate) gate.alpha = 1f;
                item.Row.Highlight(LinkSignal.Removed);
                hiding = true;
            }
            _deadline = now + (hiding ? .74f : 0f);
            _step = 1;
        }
        if (now < _deadline) return;
        if (_step == 1)
        {
            bool hiding = false;
            foreach (var item in list)
                if (item.Signal == LinkSignal.Removed && item.Row.Cell != null)
                {
                    item.Row.Refresh(false,true);
                    hiding = true;
                }
            foreach (var group in Groups) group.Refresh(false,true);
            _step = 2;
            if (hiding) { _deadline = now + .24f; return; }
        }
        if (_step == 2)
        {
            int rank = 0;
            foreach (var item in list)
            {
                if (item.Row.Cell == null || item.Signal == LinkSignal.Removed) continue;
                item.Row.Refresh(false,true,Math.Min(rank++,4)*.038f);
                item.Row.Highlight(item.Signal);
            }
            foreach (var group in Groups) group.Refresh(false,true);
            var first = list.FirstOrDefault(item=>item.Signal != LinkSignal.Removed).Row;
            if (first != null && first.Cell != null) ScrollToChange(_menu,first);
            _step = 3;
            _deadline = now + (rank == 0 ? 0 : .41f);
            return;
        }
        if (list.Any(item=>item.Row.Cell != null && item.Row.Cell.gameObject.activeInHierarchy &&
            item.Row.Cell.GetComponent<LinkageMotion>()?.enabled == true)) return;
        var firstVisible = list.FirstOrDefault(item=>item.Signal == LinkSignal.Added).Row;
        if (firstVisible != null && firstVisible.Cell != null) ScrollToChange(_menu,firstVisible);
        CancelPlayback(true);
        FinishJump();
    }

    internal static void Jump(LinkageEntry target)
    {
        if (_menu == null || !Owners.TryGetValue(target,out var scope)) return;
        _destination = target;
        _destinationGuid = scope.Guid;
        _destinationFrame = Time.frameCount;
        if (Rows.ContainsKey(target))
        {
            if (_playback == null) FinishJump();
            return;
        }
        if (_menu.SectionTabController == null || _menu.SectionTabs == null) return;
        foreach (var root in _menu.SectionTabController.Tabs)
        {
            if (root == null || root.GetComponent<ModdedTABSButton>() is not { } button || button.category != target.DisplaySection) continue;
            _menu.SectionTabs.Select(button);
            return;
        }
        _destination = null;
    }

    private static void FinishJump()
    {
        if (_menu == null || _destination == null) return;
        var target = _destination;
        _destination = null;
        if (!Rows.TryGetValue(target,out var views)) return;
        var row = views.FirstOrDefault(view=>view.Cell != null && view.Guid == _destinationGuid);
        if (row == null) return;
        if (!row.State.Visible)
        {
            ModConfigDescriptionPanel.Current?.ExplainHidden(row.Property);
            return;
        }
        row.Reveal();
        foreach (var group in Groups) group.Refresh(_search);
        foreach (var view in Rows.Values.SelectMany(items=>items)) view.Apply(_search);
        ScrollToChange(_menu,row);
        row.Highlight(LinkSignal.Value);
        if (GamepadSupport.IsGamepad && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(GamepadSupport.PanelFocus.ValueControl(row.Cell));
    }
}
