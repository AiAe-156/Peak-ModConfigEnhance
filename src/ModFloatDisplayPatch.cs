#nullable enable
using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using HarmonyLib;
using PEAKLib.ModConfig;
using UnityEngine.UI;
using Zorro.Settings;
using Zorro.Settings.UI;

namespace ModConfigEnhance;

internal static class ModFloatDisplayPatch
{
    private static readonly ConditionalWeakTable<Slider, FloatSettingUI> Bound = new();
    internal static string State { get; private set; } = "not installed";

    internal static void Apply(Harmony harmony)
    {
        try
        {
            BindCell(harmony, typeof(FloatSettingUI), "GetFormattedString");
            var custom = typeof(IBepInExProperty).Assembly.GetType(
                "PEAKLib.ModConfig.SettingOptions.SettingUI.BepInExFloat_SettingUI");
            if (custom != null && typeof(FloatSettingUI).IsAssignableFrom(custom))
                BindCell(harmony, custom, "GetFormattedStringFromFloat");

            var set = AccessTools.DeclaredMethod(typeof(Slider), "Set", new[] { typeof(float), typeof(bool) });
            if (set == null) { State = "display only (Slider.Set unavailable)"; return; }
            harmony.Patch(set, prefix: new HarmonyMethod(typeof(ModFloatDisplayPatch), nameof(SliderPrefix)));
            State = "installed";
        }
        catch (Exception ex) { State = "failed: " + ex.Message; Plugin.Log.LogWarning("[小数显示] 补丁挂载失败：" + ex.Message); }
    }

    private static void BindCell(Harmony harmony, Type type, string formatter)
    {
        var format = AccessTools.DeclaredMethod(type, formatter, new[] { typeof(float) });
        if (format != null && format.ReturnType == typeof(string) && !format.IsStatic)
            harmony.Patch(format, prefix: new HarmonyMethod(typeof(ModFloatDisplayPatch), nameof(Prefix)));

        var setup = AccessTools.DeclaredMethod(type, "Setup", new[] { typeof(Setting), typeof(ISettingHandler) });
        if (setup != null && !setup.IsStatic)
            harmony.Patch(setup, prefix: new HarmonyMethod(typeof(ModFloatDisplayPatch), nameof(BeforeSetup)),
                postfix: new HarmonyMethod(typeof(ModFloatDisplayPatch), nameof(AfterSetup)));
    }

    private static void BeforeSetup(FloatSettingUI __instance)
    {
        if (__instance.slider != null) Bound.Remove(__instance.slider);
    }

    private static void AfterSetup(FloatSettingUI __instance, Setting __0)
    {
        var slider = __instance.slider;
        if (slider == null || !ReferenceEquals(__instance._listeningSetting, __0) || !IsNumber(__instance)) return;
        Bound.Remove(slider);
        Bound.Add(slider, __instance);
    }

    private static bool IsNumber(FloatSettingUI cell) =>
        cell._listeningSetting is FloatSetting setting && setting is IBepInExProperty &&
        setting.GetDisplayType() == FloatSetting.DisplayType.Number;

    private static bool IsBound(Slider slider) =>
        Bound.TryGetValue(slider, out var cell) && cell != null &&
        cell.slider == slider && !slider.wholeNumbers && IsNumber(cell);

    private static void SliderPrefix(Slider __instance, ref float __0, bool __1)
    {
        if (!__1 || !IsBound(__instance) || __0 == __instance.value) return;
        __0 = SliderPrecision.Snap(__0, __instance.minValue, __instance.maxValue);
    }

    internal static float Step(Slider slider, float original) => IsBound(slider)
        ? SliderPrecision.Step(original, slider.minValue, slider.maxValue) : original;

    private static bool Prefix(FloatSettingUI __instance, float __0, ref string __result)
    {
        if (__instance == null || !IsNumber(__instance)) return true;
        var field = __instance.inputField;
        if (field != null && field.isFocused && float.TryParse(field.text, NumberStyles.Float,
                CultureInfo.CurrentCulture, out float typed) && typed == __0)
        {
            __result = field.text;
            return false;
        }

        var setting = (FloatSetting)__instance._listeningSetting!;
        __result = SliderPrecision.Format(__0, setting.MinValue, setting.MaxValue);
        return false;
    }
}
