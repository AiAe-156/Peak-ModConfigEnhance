#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Linq;

namespace ModConfigEnhance;

internal sealed class LinkageEntry
{
    internal LinkageEntry(string section, string key, IEnumerable<object>? tags, Func<object?> read,
        bool permanentHidden = false, Type? valueType = null)
    {
        Section = section;
        DisplaySection = section;
        Key = key;
        Tags = tags;
        Read = read;
        PermanentHidden = permanentHidden;
        ValueType = valueType;
    }

    internal string Section { get; }
    internal string DisplaySection { get; set; }
    internal string Key { get; }
    internal IEnumerable<object>? Tags { get; }
    internal Func<object?> Read { get; }
    internal bool PermanentHidden { get; set; }
    internal Type? ValueType { get; }
    internal (string Section, string Key) Address => (Section, Key);
    internal string Label => $"[{Section}/{Key}]";
}

internal readonly struct LinkageMetadata
{
    internal LinkageMetadata(string? id, string? group, bool advanced, int? order, bool hasTags, string? parent = null, bool collapsible = false)
    {
        Id = id;
        Group = group;
        Advanced = advanced;
        Order = order;
        HasTags = hasTags;
        Parent = parent;
        Collapsible = collapsible;
    }

    internal string? Id { get; }
    internal string? Group { get; }
    internal bool Advanced { get; }
    internal int? Order { get; }
    internal string? Parent { get; }
    internal bool Collapsible { get; }
    internal bool HasTags { get; }
}

internal readonly struct LinkageState
{
    internal LinkageState(bool visible, bool enabled, string? reason = null, string? error = null)
    {
        Visible = visible;
        Enabled = enabled;
        Reason = reason;
        Error = error;
    }

    internal bool Visible { get; }
    internal bool Enabled { get; }
    internal string? Reason { get; }
    internal string? Error { get; }

    internal (bool Shown, bool Editable) Present(bool nativeVisible, bool searching, bool collapsed)
    {
        bool shown = nativeVisible && (searching || Visible && (!collapsed || Error != null));
        return (shown, shown && Visible && Enabled);
    }
}

/// <summary>Protocol v2 index for one plug-in. Synchronized between MCE and IGMM.</summary>
internal sealed class LinkageEngine
{
    internal const int ProtocolVersion = 2;
    private const int MaxExpressionLength = 1024;
    private const int MaxTerms = 64;
    private const int MaxDepth = 16;
    private const int MaxGroupLength = 256;
    private const int MaxIdLength = 64;
    private static readonly string[] RuleTags = { "ShowIf", "HideIf", "EnableIf", "DisableIf" };
    private static readonly LinkageState Plain = new(true, true);
    private static readonly LinkageState Hidden = new(false, false);
    private static readonly LinkageMetadata InvalidMetadata = new(null, null, false, null, true);

