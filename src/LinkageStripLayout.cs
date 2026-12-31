#nullable enable

using System;
using System.Collections.Generic;

namespace ModConfigEnhance;

internal static class LinkageStripLayout
{
    private const float ItemGap = 7f;
    private const float MinButtonWidth = 40f;
    private const float MinMoreWidth = 40f;
    private const float NoMoreLeft = -1f;

    internal static (int Count, float MoreLeft) Fit(float available, IReadOnlyList<float> prefixes, IReadOnlyList<float> widths, float moreWidth)
    {
        if (prefixes is null) throw new ArgumentNullException(nameof(prefixes));
        if (widths is null) throw new ArgumentNullException(nameof(widths));
        int itemCount = widths.Count;
        if (prefixes.Count != itemCount) throw new ArgumentException("Prefixes and widths must have the same length.", nameof(widths));
        if (itemCount == 0) return (0, NoMoreLeft);

        float safeAvailable = SanitizeAtLeast(available, 0f);
        float safeMoreWidth = SanitizeAtLeast(moreWidth, MinMoreWidth);
        float usedWidth = 0f;
        int countBeforeMore = 0;
        float foldedMoreLeft = 0f;

        for (int index = 0; index < itemCount; index++)
        {
            if (index > 0)
            {
                usedWidth += ItemGap;
            }

            usedWidth += SanitizeAtLeast(prefixes[index], 0f);
            usedWidth += SanitizeAtLeast(widths[index], MinButtonWidth);

            if (index + 1 < itemCount)
            {
                float candidateMoreLeft = usedWidth + ItemGap;
                if (candidateMoreLeft + safeMoreWidth <= safeAvailable)
                {
                    countBeforeMore = index + 1;
                    foldedMoreLeft = candidateMoreLeft;
                }
            }
        }

        return usedWidth <= safeAvailable ? (itemCount, NoMoreLeft) : (countBeforeMore, foldedMoreLeft);
    }

    private static float SanitizeAtLeast(float value, float minimum)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= minimum)
        {
            return minimum;
        }

        return value;
    }
}
