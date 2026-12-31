#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ModConfigEnhance.Overview;
using PEAKLib.ModConfig.Components;
using UnityEngine;
using UnityEngine.UI;

namespace ModConfigEnhance;

/// <summary>
/// 模组设置页右侧单元格的逐行出现起点（2026-11-21，用户重申的规格，见 <see cref="RevealOrder"/>）。
/// ModConfig 原版 <c>FadeInCells</c> 总是从第一格往下、每 0.05 秒一格；右侧列表会保留滚动位置（切模组 / 分区、从概览跳来跳回），
/// 停在中部时眼前的格子要等上面看不见的格子轮完才出现。这里只换顺序：
/// 等一帧（上一批单元格到帧末才销毁，新格子的布局与滚动夹紧在这一帧的画布更新里完成），找出视口里的第一格，
/// 从它开始每拍往下、往上各一格。每格仍调原版 <see cref="SettingsUICell.FadeIn"/>（同一段渐显与音效），拍间隔仍是 0.05 秒（不受设置里的速度影响，与原版一致）。
/// 顺序只在这一次 ShowSettings 里定一次，之后滚动不重排；ShowSettings 再跑（数据 / 筛选 / 选中变化）就停掉旧的、按新视口重来，与原版相同。
/// 找不到 FadeInCells 时不打补丁，保持原版。
/// </summary>
internal static class SettingsCellReveal
{
    private const float Interval = 0.05f; // 与 ModConfig 原版 FadeInCells 相同
    private static readonly Vector3[] Corners = new Vector3[4];

    internal static void TryApply(Harmony harmony, Type? menuType)
    {
        MethodInfo? fade = menuType != null ? AccessTools.Method(menuType, "FadeInCells", Type.EmptyTypes) : null;
        if (fade == null || fade.ReturnType != typeof(IEnumerator))
        {
            Plugin.Log.LogWarning("[逐行出现] 找不到 ModSettingsMenu.FadeInCells，右侧设置项保持原版从顶部逐格出现。");
            return;
        }

        harmony.Patch(fade, prefix: new HarmonyMethod(typeof(SettingsCellReveal), nameof(FadeInCellsPrefix)));
    }

    private static bool FadeInCellsPrefix(ModSettingsMenu __instance, ref IEnumerator __result)
    {
        __result = Reveal(__instance);
        return false;
    }

    // Disabling the parent stops Unity coroutines but leaves the menu's handle set.
    // Resume only pending cells, without replaying sounds for rows already visible.
    internal static void Resume(ModSettingsMenu menu)
    {
        if (menu.m_fadeInCoroutine == null) return;
        menu.m_fadeInCoroutine = menu.StartCoroutine(Reveal(menu, true));
    }

    private static IEnumerator Reveal(ModSettingsMenu menu, bool resume = false)
    {
        List<SettingsUICell> cells = new List<SettingsUICell>(menu.m_spawnedCells);
        if (resume) yield return null;
        if (cells.Count > 0)
        {
            if (!resume) yield return null;
            int generation = ConfigLinkagePage.RevealStarted(menu);
            cells.RemoveAll(cell => cell == null || !cell.gameObject.activeInHierarchy);
            if (resume) cells.RemoveAll(cell => cell.GetComponent<CanvasGroup>() is { alpha: > 0f });
            cells.Sort((left, right) => left.transform.GetSiblingIndex().CompareTo(right.transform.GetSiblingIndex()));
            int start = FirstVisible(menu, cells);
            foreach (int[] wave in RevealOrder.Waves(cells.Count, start))
            {
                foreach (int index in wave)
                {
                    SettingsUICell cell = cells[index];
                    if (cell != null && cell.gameObject.activeInHierarchy)
                    {
                        cell.FadeIn();
                    }
                }

                yield return new WaitForSecondsRealtime(Interval);
            }
            ConfigLinkagePage.RevealFinished(generation);
        }

        else if (resume) ConfigLinkagePage.RevealFinished(ConfigLinkagePage.RevealStarted(menu));
        menu.m_fadeInCoroutine = null;
    }

    /// <summary>按视口坐标算各格「顶边到视口顶的距离」，交给 <see cref="RevealOrder.FirstVisible"/>（视口顶 = 0）。拿不到滚动区就从第一格开始。</summary>
    private static int FirstVisible(ModSettingsMenu menu, List<SettingsUICell> cells)
    {
        ScrollRect? scroll = menu.Content != null ? menu.Content.GetComponentInParent<ScrollRect>(true) : null;
        RectTransform? viewport = scroll != null ? (scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform) : null;
        if (viewport == null)
        {
            return 0;
        }

        float viewTop = viewport.rect.yMax;
        float[] tops = new float[cells.Count];
        float[] heights = new float[cells.Count];
        for (int i = 0; i < cells.Count; i++)
        {
            SettingsUICell cell = cells[i];
            if (cell == null || !cell.gameObject.activeInHierarchy)
            {
                continue; // 高度 0 = 跳过
            }

            ((RectTransform)cell.transform).GetWorldCorners(Corners);
            float top = float.NegativeInfinity, bottom = float.PositiveInfinity;
            for (int c = 0; c < Corners.Length; c++)
            {
                float y = viewport.InverseTransformPoint(Corners[c]).y;
                top = Mathf.Max(top, y);
                bottom = Mathf.Min(bottom, y);
            }

            tops[i] = viewTop - top;
            heights[i] = top - bottom;
        }

        int first = RevealOrder.FirstVisible(tops, heights, 0f);
        return first < 0 ? 0 : first;
    }
}