    private readonly Dictionary<LinkageEntry, Row> _rows = new();
    private readonly Dictionary<string, LinkageEntry?> _ids = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Section, string Key), LinkageEntry?> _addresses = new();
    private readonly Dictionary<LinkageEntry, IReadOnlyList<LinkageEntry>> _dependents = new();
    private readonly Action<string> _warn;

    internal LinkageEngine(IEnumerable<LinkageEntry> entries, Action<string> warn)
    {
        _warn = warn;
        foreach (var entry in entries)
        {
            if (_rows.ContainsKey(entry)) continue;
            var row = new Row(entry);
            _rows.Add(entry, row);
            Index(_addresses, entry.Address, row, $"Duplicate address {entry.Label}.");
            if (row.Metadata.Id is string id)
                Index(_ids, id, row, $"Duplicate MCE.Id '{id}'.");
        }

        var reverse = new Dictionary<LinkageEntry, List<LinkageEntry>>();
        foreach (var row in _rows.Values)
        {
            if (row.Error == null && row.Metadata.HasTags)
                Compile(row, reverse);
            if (row.Error != null)
                Warn(row, row.Error);
        }

        BuildHierarchy(reverse);
        BuildWrites();
        foreach (var pair in reverse)
            _dependents.Add(pair.Key, pair.Value.AsReadOnly());
    }

    internal LinkageEntry? ParentOf(LinkageEntry entry) => _rows[entry].Parent?.Entry;
    internal bool IsEffective(LinkageEntry entry)
    {
        var state = Evaluate(entry);
        return state.Visible && state.Enabled;
    }

    private void BuildHierarchy(Dictionary<LinkageEntry, List<LinkageEntry>> reverse)
    {
        foreach (var row in _rows.Values)
        {
            if (row.Error != null || row.Metadata.Parent is not string parent) continue;
            if (_ids.TryGetValue(parent, out var entry))
            {
                if (entry != null) row.Parent = _rows[entry];
                else row.Error = $"Ambiguous parent '{parent}'.";
            }
            else
            {
                var members = _rows.Values.Where(item => item != row && item.Entry.Section == row.Entry.Section
                    && item.Metadata.Group == parent && item.Metadata.Parent != parent && item.Error == null).ToArray();
                if (members.Length == 0 || row.Metadata.Group != null ||
                    members.Any(item => item.Metadata.Parent != members[0].Metadata.Parent))
                    row.Error = $"Unknown or ambiguous parent '{parent}'.";
                else
                {
                    var meta = row.Metadata;
                    row.Metadata = new LinkageMetadata(meta.Id, parent, meta.Advanced, meta.Order, true,
                        members[0].Metadata.Parent, meta.Collapsible);
                    if (row.Metadata.Parent is string owner)
                    {
                        if (_ids.TryGetValue(owner, out var source) && source != null) row.Parent = _rows[source];
                        else row.Error = $"Unknown group owner '{owner}'.";
                    }
                }
            }
        }
        foreach (var row in _rows.Values)
        {
            if (row.Parent == null) continue;
            var chain = new HashSet<Row> { row };
            for (var node = row.Parent; node != null; node = node.Parent)
            {
                if (chain.Add(node) && chain.Count <= MaxDepth + 1) continue;
                foreach (var invalid in chain)
                {
                    invalid.Error ??= "Cyclic or too deep MCE.Parent.";
                    invalid.Parent = null;
                }
                break;
            }
        }
        foreach (var row in _rows.Values)
        {
            if (row.Error != null)
            {
                row.Parent = null;
                Warn(row, row.Error);
            }
            for (var node = row.Parent; node != null; node = node.Parent)
                if (node.Entry.PermanentHidden) row.Entry.PermanentHidden = true;
        }
        var children = _rows.Values.Where(row => row.Parent != null).ToLookup(row => row.Parent!.Entry);
        foreach (var list in reverse.Values)
        {
            var visited = new HashSet<LinkageEntry>(list);
            for (int index = 0; index < list.Count; index++)
                foreach (var child in children[list[index]])
                    if (visited.Add(child.Entry)) list.Add(child.Entry);
        }
    }

    private sealed class Assignment
    {
        internal readonly Row Owner;
        internal readonly string Expression;
        internal readonly HashSet<LinkageEntry> Sources = new();
        internal readonly Predicate<Evaluation> Condition;
        internal readonly LinkageEntry Target;
        internal readonly object Value;
        internal readonly LinkageEntry? ExclusionSource;

        internal Assignment(LinkageEngine engine, Row owner, string text)
        {
            Owner = owner;
            Expression = text;
            var parser = new Parser(engine, text, Sources);
            (Condition, Target, Value) = parser.AssignmentRule();
            if (Value is false && Sources.Count == 1 && Sources.Single() != Target &&
                text.Substring(0, text.IndexOf("=>", StringComparison.Ordinal)).Trim() == engine.Metadata(Sources.Single()).Id)
                ExclusionSource = Sources.Single();
        }
    }

    private readonly List<Assignment[]> _writes = new();
    private readonly Dictionary<LinkageEntry, LinkageEntry> _exclusions = new();
    private bool _applying;
    internal bool HasWrites => _writes.Count != 0 || _exclusions.Count != 0;

    internal bool HasExclusionConflict(LinkageEntry entry) =>
        _exclusions.TryGetValue(entry, out var other) && entry.Read() is true && other.Read() is true;

    private void BuildWrites()
    {
        var pending = new List<Assignment>();
        foreach (var row in _rows.Values.Where(row => row.Error == null))
            foreach (string text in row.Assignments)
            {
                try
                {
                    var rule = new Assignment(this, row, text);
                    if (_rows[rule.Target].Error != null || rule.Sources.Any(source => _rows[source].Error != null))
                        throw new FormatException("Invalid source or target.");
                    pending.Add(rule);
                }
                catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
                {
                    Warn(row, "MCE.SetIf: " + ex.Message);
                }
            }
        foreach (var rule in pending)
        {
            if (rule.ExclusionSource is not LinkageEntry source ||
                !pending.Any(other => other.ExclusionSource == rule.Target && other.Target == source)) continue;
            if (pending.Count(other => other.Target == source || other.Target == rule.Target) == 2)
                _exclusions[source] = rule.Target;
        }
        pending.RemoveAll(rule => _exclusions.ContainsKey(rule.Target));
        while (pending.Count > 0)
        {
            var targets = pending.Select(rule => rule.Target).ToHashSet();
            var ready = pending.GroupBy(rule => rule.Target)
                .Where(group => group.All(rule => !rule.Sources.Overlaps(targets))).ToArray();
            if (ready.Length == 0)
            {
                foreach (var rule in pending) Warn(rule.Owner, "Cyclic MCE.SetIf dependency.");
                break;
            }
            foreach (var group in ready)
            {
                _writes.Add(group.ToArray());
                pending.RemoveAll(rule => rule.Target == group.Key);
            }
        }
    }

    internal void ApplyChanges(IEnumerable<LinkageEntry> changed, Action<LinkageEntry, object> write)
    {
        if (_applying || !HasWrites) return;
        _applying = true;
        try
        {
            var dirty = new HashSet<LinkageEntry>();
            foreach (var source in changed.Reverse())
            {
                if (!dirty.Add(source) || !_exclusions.TryGetValue(source, out var opposite)) continue;
                try
                {
                    if (source.Read() is true && opposite.Read() is true)
                    {
                        write(opposite, false);
                        dirty.Add(opposite);
                    }
                }
                catch (Exception ex) { Warn(_rows[source], ex.Message); }
            }
            foreach (var rules in _writes)
            {
                var target = rules[0].Target;
                object? next = null;
                var values = new Evaluation();
                foreach (var rule in rules)
                {
                    if (!rule.Sources.Overlaps(dirty)) continue;
                    try
                    {
                        if (!rule.Condition(values)) continue;
                        if (next != null && !Equals(next, rule.Value))
                        {
                            Warn(rule.Owner, $"Conflicting MCE.SetIf writes to {target.Label}.");
                            next = null;
                            break;
                        }
                        next = rule.Value;
                    }
                    catch (FormatException ex) { Warn(rule.Owner, ex.Message); }
                }
                if (next == null) continue;
                try
                {
                    if (Equals(target.Read(), next)) continue;
                    write(target, next);
                    if (Equals(target.Read(), next)) dirty.Add(target);
                }
                catch (Exception ex) { Warn(_rows[target], "MCE.SetIf: " + ex.Message); }
            }
        }
        finally { _applying = false; }
    }

    internal LinkageMetadata Metadata(LinkageEntry entry)
    {
        if (!_rows.TryGetValue(entry, out var row)) return default;
        return row.Error == null ? row.Metadata : InvalidMetadata;
    }

    internal IReadOnlyList<LinkageEntry> Dependents(LinkageEntry source) =>
        _dependents.TryGetValue(source, out var rows) ? rows : Array.Empty<LinkageEntry>();

    internal IReadOnlyList<LinkageEntry> Dependents(string section, string key) =>
        _addresses.TryGetValue((section, key), out var source) && source != null
            ? Dependents(source) : Array.Empty<LinkageEntry>();

    // Preview only. Substitution stays in this evaluation, never writes ConfigEntry or SetIf.
    internal LinkageState Evaluate(LinkageEntry entry) => Evaluate(entry, null, null);
    internal LinkageState Evaluate(LinkageEntry entry, LinkageEntry? source, object? alternative)
    {
        if (entry.PermanentHidden) return Hidden;
        if (!_rows.TryGetValue(entry, out var row)) return Plain;
        if (row.Error != null) return new LinkageState(true, true, error: row.Error);
        var parent = row.Parent == null ? Plain : Evaluate(row.Parent.Entry, source, alternative);
        if (parent.Error != null) parent = Plain;
        if (!parent.Visible) return parent;
        if (row.Rules == null) return parent;

        try
        {
            // A value referenced by several rules is read once for this evaluation.
            var values = new Evaluation();
            if (source != null && alternative != null) values.Substitute(source,alternative);
            string? hidden = null;
            string? disabled = parent.Enabled ? null : parent.Reason ?? "Parent";
            for (int i = 0; i < RuleTags.Length; i++)
            {
                var rule = row.Rules[i];
                if (rule == null || rule(values) == (i % 2 == 0)) continue;
                if (i < 2) hidden ??= row.Tags[RuleTags[i]];
                else disabled ??= row.Tags[RuleTags[i]];
            }
            return new LinkageState(hidden == null, disabled == null, hidden ?? disabled);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException)
        {
            Warn(row, ex.Message);
            return new LinkageState(true, true, error: ex.Message);
        }
    }

    internal IEnumerable<(LinkageEntry Source, LinkageEntry Target, string Rule, string Condition)> Relations()
    {
        foreach (var row in _rows.Values)
        {
            if (row.Entry.PermanentHidden || row.Error != null || row.Rules == null) continue;
            foreach (string tag in RuleTags)
            {
                if (!row.Tags.TryGetValue(tag, out string? expression)) continue;
                var operands = new HashSet<LinkageEntry>();
                new Parser(this, expression, operands).Compile();
                foreach (var source in operands)
                    if (!source.PermanentHidden) yield return (source,row.Entry,tag,expression);
            }
        }
        foreach (var group in _writes)
            foreach (var write in group)
                foreach (var source in write.Sources)
                    if (!source.PermanentHidden && !write.Target.PermanentHidden)
                        yield return (source,write.Target,"SetIf",write.Expression);
        foreach (var pair in _exclusions)
            if (!pair.Key.PermanentHidden && !pair.Value.PermanentHidden)
                yield return (pair.Key,pair.Value,"SetIf",pair.Key.Key + " → " + pair.Value.Key + " = false");
    }

    private void Index<TKey>(Dictionary<TKey, LinkageEntry?> index, TKey key, Row row, string duplicate)
        where TKey : notnull
    {
        if (index.TryAdd(key, row.Entry)) return;
        var first = index[key];
        if (first != null) _rows[first].Error ??= duplicate;
        index[key] = null;
        row.Error ??= duplicate;
    }

    private void Compile(Row row, Dictionary<LinkageEntry, List<LinkageEntry>> reverse)
    {
        var sources = new HashSet<LinkageEntry>();
        for (int i = 0; i < RuleTags.Length; i++)
        {
            string tag = RuleTags[i];
            if (!row.Tags.TryGetValue(tag, out string? expression)) continue;
            try
            {
                row.Rules ??= new Predicate<Evaluation>?[RuleTags.Length];
                row.Rules[i] = new Parser(this, expression, sources).Compile();
            }
            catch (FormatException ex)
            {
                row.Error = $"MCE.{tag}: {ex.Message}";
                return;
            }
        }

        if (row.Entry.PermanentHidden) return;
        foreach (var source in sources)
        {
            if (!reverse.TryGetValue(source, out var rows))
                reverse.Add(source, rows = new List<LinkageEntry>());
            rows.Add(row.Entry);
        }
    }

    private LinkageEntry FindSource(string id)
    {
        if (_ids.TryGetValue(id, out var source) && source != null) return source;
        throw new FormatException($"Unknown or ambiguous Id '{id}'.");
    }

    private LinkageEntry FindSource(string section, string key)
    {
        if (_addresses.TryGetValue((section, key), out var source) && source != null) return source;
        throw new FormatException($"Unknown or ambiguous setting [{section}/{key}].");
    }

    private void Warn(Row row, string error)
    {
        if (row.Warned) return;
        row.Warned = true;
        _warn($"{row.Entry.Label} {error}");
    }

    private sealed class Row
    {
        internal Row(LinkageEntry entry)
        {
            Entry = entry;
            if (entry.Tags == null) return;
            bool hasIdTag = false;
            foreach (var tag in entry.Tags)
            {
                if (tag is not string text || !text.StartsWith("MCE.", StringComparison.Ordinal)) continue;
                int equals = text.IndexOf('=');
                string name = equals < 0 ? text.Substring(4) : text.Substring(4, equals - 4);
                if (name is not ("Id" or "Group" or "Order" or "Advanced" or "ShowIf" or "HideIf"
                    or "EnableIf" or "DisableIf" or "Hidden" or "Parent" or "Collapsible" or "SetIf"))
                {
                    Error ??= $"Unknown linkage tag MCE.{name}.";
                    continue;
                }
                if (name == "Id")
                {
                    if (hasIdTag)
                    {
                        Error ??= "Duplicate tag MCE.Id.";
                        Tags.Remove("Id");
                        continue;
                    }
                    hasIdTag = true;
                }
                if (equals < 0)
                {
                    Error ??= $"Missing value for MCE.{name}.";
                    continue;
                }
                int maxLength = name switch
                {
                    "Id" => MaxIdLength,
                    "Group" => MaxGroupLength,
                    _ => MaxExpressionLength
                };
                if (text.Length - equals - 1 > maxLength)
                {
                    Error ??= $"MCE.{name} exceeds {maxLength} characters.";
                    continue;
                }
                if (name == "SetIf")
                {
                    Assignments.Add(text.Substring(equals + 1).Trim());
                    continue;
                }
                if (!Tags.TryAdd(name, text.Substring(equals + 1).Trim()))
                    Error ??= $"Duplicate tag MCE.{name}.";
            }

            Tags.TryGetValue("Id", out string? id);
            if (id != null && (!IsId(id) || bool.TryParse(id, out _)))
            {
                Error ??= "Invalid MCE.Id.";
                id = null;
            }
            Tags.TryGetValue("Group", out string? group);
            if (group != null && (group.Length == 0 || Array.Exists(group.ToCharArray(), char.IsControl)))
                Error ??= "Invalid MCE.Group.";
            bool advanced = false;
            if (Tags.TryGetValue("Advanced", out string? flag) && !bool.TryParse(flag, out advanced))
                Error ??= "MCE.Advanced requires true or false.";
            int? order = null;
            if (Tags.TryGetValue("Order", out string? orderText))
            {
                if (int.TryParse(orderText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number))
                    order = number;
                else
                    Error ??= "MCE.Order requires a signed 32-bit integer.";
            }

            Tags.TryGetValue("Parent", out string? parent);
            if (parent != null && (parent.Length == 0 || parent.Length > MaxGroupLength || parent.Any(char.IsControl)))
                Error ??= "Invalid MCE.Parent.";
            bool collapsible = false;
            if (Tags.TryGetValue("Collapsible", out string? toggle) && !bool.TryParse(toggle, out collapsible))
                Error ??= "MCE.Collapsible requires true or false.";
            if (Tags.TryGetValue("Hidden", out string? hidden))
            {
                if (bool.TryParse(hidden, out bool permanent)) entry.PermanentHidden |= permanent;
                else Error ??= "MCE.Hidden requires true or false.";
            }
            Metadata = new LinkageMetadata(id, group, advanced, order, Tags.Count != 0 || Error != null || Assignments.Count > 0, parent, collapsible);
        }

        internal LinkageEntry Entry { get; }
        internal Dictionary<string, string> Tags { get; } = new(StringComparer.Ordinal);
        internal LinkageMetadata Metadata { get; set; }
        internal Row? Parent { get; set; }
        internal List<string> Assignments { get; } = new();
        internal Predicate<Evaluation>?[]? Rules { get; set; }
        internal string? Error { get; set; }
        internal bool Warned { get; set; }
    }

    private sealed class Evaluation
    {
        private readonly Dictionary<LinkageEntry, object> _values = new();

        internal void Substitute(LinkageEntry source, object value) => _values[source] = value;

        internal object Read(LinkageEntry source)
        {
            if (_values.TryGetValue(source, out object? value)) return value;
            try
            {
                value = source.Read();
            }
            catch (Exception ex)
            {
                throw new FormatException($"Could not read {source.Label} ({ex.GetType().Name}).");
            }
            if (value == null || (source.ValueType != null && !source.ValueType.IsInstanceOfType(value)))
                throw new FormatException($"Unexpected value for {source.Label}.");
            _values.Add(source, value);
            return value;
        }
    }

    private enum Compare { Equal, NotEqual, LessOrEqual, GreaterOrEqual, Less, Greater }

    private static readonly (string Token, Compare Operator)[] Operators =
    {
        ("==", Compare.Equal), ("!=", Compare.NotEqual), ("<=", Compare.LessOrEqual),
        (">=", Compare.GreaterOrEqual), ("<", Compare.Less), (">", Compare.Greater)
    };

    private static Predicate<object> Comparison(Type type, Compare op, string literal, bool quoted)
    {
        bool equality = op is Compare.Equal or Compare.NotEqual;
        if (type == typeof(bool) && equality && !quoted && bool.TryParse(literal, out bool boolean))
            return value => ((bool)value == boolean) == (op == Compare.Equal);
        if (type == typeof(string) && equality && quoted)
            return value => string.Equals((string)value, literal, StringComparison.Ordinal) == (op == Compare.Equal);
        if (type.IsEnum && equality && Array.IndexOf(Enum.GetNames(type), literal) >= 0)
        {
            object member = Enum.Parse(type, literal);
            return value => Equals(value, member) == (op == Compare.Equal);
        }
        if (!quoted && type == typeof(float) &&
            float.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out float single) &&
            !float.IsNaN(single) && !float.IsInfinity(single))
        {
            return value =>
            {
                float number = (float)value;
                if (float.IsNaN(number) || float.IsInfinity(number))
                    throw new FormatException("Expected a finite numeric setting value.");
                return CompareSign(number.CompareTo(single), op);
            };
        }
        if (!quoted && type == typeof(double) &&
            double.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out double precision) &&
            !double.IsNaN(precision) && !double.IsInfinity(precision))
        {
            return value =>
            {
                double number = (double)value;
                if (double.IsNaN(number) || double.IsInfinity(number))
                    throw new FormatException("Expected a finite numeric setting value.");
                return CompareSign(number.CompareTo(precision), op);
            };
        }
        if (!quoted && !type.IsEnum && (Type.GetTypeCode(type) is TypeCode.Byte or TypeCode.SByte
                or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32
                or TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Decimal) &&
            decimal.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal exact))
        {
            return value => CompareSign(Convert.ToDecimal(value, CultureInfo.InvariantCulture).CompareTo(exact), op);
        }
        throw new FormatException($"Invalid comparison or literal '{literal}' for {type.Name}.");
    }

    private static bool CompareSign(int sign, Compare op) => op switch
    {
        Compare.Equal => sign == 0,
        Compare.NotEqual => sign != 0,
        Compare.LessOrEqual => sign <= 0,
        Compare.GreaterOrEqual => sign >= 0,
        Compare.Less => sign < 0,
        Compare.Greater => sign > 0,
        _ => throw new ArgumentOutOfRangeException(nameof(op))
    };

    private static bool IdStart(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '_';
    private static bool IdContinue(char c) => IdStart(c) || c is >= '0' and <= '9' or '-' or '.';

    private static bool IsId(string value)
    {
        if (value.Length is 0 or > MaxIdLength || !IdStart(value[0])) return false;
        foreach (char c in value)
            if (!IdContinue(c)) return false;
        return true;
    }

    // A bounded recursive-descent parser. Only leaves read values, so cyclic references
    // compare the declared values without evaluating other entries' rules.
    private sealed class Parser
    {
        private readonly LinkageEngine _engine;
        private readonly string _text;
        private readonly HashSet<LinkageEntry> _sources;
        private int _position;
        private int _terms;

        internal Parser(LinkageEngine engine, string text, HashSet<LinkageEntry> sources)
        {
            _engine = engine;
            _text = text;
            _sources = sources;
        }

        internal Predicate<Evaluation> Compile()
        {
            var expression = ReadOr(0);
            SkipSpaces();
            if (_position != _text.Length) throw Error("Unexpected input.");
            return expression;
        }

        internal (Predicate<Evaluation>, LinkageEntry, object) AssignmentRule()
        {
            var condition = ReadOr(0);
            if (!Take("=>")) throw Error("Expected =>.");
            SkipSpaces();
            var target = ReadReference();
            if (!Take("=")) throw Error("Expected assignment.");
            SkipSpaces();
            bool quoted = IsQuote(Current);
            string literal = quoted ? ReadQuoted() : ReadWhile(c => !char.IsWhiteSpace(c));
            SkipSpaces();
            if (_position != _text.Length) throw Error("Unexpected assignment input.");
            var type = target.ValueType ?? throw Error("Missing target type.");
            Comparison(type, Compare.Equal, literal, quoted);
            object value = type.IsEnum ? Enum.Parse(type, literal) :
                Convert.ChangeType(literal, type, CultureInfo.InvariantCulture);
            return (condition, target, value);
        }

        private Predicate<Evaluation> ReadOr(int depth)
        {
            var expression = ReadAnd(depth);
            while (Take("||"))
            {
                var left = expression;
                var right = ReadAnd(depth);
                expression = values => left(values) || right(values);
            }
            return expression;
        }

        private Predicate<Evaluation> ReadAnd(int depth)
        {
            var expression = ReadUnary(depth);
            while (Take("&&"))
            {
                var left = expression;
                var right = ReadUnary(depth);
                expression = values => left(values) && right(values);
            }
            return expression;
        }

        private Predicate<Evaluation> ReadUnary(int depth)
        {
            if (depth > MaxDepth) throw Error($"Expression exceeds nesting depth {MaxDepth}.");
            if (Take("!"))
            {
                var operand = ReadUnary(depth + 1);
                return values => !operand(values);
            }
            if (!Take("(")) return ReadTerm();
            var expression = ReadOr(depth + 1);
            if (!Take(")")) throw Error("Expected ')'.");
            return expression;
        }

        private Predicate<Evaluation> ReadTerm()
        {
            if (++_terms > MaxTerms) throw Error($"Expression exceeds {MaxTerms} terms.");
            var source = ReadReference();
            return ReadComparison(source);
        }

        private LinkageEntry ReadReference()
        {
            LinkageEntry source;
            if (Take("["))
            {
                string section = ReadAddressPart('/');
                string key = ReadAddressPart(']');
                source = _engine.FindSource(section, key);
            }
            else
            {
                var id = ReadWhile(IdContinue);
                if (!IsId(id)) throw Error("Expected an Id or [Section/Key].");
                source = _engine.FindSource(id);
            }
            return source;
        }

        private Predicate<Evaluation> ReadComparison(LinkageEntry source)
        {
            _sources.Add(source);

            foreach (var (token, op) in Operators)
            {
                if (!Take(token)) continue;
                SkipSpaces();
                bool quoted = IsQuote(Current);
                string literal = quoted
                    ? ReadQuoted()
                    : ReadWhile(c => !char.IsWhiteSpace(c) && c is not ('&' or '|' or '(' or ')' or '=' or '!'
                        or '<' or '>' or '[' or ']' or '"' or '\''));
                if (!quoted && literal.Length == 0) throw Error("Expected a literal.");
                var compare = source.ValueType == null ? null : Comparison(source.ValueType, op, literal, quoted);
                return values =>
                {
                    var value = values.Read(source);
                    return (compare ?? Comparison(value.GetType(), op, literal, quoted))(value);
                };
            }

            if (source.ValueType != null && source.ValueType != typeof(bool))
                throw Error($"{source.Label} requires a Boolean value for shorthand.");
            return values => values.Read(source) is bool flag
                ? flag : throw new FormatException($"{source.Label} requires a Boolean value for shorthand.");
        }

        private string ReadAddressPart(char terminator)
        {
            string value = IsQuote(Current) ? ReadQuoted() :
                ReadWhile(c => c != terminator && c is not ('/' or '[' or ']' or '"' or '\''));
            if (Current != terminator) throw Error($"Expected '{terminator}' in [Section/Key].");
            ++_position;
            return value;
        }

        private string ReadQuoted()
        {
            char quote = _text[_position++];
            var value = new StringBuilder();
            while (_position < _text.Length)
            {
                char c = _text[_position++];
                if (c == quote) return value.ToString();
                if (c == '\\')
                {
                    c = Current;
                    if (c != quote && c != '\\') throw Error("Invalid quote escape.");
                    ++_position;
                }
                value.Append(c);
            }
            throw Error("Unterminated quoted text.");
        }

        private static bool IsQuote(char c) => c is '"' or '\'';
        private char Current => _position < _text.Length ? _text[_position] : '\0';

        private string ReadWhile(Predicate<char> keepReading)
        {
            int start = _position;
            while (_position < _text.Length && keepReading(Current)) ++_position;
            return _text.Substring(start, _position - start);
        }

        private bool Take(string token)
        {
            SkipSpaces();
            if (_text.Length - _position < token.Length ||
                string.CompareOrdinal(_text, _position, token, 0, token.Length) != 0)
                return false;
            _position += token.Length;
            return true;
        }

        private void SkipSpaces()
        {
            while (_position < _text.Length && char.IsWhiteSpace(Current)) ++_position;
        }

        private FormatException Error(string message) => new($"{message} At character {_position + 1}.");
    }
}
