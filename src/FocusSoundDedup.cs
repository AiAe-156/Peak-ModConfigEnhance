#nullable enable
namespace ModConfigEnhance;

/// <summary>
/// 0.0.2（用户：聚焦框扫过一些原版按钮时，我们的音效和原版悬停音效叠加）：同一次聚焦只响一种音效的判定，纯逻辑，夹具覆盖。
/// 焦点移动发生在 moveFrame（帧末才决定播不播），原版悬停音效最近一次实际播放在 nativeFrame。
/// - 原版在同一帧或之后响过：算同一次聚焦，原版负责，我们不再叠加。
/// - 原版在前一帧响过：只有响的是同一个控件或其父 / 子级（related）才算同一次——各脚本 Update 先后不定，焦点框可能晚一帧才跟上。
/// - 其余情况由我们响。每次焦点移动只有一个待播项，因此连续扫过时每一步仍有且只有一种声音。
/// </summary>
internal static class FocusSoundDedup
{
    internal static bool ShouldPlay(int moveFrame, int nativeFrame, bool related)
    {
        if (nativeFrame >= moveFrame) return false;
        if (nativeFrame == moveFrame - 1 && related) return false;
        return true;
    }
}
