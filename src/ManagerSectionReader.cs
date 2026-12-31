#nullable enable
using System;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;

namespace ModConfigEnhance;

internal static class ManagerSectionReader
{
    internal static readonly MethodInfo Definition = typeof(ConfigEntryBase).GetProperty(nameof(ConfigEntryBase.Definition))!.GetMethod!;
    internal static readonly MethodInfo Section = typeof(ConfigDefinition).GetProperty(nameof(ConfigDefinition.Section))!.GetMethod!;

    internal static bool Matches(MethodInfo method)
    {
        byte[]? body = method.GetMethodBody()?.GetILAsByteArray();
        if (body == null) return false;
        for (int offset = 0; offset + 10 <= body.Length; offset++)
        {
            if (!Call(body[offset]) || !Call(body[offset + 5])) continue;
            int first = BitConverter.ToInt32(body, offset + 1);
            int second = BitConverter.ToInt32(body, offset + 6);
            if ((first >> 24) != 10 || (second >> 24) != 10) continue;
            if (Equals(method.Module.ResolveMethod(first), Definition) &&
                Equals(method.Module.ResolveMethod(second), Section)) return true;
        }
        return false;
    }

    private static bool Call(byte opcode) => opcode == OpCodes.Callvirt.Value || opcode == OpCodes.Call.Value;
}
