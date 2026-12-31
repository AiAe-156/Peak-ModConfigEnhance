#nullable enable
using System.Collections.Generic;

namespace ModConfigEnhance;

/// <summary>
/// 1.1.2.a：<see cref="ConfigLiveRefresh"/> 的纯逻辑部分（不碰 Unity / BepInEx，便于夹具单测）。
/// 收集「哪些配置项变了」：任意线程 Mark，主线程每帧 Drain 一次；同一帧里同一项改多次只处理一次。
/// </summary>
internal sealed class LiveRefreshQueue<TKey> where TKey : class
{
    private readonly object _gate = new();
    private HashSet<TKey> _pending = new();

    internal bool HasPending
    {
        get { lock (_gate) return _pending.Count > 0; }
    }

    internal void Mark(TKey? key)
    {
        if (key == null) return;
        lock (_gate) _pending.Add(key);
    }

    /// <summary>取走当前全部待处理项；处理期间新 Mark 的留到下一次。</summary>
    internal List<TKey> Drain()
    {
        HashSet<TKey> taken;
        lock (_gate)
        {
            if (_pending.Count == 0) return new List<TKey>();
            taken = _pending;
            _pending = new HashSet<TKey>();
        }
        return new List<TKey>(taken);
    }

    /// <summary>重读前后的值不同才通知单元格；值相同（例如滑条自己写回的回声）不打扰正在拖动 / 输入的控件。</summary>
    internal static bool Changed(object? before, object? after) => !Equals(before, after);
}
