#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ModConfigEnhance;

internal enum LinkSignal { None, Value, Added, Removed }

internal static class LinkageFeedback
{
    internal static bool Participates(LinkageEntry entry, LinkageMetadata metadata) =>
        metadata.HasTags || entry.Tags?.Any(tag => tag is string name &&
            (name == "PEAK.Bilingual" || name.StartsWith("PEAK.Label=", StringComparison.Ordinal))) == true;

    internal static bool ShowSummary(bool expanded, string selected, string category) =>
        !expanded || !string.Equals(selected, category, StringComparison.Ordinal);

    internal static LinkSignal[] Dots(IEnumerable<LinkSignal> signals) =>
        signals.Where(signal => signal != LinkSignal.None).Distinct().OrderBy(signal => signal).ToArray();

    internal static float Height(int depth, bool stacked) =>
        depth == 0 ? 54f : stacked ? 46f : depth == 1 ? 40f : 36f;

    internal static float Strength(float elapsed)
    {
        float remaining = 1f - Math.Clamp((elapsed - .22f) / 1.18f, 0f, 1f);
        return remaining * remaining * (.1f + .9f * remaining);
    }

    internal static float Progress(float from, bool opening, float phase)
    {
        phase = Math.Clamp(phase, 0f, 1f);
        float remaining = 1f - phase;
        return opening ? 1f - (1f - from) * remaining * remaining * remaining
                       : from * remaining * remaining * (1f + 2f * phase);
    }

    internal static float Scroll(float position, float offset, float travel) =>
        travel <= 0 ? position : Math.Clamp(position + offset / travel, 0f, 1f);
}

internal sealed class LinkageChanges
{
    private readonly Dictionary<LinkageEntry, (bool Visible, object? Value)> _last = new();
    private readonly Dictionary<LinkageEntry, (bool Visible, object? Value)> _unread = new();
    private readonly LinkageEngine _engine;

    internal LinkageChanges(LinkageEngine engine, IEnumerable<LinkageEntry> entries)
    {
        _engine = engine;
        foreach (var entry in entries)
            if (!entry.PermanentHidden && LinkageFeedback.Participates(entry,engine.Metadata(entry)))
                _last.Add(entry, Read(entry));
    }

    private (bool Visible, object? Value) Read(LinkageEntry entry) =>
        (_engine.Evaluate(entry).Visible, entry.Read());

    private static LinkSignal Difference((bool Visible, object? Value) before, (bool Visible, object? Value) after)
    {
        if (before.Visible != after.Visible) return after.Visible ? LinkSignal.Added : LinkSignal.Removed;
        return after.Visible && !Equals(before.Value, after.Value) ? LinkSignal.Value : LinkSignal.None;
    }

    internal LinkSignal Track(LinkageEntry entry, bool displayed, bool notify)
    {
        if (!_last.TryGetValue(entry, out var previous)) return LinkSignal.None;
        var current = Read(entry);
        _last[entry] = current;
        var signal = Difference(previous, current);
        if (!notify || displayed) _unread.Remove(entry);
        else if (signal != LinkSignal.None)
        {
            if (!_unread.TryGetValue(entry, out var original)) original = previous;
            if (Difference(original, current) == LinkSignal.None) _unread.Remove(entry);
            else _unread[entry] = original;
        }
        return signal;
    }

    internal IEnumerable<LinkageEntry> Pending => _unread.Keys;
    internal LinkSignal Peek(LinkageEntry entry) =>
        _unread.TryGetValue(entry, out var before) ? Difference(before, _last[entry]) : LinkSignal.None;

    internal LinkSignal Take(LinkageEntry entry)
    {
        var signal = Peek(entry);
        _unread.Remove(entry);
        return signal;
    }

    internal void Clear() => _unread.Clear();
}

internal static class LinkageText
{
    internal static string ShortName(string text, bool english)
    {
        int limit = english ? 16 : 18;
        int[] offsets = System.Globalization.StringInfo.ParseCombiningCharacters(text);
        return offsets.Length <= limit ? text : text.Substring(0, offsets[limit-1]) + "…";
    }

    internal static string Select(string source, bool chinese)
    {
        if (!source.EndsWith(")", StringComparison.Ordinal)) return source;
        int split = source.IndexOf(" (", StringComparison.Ordinal);
        if (split < 1 || split + 3 >= source.Length || !source.Take(split).Any(IsHan)) return source;
        return chinese ? source.Substring(0, split) : source.Substring(split + 2, source.Length - split - 3);
    }

    private static bool IsHan(char character) => character >= '\u3400' && character <= '\u9fff';

    internal static string Resolve(object[] tags, string field, string original, bool chinese)
    {
        bool bilingual = false;
        string prefix = "PEAK." + field + "=";
        foreach (object tag in tags)
        {
            if (tag is not string text) continue;
            if (text == "PEAK.Bilingual") bilingual = true;
            if (!text.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string pair = text.Substring(prefix.Length);
            int separator = pair.IndexOf('|');
            if (separator <= 0 || separator == pair.Length - 1) continue;
            return chinese ? pair.Substring(0, separator) : pair.Substring(separator + 1);
        }
        if (!bilingual) return original;
        if (field == "Description")
        {
            var lines = original.Split('\n');
            var chosen = lines.Where(line => line.Any(IsHan) == chinese).ToArray();
            return chosen.Length == 0 ? original : string.Join("\n", chosen);
        }
        return field is "Label" or "Section" or "Group" ? Select(original, chinese) : original;
    }
}
