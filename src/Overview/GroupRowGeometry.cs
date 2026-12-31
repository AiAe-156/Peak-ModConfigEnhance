#nullable enable
using System;
using System.Collections.Generic;

namespace ModConfigEnhance.Overview;

/// <summary>
/// 2026-11-22（用户实测：子分组里的模组没有缩进、竖线不连）：分组行左侧竖线与成员缩进的纯几何（不引用 Unity，夹具直接链接）。
/// 概览列表、快捷键页、模组设置页侧栏共用同一套规则：
///   · 竖线：每一级一根，祖先在左；宽度与「第几级」的横坐标沿用 <see cref="GroupRailShape"/> 的规则（每级减 1、最细一半）。
///   · 分组标题行：祖先各级满高，并向上补满与上一行之间的空隙（与上方连成一条）；本级保持「变短、底端对齐」的标记形状。
///   · 成员行（模组、快捷键项）：所在分组链上的每一级都满高，并向上补满空隙；所以父分组与子分组的竖线一路连到最后一个成员。
///   · 竖线横坐标：第 N 级在 N × 缩进步长处（贴近该级小三角），见 StepX。
///   · 成员缩进：与标题同一套步长，(层级 - 1) × 步长；顶层分组的成员不缩进。
/// 坐标：y 向下为正，0 = 行的上边；负的 y 表示画进上方空隙。
/// </summary>
internal static class GroupRowGeometry
{
    internal readonly struct Rail
    {
        internal readonly int Level;
        internal readonly float X, Y, Width, Height;
        internal Rail(int level, float x, float y, float width, float height) { Level = level; X = x; Y = y; Width = width; Height = height; }
        internal float Bottom => Y + Height;
        public override string ToString() => $"L{Level} x={X} y={Y} w={Width} h={Height}";
    }

    /// <summary>同 <see cref="GroupRailShape.Height"/>：1、3/4、1/2（第三级起保持 1/2）。</summary>
    internal static float HeightFraction(int level) => Math.Max(.5f, 1f - .25f * Math.Max(0, level));

    /// <summary>同 <see cref="GroupRailShape.Width"/>。</summary>
    internal static float Width(float baseWidth, int level) => Math.Max(baseWidth * .5f, baseWidth - Math.Max(0, level));

    /// <summary>同 <see cref="GroupRailShape.X"/>。</summary>
    internal static float X(float left, float baseWidth, float gap, int level)
    {
        float x = left;
        for (int i = 0; i < level; i++) x += Width(baseWidth, i) + gap;
        return x;
    }

    /// <summary>成员行内容（勾选框、序号、名称）的缩进：(depth - 1) × step；depth ≤ 1（顶层或未分组）为 0。</summary>
    internal static float MemberIndent(int depth, float step) => Math.Max(0, depth - 1) * step;

    /// <summary>
    /// 一行的全部竖线。<paramref name="levels"/> = 分组链长度（顶层分组 = 1）；<paramref name="header"/> = 这一行是不是该分组自己的标题；
    /// <paramref name="gapAbove"/> = 本行上边到上一行下边的距离（第一行或不需要连接时传 0）。
    /// </summary>
    /// <summary>2026-11-22（用户实测：子分组竖线离小三角太远）：第 level 根竖线的左边 x = left + level × 缩进步长，
    /// 即每一级的竖线贴在该级标题的小三角左边，不再全部挤在行的最左侧。</summary>
    internal static float StepX(float left, float step, int level) => left + Math.Max(0, level) * step;

    internal static List<Rail> Rails(int levels, bool header, float rowHeight, float gapAbove, float left, float baseWidth, float step)
    {
        var rails = new List<Rail>(Math.Max(0, levels));
        gapAbove = Math.Max(0, gapAbove);
        for (int level = 0; level < levels; level++)
        {
            float x = StepX(left, step, level), width = Width(baseWidth, level);
            bool own = header && level == levels - 1;
            if (own)
            {
                // 本级标题：保留「每深一级变短、底端对齐」的标记，下端与第一个成员行向上补的那一段相接。
                float height = rowHeight * HeightFraction(level);
                rails.Add(new Rail(level, x, rowHeight - height, width, height));
            }
            else rails.Add(new Rail(level, x, -gapAbove, width, rowHeight + gapAbove));
        }
        return rails;
    }

    /// <summary>纵向拉伸锚定（侧栏，VerticalLayoutGroup 里的行高由布局决定）用：底端锚在 0、偏移 0；
    /// 返回顶端锚点比例与顶端偏移（向上为正）。标题行本级 = (高度比例, 0)；其余 = (1, 行间距)，即满高并向上画进行间距。</summary>
    internal static (float TopAnchor, float TopOffset) Stretch(int level, int levels, bool header, float gapAbove)
    {
        if (header && level == levels - 1) return (HeightFraction(level), 0f);
        return (1f, Math.Max(0, gapAbove));
    }
}
