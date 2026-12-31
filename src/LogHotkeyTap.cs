#nullable enable
using System;

namespace ModConfigEnhance;

/// <summary>
/// 1.1.1.a：「快速连按两次」判定（双击 ` 开关日志窗口用）。纯逻辑、不引用 Unity，夹具直接链接本文件。
/// 第一次按下只记时间；在间隔内再按一次算双击（触发后清零，第三下重新计）；超时的第二下当成新的第一下。
/// </summary>
internal sealed class LogHotkeyTap
{
    internal const float DefaultInterval = .35f, MinInterval = .15f, MaxInterval = 1f;
    private double _first = double.NegativeInfinity;

    /// <summary>按下一次。返回 true 表示这一下构成双击。</summary>
    internal bool Press(double now, float interval)
    {
        double window = ClampInterval(interval);
        if (now >= _first && now - _first <= window)
        {
            _first = double.NegativeInfinity;
            return true;
        }

        _first = now;
        return false;
    }

    /// <summary>打字、录键等不该算数的按下：把已记的第一下作废。</summary>
    internal void Reset() => _first = double.NegativeInfinity;

    /// <summary>配置里的间隔：非数值或越界时收回到 0.15～1 秒（非数值用默认 0.35）。</summary>
    internal static float ClampInterval(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return DefaultInterval;
        return Math.Min(MaxInterval, Math.Max(MinInterval, value));
    }
}
