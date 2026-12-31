#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using PEAKLib.ModConfig;
using PEAKLib.ModConfig.Components;

namespace ModConfigEnhance;

internal static class ManagerPagePatch
{
    private static readonly MethodInfo Definition = ManagerSectionReader.Definition;
    private static readonly MethodInfo Section = ManagerSectionReader.Section;
    private static readonly MethodInfo Resolve = typeof(ManagerSettings).GetMethod(nameof(ManagerSettings.Page),
        BindingFlags.Static | BindingFlags.NonPublic)!;

    internal static void Install(Harmony harmony)
    {
        try
        {
            var register = AccessTools.DeclaredMethod(typeof(ModConfigPlugin), "ProcessModEntries", Type.EmptyTypes);
            var filters = typeof(ModSettingsMenu).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
                .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Static |
                    BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                .Where(method => method.Name.StartsWith("<ShouldUseFilterResults>", StringComparison.Ordinal) &&
                    method.ReturnType == typeof(bool) && method.GetParameters().Length == 1 &&
                    method.GetParameters()[0].ParameterType == typeof(IBepInExProperty))
                .Where(ManagerSectionReader.Matches)
                .ToArray();
            if (register == null || !ManagerSectionReader.Matches(register) || filters.Length == 0)
                throw new MissingMethodException("ModConfig section readers");
            var patch = new HarmonyMethod(typeof(ManagerPagePatch), nameof(Remap));
            foreach (var filter in filters) harmony.Patch(filter, transpiler: patch);
            harmony.Patch(register, postfix: new HarmonyMethod(typeof(ManagerPagePatch), nameof(SortPages)), transpiler: patch);
            ManagerSettings.PagesEnabled = true;
        }
        catch (Exception error)
        {
            ManagerSettings.PagesEnabled = false;
            Plugin.Log.LogWarning("[Manager settings] Keeping original sections. " + error.Message);
        }
    }

    internal static IEnumerable<CodeInstruction> Remap(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int replaced = 0;
        for (int index = 0; index < code.Count; index++)
        {
            if (!code[index].Calls(Section)) continue;
            if (index == 0 || !code[index - 1].Calls(Definition))
                throw new InvalidOperationException("Unexpected section read");
            code[index - 1].opcode = OpCodes.Call;
            code[index - 1].operand = Resolve;
            code[index].opcode = OpCodes.Nop;
            code[index].operand = null;
            replaced++;
        }
        if (replaced == 0) throw new InvalidOperationException("Section read unavailable");
        return code;
    }

    private static void SortPages()
    {
        if (ManagerSettings.PagesEnabled && ModSectionNames.TryGetModSections(Plugin.SelfRowName, out var sections))
            sections.Sort(StringComparer.Ordinal);
    }
}
