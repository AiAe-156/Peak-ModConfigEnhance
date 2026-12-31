#nullable enable
using System;
using System.IO;

namespace ModConfigEnhance.Diagnostics;

/// <summary>
/// 1.1.1.a（同 IGMM 0.0.2）：导出诊断信息里「这一份副本是否本次加载」的判断。同一个 GUID 装了两份（重复副本）时，
/// Chainloader 只加载其中一份；以前只看 GUID，两份都会写成 loaded=true。现在还要比对 <c>PluginInfo.Location</c> 与这份副本的路径。
/// 纯字符串逻辑，不引用 Unity / BepInEx，日志诊断夹具直接链接本文件。
/// </summary>
internal static class PluginCopyMatch
{
    /// <param name="guidLoaded">Chainloader 里有这个 GUID 且实例在跑。</param>
    /// <param name="loadedLocation">Chainloader 记录的那一份的 DLL 路径（可能为空）。</param>
    /// <param name="copyLocation">这一行（这份副本）的路径。</param>
    internal static bool IsLoadedCopy(bool guidLoaded, string? loadedLocation, string? copyLocation)
    {
        if (!guidLoaded) return false;
        // Chainloader 没记路径（极少见，例如脚本引擎加载的插件）：退回只看 GUID 的旧判断。
        if (string.IsNullOrWhiteSpace(loadedLocation)) return true;
        if (string.IsNullOrWhiteSpace(copyLocation)) return false;
        return SamePath(loadedLocation!, copyLocation!);
    }

    internal static bool SamePath(string a, string b) => string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path)
    {
        string unified = path.Trim().Replace('/', '\\');
        try { unified = Path.GetFullPath(unified); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException) { }
        return unified.Replace('/', '\\').TrimEnd('\\');
    }
}
