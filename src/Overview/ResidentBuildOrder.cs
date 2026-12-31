namespace ModConfigEnhance.Overview;

// Captured once per list generation. Scrolling never mutates this order.
// 2026-11-21：与逐行出现共用 RevealOrder（起点、下 1、上 1、下 2、上 2……），结果与原实现逐项相同。
internal static class ResidentBuildOrder
{
    internal static int[] Create(int count,int first) => RevealOrder.Sequence(count,first);
}
