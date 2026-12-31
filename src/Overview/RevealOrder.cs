#nullable enable
using System;
using System.Collections.Generic;

namespace ModConfigEnhance.Overview;

/// <summary>
/// 逐行载入 / 逐行出现的统一起点与顺序（用户 2026-10-31 定，2026-11-21 重申「强调过很多次」）。
/// 记住滚动位置的三页（模组设置页左栏与右侧单元格、模组列表、快捷键页）都走这里：
/// <list type="bullet">
/// <item>起点 = 进页那一刻视口里的第一行（<see cref="FirstVisible"/>：第一个下边缘低于视口顶的行）。</item>
/// <item>从起点同时往下、往上展开：第 0 拍起点，第 d 拍「起点 + d」（下）与「起点 − d」（上）（<see cref="Waves"/>）。
///   顶部 = 只往下；中部 = 上下展开；底部 = 主要往上。</item>
/// <item>顺序在一代内只算一次：之后滚动、滚轮、手柄焦点都不重算、不插队；数据 / 过滤真的变了才开新一代。</item>
/// </list>
/// 纯逻辑，不依赖 Unity，夹具直接链接。
/// </summary>
internal static class RevealOrder
{
    /// <summary>
    /// 视口里的第一行。<paramref name="tops"/> 是各行顶边到内容顶的距离（向下为正），<paramref name="scrollTop"/> 是内容已向上卷走的像素。
    /// 高度 ≤ 0 的行（未激活 / 不参与布局）跳过。没有任何行到达视口顶（卷过了头）时取最后一行；空表返回 -1。
    /// </summary>
    internal static int FirstVisible(IReadOnlyList<float> tops, IReadOnlyList<float> heights, float scrollTop)
    {
        int count = Math.Min(tops.Count, heights.Count);
        if (count == 0) return -1;
        float top = Math.Max(0f, scrollTop);
        int last = -1;
        for (int i = 0; i < count; i++)
        {
            if (!(heights[i] > 0f)) continue;
            last = i;
            if (tops[i] + heights[i] > top) return i;
        }
        return last >= 0 ? last : 0;
    }

    /// <summary>纵向布局组（顶对齐）的堆叠规则：第 i 行顶边 = 上内边距 + 前面各行高度 + i × 行距。只传参与布局的行。</summary>
    internal static float[] StackTops(IReadOnlyList<float> heights, float paddingTop, float spacing)
    {
        var tops = new float[heights.Count];
        float y = paddingTop;
        for (int i = 0; i < heights.Count; i++)
        {
            tops[i] = y;
            y += Math.Max(0f, heights[i]) + spacing;
        }
        return tops;
    }

    /// <summary>按拍分组：第 0 拍 [起点]，之后每拍 [起点 + d, 起点 − d]（先下后上，越界的一侧省略）。起点越界时夹到两端。</summary>
    internal static List<int[]> Waves(int count, int start)
    {
        var waves = new List<int[]>(Math.Max(0, count));
        if (count <= 0) return waves;
        start = Math.Max(0, Math.Min(start, count - 1));
        waves.Add(new[] { start });
        for (int distance = 1; start + distance < count || start - distance >= 0; distance++)
        {
            bool down = start + distance < count, up = start - distance >= 0;
            waves.Add(down && up ? new[] { start + distance, start - distance }
                : down ? new[] { start + distance } : new[] { start - distance });
        }
        return waves;
    }

    /// <summary><see cref="Waves"/> 摊平成一条队列（起点、下 1、上 1、下 2、上 2……），给一次只做一行的分帧建行用。</summary>
    internal static int[] Sequence(int count, int start)
    {
        if (count <= 0) return Array.Empty<int>();
        var result = new List<int>(count);
        foreach (int[] wave in Waves(count, start)) result.AddRange(wave);
        return result.ToArray();
    }
}
