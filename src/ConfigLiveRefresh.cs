#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using PEAKLib.ModConfig;
using PEAKLib.ModConfig.Components;
using UnityEngine;
using Zorro.Settings;

namespace ModConfigEnhance;

/// <summary>
/// 1.1.2.a：其他模组用程序改了自己的配置值（例如选「预设」后在 SettingChanged 里改写子项）时，打开中的模组设置页立即显示新值。
///
/// ModConfig 的设置对象（BepInExFloat / BepInExEnum …）各自缓存一份 Value，只在重建页面（ShowSettings）时
/// RefreshValueFromConfig；单元格只在 Setting.OnSettingChangedExternal() 时刷新（ModConfig 自己的「默认」钮就是这条路，
/// 单元格只用 SetValueWithoutNotify，不会回写配置）。这里补上缺的一环：
///   · 订阅各模组 ConfigFile.SettingChanged / ConfigReloaded，只把变了的项记下（任意线程）；
///   · 常驻对象 LateUpdate 同帧合并处理：对应设置对象 RefreshValueFromConfig，值真的变了才 OnSettingChangedExternal。
/// 页面关着时也刷新缓存值（没有单元格监听时通知是空操作），顺带修好「下拉框停在旧值，再选同一项没反应」。
/// 索引在每次 ShowSettings 之后重建（新模组的设置、ModConfig 清掉的失效设置都跟着变）。不依赖树形侧栏开关。
/// </summary>
internal static class ConfigLiveRefresh
{
    private static readonly LiveRefreshQueue<object> Queue = new();
    private static readonly Dictionary<ConfigEntryBase, List<Setting>> Index = new();
    private static readonly HashSet<ConfigFile> Files = new();
    private static readonly Dictionary<Type, PropertyInfo?> ValueProperties = new();
    private static bool _warned;

    internal static string State { get; private set; } = "未安装";

    internal static void Install(Harmony harmony)
    {
        MethodInfo? showSettings = AccessTools.Method(typeof(ModSettingsMenu), "ShowSettings", Type.EmptyTypes);
        if (showSettings == null)
        {
            State = "找不到 ModSettingsMenu.ShowSettings，未启用";
            Plugin.Log.LogWarning("[即时刷新] " + State + "：其他模组用程序改的配置值要重开设置页才显示。");
            return;
        }
        harmony.Patch(showSettings, postfix: new HarmonyMethod(typeof(ConfigLiveRefresh), nameof(ShowSettingsPostfix))
        {
            priority = Priority.Last
        });
        var host = new GameObject("MCE_ConfigLiveRefresh") { hideFlags = HideFlags.HideInHierarchy };
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.AddComponent<Runner>();
        State = "已启用";
    }

    private static void ShowSettingsPostfix(ModSettingsMenu __instance)
    {
        SettingsCellBackground.Bind(__instance);
        try
        {
            RebuildIndex();
            ConfigLinkagePage.Bind(__instance);
        }
        catch (Exception ex) { WarnOnce("[即时刷新] 建立设置索引失败：" + ex.Message); }
    }

    private static void RebuildIndex()
    {
        SettingsHandler? handler = SettingsHandler.Instance;
        if (handler == null) return;
        Index.Clear();
        var properties = new List<IBepInExProperty>();
        var files = new HashSet<ConfigFile>();
        foreach (Setting setting in handler.GetAllSettings())
        {
            if (setting is not IBepInExProperty property) continue;
            ConfigEntryBase? entry = property.ConfigBase;
            if (entry == null) continue;
            if (!Index.TryGetValue(entry, out List<Setting>? list)) Index[entry] = list = new List<Setting>(1);
            list.Add(setting);
            properties.Add(property);
            files.Add(entry.ConfigFile);
        }
        files.UnionWith(ConfigLinkagePage.RefreshSources(properties));
        foreach (var group in properties.GroupBy(property => property.ConfigBase.ConfigFile))
        {
            var owner = group.First().Pluginfo;
            if (owner == null) continue;
            try { Register(group.Key, owner.Metadata.GUID); }
            catch (Exception ex) { WarnOnce("[Config linkage] " + ex.Message); }
        }
        Files.RemoveWhere(file =>
        {
            if (files.Contains(file)) return false;
            file.SettingChanged -= OnSettingChanged;
            file.ConfigReloaded -= OnConfigReloaded;
            return true;
        });
        foreach (ConfigFile file in files)
        {
            if (!Files.Add(file)) continue;
            file.SettingChanged += OnSettingChanged;
            file.ConfigReloaded += OnConfigReloaded;
        }
    }

