#nullable enable
using System.Threading;

namespace ModConfigEnhance.Diagnostics;

/// <summary>Lifecycle gate shared by the public host state and the optional log bridge.</summary>
internal static class ManagerActivation
{
    private static int _active;
    private static int _initializing;

    internal static bool IsActive => Volatile.Read(ref _active) == 1;
    internal static bool IsInitializing => Volatile.Read(ref _initializing) == 1;
    internal static bool CanRegisterHost => IsActive || IsInitializing;

    internal static void Begin()
    {
        Volatile.Write(ref _active, 0);
        Volatile.Write(ref _initializing, 1);
    }

    internal static void Complete()
    {
        Volatile.Write(ref _active, 1);
        Volatile.Write(ref _initializing, 0);
    }

    internal static void Fail()
    {
        Volatile.Write(ref _active, 0);
        Volatile.Write(ref _initializing, 0);
    }
}
