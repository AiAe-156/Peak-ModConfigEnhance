#nullable enable
using System;

namespace ModConfigEnhance;

/// <summary>
/// 1.1.1.a：设置页「Everything」筛选下拉的右缘对齐计算（纯数学，不引用 Unity，夹具 验证/日志导出与筛选对齐_20261120 直接链接本文件）。
/// 输入是量到的下拉框右缘与宽度（页面坐标，相对页面左缘），输出外层要平移多少；量值明显不对（布局还没跑、NaN、离谱）时不动。
/// 用户 2026-11-20 实机：下拉右缘比左栏右缘多出约 105。推断原因：PEAKLib.UI 1.7.1 的内层下拉由外层 VerticalLayoutGroup 摆放，
/// 建页那一帧布局还没跑，量到的内层位置偏左约半个宽度，于是外层被多推了一截（未在游戏内复核）。
/// </summary>
internal static class FilterDropdownAlignment
{
    /// <summary>右缘误差小于它就不动（避免来回抖）。</summary>
    internal const float Tolerance = 0.5f;

    internal enum Verdict
    {
        /// <summary>已对齐，不用动。</summary>
        Aligned,
        /// <summary>按 <see cref="Result.Shift"/> 平移外层。</summary>
        Shift,
        /// <summary>量值不可信（NaN / 无穷 / 宽度为 0 / 偏得离谱），这次不动，等下一帧再量。</summary>
        Rejected,
    }

    internal readonly struct Result
    {
        internal Result(Verdict verdict, float shift, string reason) { Kind = verdict; Shift = shift; Reason = reason; }
        internal Verdict Kind { get; }
        internal float Shift { get; }
        internal string Reason { get; }
    }

    /// <param name="measuredRight">量到的下拉右缘（相对页面左缘）。</param>
    /// <param name="measuredWidth">量到的下拉宽度。</param>
    /// <param name="target">目标右缘（左栏右缘 = SidebarLeft + SidebarWidth）。</param>
    /// <param name="pageWidth">页面宽度，用来判断「离谱」。</param>
    internal static Result Compute(float measuredRight, float measuredWidth, float target, float pageWidth)
    {
        if (!Finite(measuredRight) || !Finite(measuredWidth) || !Finite(target) || !Finite(pageWidth))
            return new Result(Verdict.Rejected, 0f, "nan");
        if (measuredWidth < 1f) return new Result(Verdict.Rejected, 0f, "zero-width");
        if (pageWidth < 1f) return new Result(Verdict.Rejected, 0f, "page-not-laid-out");
        // 右缘落在页面外面一整个页宽以上：肯定是坐标系没换算好（例如画布缩放还没生效），不信。
        if (measuredRight < -pageWidth || measuredRight > pageWidth * 2f) return new Result(Verdict.Rejected, 0f, "out-of-page");
        float shift = target - measuredRight;
        // 一次要挪超过半个页宽也不正常（正常偏差在百位以内）。
        if (Math.Abs(shift) > pageWidth * .5f) return new Result(Verdict.Rejected, 0f, "shift-too-large");
        if (Math.Abs(shift) < Tolerance) return new Result(Verdict.Aligned, 0f, "aligned");
        // 比左栏还宽时仍按右缘对齐（左缘会伸出左栏，属预期）。
        return new Result(Verdict.Shift, shift, measuredWidth > target ? "wider-than-sidebar" : "shift");
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
