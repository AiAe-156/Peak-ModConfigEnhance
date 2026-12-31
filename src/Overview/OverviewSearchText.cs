#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
namespace ModConfigEnhance.Overview;
/// <summary>
/// 所有搜索框共用的匹配（2026-11-23，用户要求「很容易命中」）：查询按空白拆成若干词，每个词都要在任一字段里命中。
/// 一个词命中的方式：原文包含（不分大小写）；或从某个位置起逐字对上——汉字可以用全拼、首字母、任一多音字读音，
/// 也可以直接写这个汉字（中文与拼音混输）；最后一个音节可以只打前半截；字段里的空格与标点可以跳过。
/// 纯逻辑，不引用 Unity；夹具在 验证/搜索拼音_20261123/。
/// </summary>
internal static class OverviewSearchText
{
    private static readonly char[] Blank = { ' ', '\t', '\r', '\n', '\u3000' };
    internal static string[] Terms(string? query) => (query ?? "").Split(Blank, StringSplitOptions.RemoveEmptyEntries);
    internal static bool Matches(string? query, params string?[] values)
    {
        string[] terms = Terms(query);
        return terms.Length == 0 || terms.All(term => values.Any(value => TermMatches(term, value)));
    }
    /// <summary>单个字段、整句查询（按空白拆词，各词都要命中）。</summary>
    internal static bool MatchesText(string? query, string? text) => Matches(query, text);

    internal static bool TermMatches(string term, string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        if (text!.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (!HasLatin(term) || !HasHan(text)) return false;
        string needle = term.ToLowerInvariant();
        var dead = new HashSet<long>(); // 走不通的（位置, 已对上字数）只试一次，保证最坏情况也是线性乘积而不是指数
        for (int start = 0; start < text.Length; start++)
        {
            if (Follow(text, start, needle, 0, dead)) return true;
        }
        return false;
    }
    private static bool Follow(string text, int at, string needle, int used, HashSet<long> dead)
    {
        if (used == needle.Length) return true;
        if (at >= text.Length || used > 0 && !dead.Add((long)at << 32 | (uint)used)) return false;
        char c = text[at], want = needle[used];
        string[] readings = PinyinTable.Readings(c);
        if (readings.Length > 0)
        {
            if (c == want && Follow(text, at + 1, needle, used + 1, dead)) return true; // 混输：直接写这个字
            foreach (string reading in readings)
            {
                if (reading[0] != want) continue;
                int rest = needle.Length - used;
                if (rest <= reading.Length && string.CompareOrdinal(reading, 0, needle, used, rest) == 0) return true; // 末尾音节只打了前半截
                if (rest > reading.Length && string.CompareOrdinal(reading, 0, needle, used, reading.Length) == 0
                    && Follow(text, at + 1, needle, used + reading.Length, dead)) return true; // 全拼
                if (Follow(text, at + 1, needle, used + 1, dead)) return true; // 首字母
            }
            return false;
        }
        if (char.ToLowerInvariant(c) == want) return Follow(text, at + 1, needle, used + 1, dead);
        // 字段里的空格、标点可以跳过（已经对上至少一个字之后）。
        return used > 0 && !char.IsLetterOrDigit(c) && Follow(text, at + 1, needle, used, dead);
    }
    private static bool HasLatin(string value) { foreach (char c in value) if (c < 128 && char.IsLetter(c)) return true; return false; }
    private static bool HasHan(string value) { foreach (char c in value) if (c >= 0x4E00 && c <= 0x9FFF) return true; return false; }
}
