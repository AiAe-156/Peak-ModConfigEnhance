#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;

namespace ModConfigEnhance;

internal sealed class ConfigLinkageRuntime : IDisposable
{
    private const string RegistryKey = "PEAK.MCE.Linkage.v2.Hosts";
    private static ConditionalWeakTable<ConfigFile, Func<ConfigEntryBase, object?>> Hosts
    {
        get
        {
            var domain = AppDomain.CurrentDomain;
            lock (domain)
            {
                if (domain.GetData(RegistryKey) is ConditionalWeakTable<ConfigFile, Func<ConfigEntryBase, object?>> hosts)
                    return hosts;
                var table = new ConditionalWeakTable<ConfigFile, Func<ConfigEntryBase, object?>>();
                domain.SetData(RegistryKey, table);
                return table;
            }
        }
    }

    private readonly ConfigFile _file;
    private readonly Dictionary<ConfigEntryBase, LinkageEntry> _entries = new();
    private readonly Dictionary<LinkageEntry, ConfigEntryBase> _targets = new();
    private readonly Dictionary<ConfigEntryBase, object?> _previous = new();
    private readonly List<ConfigEntryBase> _pending = new();
    private readonly LinkageEngine _engine;
    private readonly Func<ConfigEntryBase, object?>? _host;
    private readonly Action<ConfigEntryBase, object> _write;
    private bool _disposed;
    internal int Count => _entries.Count;
    internal bool MatchesBindings() => Count == _file.Count &&
        _file.All(pair => _entries.TryGetValue(pair.Value, out var linked) &&
            linked.Address == (pair.Key.Section, pair.Key.Key));

    internal ConfigLinkageRuntime(ConfigFile file, Action<string> warn,
        Func<ConfigEntryBase, object?>? host = null, Action<ConfigEntryBase, object>? write = null)
    {
        _file = file;
        _host = host;
        _write = write ?? ((entry, value) => entry.BoxedValue = value);
        foreach (var pair in file)
        {
            var entry = pair.Value;
            var tags = entry.Description.Tags;
            var linked = new LinkageEntry(pair.Key.Section, pair.Key.Key, tags, () => Read(entry),
                tags.Contains("Hidden"), entry.SettingType);
            _entries.Add(entry, linked);
            _targets.Add(linked, entry);
            _previous.Add(entry, Read(entry));
        }
        _engine = new LinkageEngine(_entries.Values, warn);
        if (host != null) Hosts.Add(file, host);
        if (_engine.HasWrites) file.SettingChanged += Changed;
    }

    private object? Read(ConfigEntryBase entry) => _host != null ? _host(entry) :
        Hosts.TryGetValue(_file, out var reader) ? reader(entry) : entry.BoxedValue;

    internal bool IsEffective(ConfigEntryBase entry) =>
        _entries.TryGetValue(entry, out var linked) && _engine.IsEffective(linked);

    internal T GetEffective<T>(ConfigEntry<T> entry, T fallback) =>
        IsEffective(entry) ? (T)Read(entry)! : fallback;

    private void Changed(object? sender, SettingChangedEventArgs args) => Mark(args.ChangedSetting);

    internal void Mark(ConfigEntryBase entry)
    {
        lock (_pending)
        {
            _pending.Remove(entry);
            _pending.Add(entry);
        }
    }

    internal void Flush()
    {
        if (_disposed || !_engine.HasWrites) return;
        ConfigEntryBase[] pending;
        lock (_pending)
        {
            if (_pending.Count == 0) return;
            pending = _pending.ToArray();
            _pending.Clear();
        }
        bool delegated = _host == null && Hosts.TryGetValue(_file, out _);
        var changed = new List<LinkageEntry>();
        foreach (var entry in pending)
        {
            if (!_entries.TryGetValue(entry, out var linked)) continue;
            var current = Read(entry);
            // An off/on cycle can restore the initial value yet win a simultaneous exclusion.
            if (Equals(_previous[entry], current) && !_engine.HasExclusionConflict(linked)) continue;
            _previous[entry] = current;
            changed.Add(linked);
        }
        if (delegated || changed.Count == 0) return;
        _engine.ApplyChanges(changed, (target, value) =>
        {
            var entry = _targets[target];
            if (entry.Description.AcceptableValues?.IsValid(value) == false)
                throw new FormatException("Value outside acceptable range.");
            _write(entry, value);
            _previous[entry] = Read(entry);
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_host != null) Hosts.Remove(_file);
        if (_engine.HasWrites) _file.SettingChanged -= Changed;
    }
}
