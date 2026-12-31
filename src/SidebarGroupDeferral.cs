#nullable enable
namespace ModConfigEnhance;

/// <summary>
/// 设置页侧栏分组的「首次显示再建」（2026-11-21，用户选定）：ModConfig 建页（暂停菜单 Start、主菜单进页）时页面多半还没显示，
/// 原来在 builder postfix 里就同步读仓库、建分组标题、排顺序；页面从没打开过也要白做一次完整 Reload。
/// 现在页面没激活时只记一笔，等侧栏第一次 OnEnable 再按原顺序做同样三步（RefreshGroups → ApplyPinOrder → ApplyGroupVisibility）。
/// 建页时页面已经激活的，照旧当场建。纯状态，不依赖 Unity，夹具直接链接。
/// </summary>
internal sealed class SidebarGroupDeferral
{
    private bool _pending;

    internal bool Pending => _pending;

    /// <summary>建页完成时调用：返回 true = 现在就建（页面已激活）；false = 已记下，等首次显示。</summary>
    internal bool BuildNow(bool activeInHierarchy)
    {
        if (activeInHierarchy)
        {
            _pending = false;
            return true;
        }

        _pending = true;
        return false;
    }

    /// <summary>OnEnable 时调用：有待建的分组就取走（只返回一次 true）。</summary>
    internal bool TakePending()
    {
        if (!_pending)
        {
            return false;
        }

        _pending = false;
        return true;
    }
}