    internal static object? LinkageValue(ConfigEntryBase entry) => entry.BoxedValue;

    private static void OnSettingChanged(object sender, SettingChangedEventArgs args) => Queue.Mark(args?.ChangedSetting);

    private static void OnConfigReloaded(object sender, EventArgs args) => Queue.Mark(sender as ConfigFile);

    private static void Flush()
    {
        var changed = new HashSet<ConfigEntryBase>();
        foreach (object item in Queue.Drain())
        {
            if (item is ConfigEntryBase entry)
            {
                changed.Add(entry);
            }
            else if (item is ConfigFile file)
            {
                changed.UnionWith(((IDictionary<ConfigDefinition, ConfigEntryBase>)file).Values);
            }
        }
        foreach (ConfigEntryBase entry in changed) RefreshEntry(entry);
        ConfigLinkagePage.Refresh(changed);
    }

    private static void RefreshEntry(ConfigEntryBase entry)
    {
        if (!Index.TryGetValue(entry, out List<Setting>? settings)) return;
        foreach (Setting setting in settings)
        {
            try
            {
                if (setting is not IBepInExProperty property) continue;
                PropertyInfo? value = ValueProperty(setting.GetType());
                object? before = value?.GetValue(setting);
                property.RefreshValueFromConfig();
                // 读不到 Value 时照样通知：单元格只做 SetValueWithoutNotify，多通知一次无害。
                if (value == null || LiveRefreshQueue<object>.Changed(before, value.GetValue(setting)))
                    setting.OnSettingChangedExternal();
            }
            catch (Exception ex)
            {
                WarnOnce($"[即时刷新] 刷新「{entry.Definition.Section} / {entry.Definition.Key}」失败：{ex.Message}");
            }
        }
    }

    private static PropertyInfo? ValueProperty(Type type)
    {
        if (!ValueProperties.TryGetValue(type, out PropertyInfo? property))
            ValueProperties[type] = property = AccessTools.Property(type, "Value");
        return property;
    }

    private static void WarnOnce(string message)
    {
        if (_warned) return;
        _warned = true;
        Plugin.Log.LogWarning(message);
    }

    private static readonly Dictionary<ConfigFile, ConfigLinkageRuntime> Runtimes = new();

    private static void Register(ConfigFile file, string guid)
    {
        LinkageLanguage.Register(file);
        if (Runtimes.TryGetValue(file, out var previous))
        {
            if (previous.MatchesBindings()) return;
            previous.Dispose();
            Runtimes.Remove(file);
        }
        if (!file.Any(pair => pair.Value.Description.Tags.Any(tag =>
            tag is string text && text.StartsWith("MCE.", StringComparison.Ordinal)))) return;
        Runtimes[file] = new ConfigLinkageRuntime(file,
            detail => ConfigLinkagePage.Warn(guid, detail), LinkageValue, (target, value) =>
            {
                target.BoxedValue = value;
            });
    }

    private sealed class Runner : MonoBehaviour
    {
        private void Start()
        {
            foreach (var plugin in BepInEx.Bootstrap.Chainloader.PluginInfos.Values.ToArray())
            {
                if (plugin.Instance == null) continue;
                try { Register(plugin.Instance.Config, plugin.Metadata.GUID); }
                catch (Exception ex) { WarnOnce("[Config linkage] " + ex.Message); }
            }
        }

        private void OnDestroy()
        {
            foreach (var runtime in Runtimes.Values) runtime.Dispose();
            Runtimes.Clear();
            ConfigLinkagePage.Release();
        }

        private void LateUpdate()
        {
            try
            {
                foreach (var runtime in Runtimes.Values) runtime.Flush();
                if (Queue.HasPending) Flush();
                LinkageLanguage.Tick();
                ConfigLinkagePage.Tick();
            }
            catch (Exception ex) { WarnOnce("[即时刷新] 处理配置变化失败：" + ex.Message); }
        }
    }
}
