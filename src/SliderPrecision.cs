#nullable enable
using System;
using System.Globalization;

namespace ModConfigEnhance;

internal static class SliderPrecision
{
    private static readonly float[] Steps = { 1f, .1f, .01f, .001f, .0001f, .00001f, .000001f, .0000001f };
    private static readonly string[] Formats = { "0", "0.#", "0.##", "0.###", "0.####", "0.#####", "0.######", "0.#######" };

    internal static int Digits(float min, float max)
    {
        float span = max - min;
        if (!(span > 0f) || float.IsInfinity(span)) return -1;
        if (span >= 100f) return 0;
        if (span >= 10f) return 1;
        for (int digits = 2; digits < Steps.Length; digits++)
            if (span >= Steps[digits - 1]) return digits;
        return -1;
    }

    internal static float Snap(float value, float min, float max)
    {
        int digits = Digits(min, max);
        if (digits < 0 || float.IsNaN(value) || float.IsInfinity(value)) return value;
        if (value <= min) return min;
        if (value >= max) return max;
        if (Math.Abs(value) >= 10000000f * Steps[digits]) return value;
        float rounded = (float)Math.Round((decimal)value, digits, MidpointRounding.AwayFromZero);
        return Math.Max(min, Math.Min(rounded, max));
    }

    internal static float Step(float original, float min, float max)
    {
        int digits = Digits(min, max);
        return digits < 0 ? original : Math.Max(original, Steps[digits]);
    }

    internal static string Format(float value, float min, float max)
    {
        int digits = Digits(min, max);
        var culture = CultureInfo.CurrentCulture;
        if (digits < 0) return value.ToString("G7", culture);
        float rounded = Snap(value, min, max);
        if (value == min || value == max || (rounded == 0 && value != 0))
            return value.ToString("G7", culture);
        if (rounded == min || rounded == max) return rounded.ToString("G7", culture);
        if (digits < 2 && value != rounded && Math.Abs(value) < 100000f &&
            (float)Math.Round((decimal)value, 2) == value)
            return value.ToString("0.##", culture);
        return rounded.ToString(Formats[digits], culture);
    }
}
