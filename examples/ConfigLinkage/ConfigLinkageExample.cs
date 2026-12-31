using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using ModConfigEnhance;

namespace ConfigLinkageExample;

[BepInPlugin("com.example.peak.config-linkage-v2", "Config Linkage v2 Example", "1.0.0")]
public sealed class ExamplePlugin : BaseUnityPlugin
{
    private enum DisplayMode { AlwaysOn, Toggle, Hold }

    private ConfigLinkageRuntime? _runtime;
    private ConfigEntry<float>? _toggleSeconds;

    private void Awake()
    {
        BindExamples(Config);
        _runtime = new ConfigLinkageRuntime(Config, message => Logger.LogWarning(message));
        _toggleSeconds = (ConfigEntry<float>)Config[new ConfigDefinition("Display", "Toggle seconds")];
    }

    private void LateUpdate() => _runtime?.Flush();
    private void OnDestroy() => _runtime?.Dispose();

    internal float ActiveToggleSeconds()
    {
        return _runtime != null && _toggleSeconds != null ? _runtime.GetEffective(_toggleSeconds, 0f) : 0f;
    }

    internal static void BindExamples(ConfigFile config)
    {
        config.Bind("Display", "Display mode", DisplayMode.AlwaysOn,
            Describe("All three modes can use the shortcut.", "MCE.Id=Mode", "MCE.Order=10"));
        config.Bind("Display", "Shortcut", KeyCode.F8,
            Describe("Use this shortcut to hide, toggle, or hold the mock display.", "MCE.Order=20"));
        config.Bind("Display", "Toggle seconds", 3f,
            new ConfigDescription("Example duration for Toggle.", new AcceptableValueRange<float>(0.25f, 10f),
                "MCE.ShowIf=Mode==Toggle", "MCE.Parent=Mode", "MCE.Order=10"));
        config.Bind("Display", "Hold seconds", 1f,
            new ConfigDescription("Example duration for Hold.", new AcceptableValueRange<float>(0.25f, 10f),
                "MCE.ShowIf=[Display/Display mode]==Hold", "MCE.Parent=Mode", "MCE.Order=20"));

        config.Bind("Visibility", "Show distance", false,
            Describe("Show mock distance labels.", "MCE.Id=ShowDistance"));
        config.Bind("Visibility", "Show overhead", true,
            Describe("Show mock overhead markers.", "MCE.Id=Overhead"));
        config.Bind("Visibility", "Show edge", false,
            Describe("Show mock edge markers independently.", "MCE.Id=Edge"));
        config.Bind("Visibility", "Privacy mode", false,
            Describe("Disable mock shared marker style controls.", "MCE.Id=Privacy"));

        config.Bind("Style", "Pastel names", false,
            Describe("Color mock names.", "MCE.Id=PastelNames", "MCE.Collapsible=true", "MCE.Group=Colors", "MCE.Order=10"));
        config.Bind("Style", "Pastel distance", false,
            Describe("Color mock distances.", "MCE.Id=PastelDistance", "MCE.ShowIf=ShowDistance", "MCE.Group=Colors", "MCE.Order=20"));
        config.Bind("Style", "Pastel strength", 0.5f,
            new ConfigDescription("Shared strength for names and distances.", new AcceptableValueRange<float>(0f, 1f),
                "MCE.ShowIf=PastelNames||(ShowDistance&&PastelDistance)", "MCE.Group=Colors", "MCE.Advanced=true", "MCE.Order=10"));
        config.Bind("Style", "Marker style", "Compact",
            Describe("Shared by overhead and edge markers.", "MCE.ShowIf=Overhead||Edge",
                "MCE.DisableIf=Privacy", "MCE.Id=Style", "MCE.Group=Markers", "MCE.Order=10"));
        config.Bind("Style", "Marker scale", 1f,
            new ConfigDescription("Only editable for compact markers.", new AcceptableValueRange<float>(0.25f, 3f),
                "MCE.HideIf=!(Overhead||Edge)", "MCE.EnableIf=!Privacy&&Style=='Compact'",
                "MCE.Id=Scale", "MCE.Group=Markers", "MCE.Order=20"));
        config.Bind("Style", "Wide marker gap", 12,
            new ConfigDescription("Extra spacing for large markers.", new AcceptableValueRange<int>(0, 36),
                "MCE.ShowIf=(Overhead||Edge)&&Scale>=1.5", "MCE.Group=Markers", "MCE.Advanced=true"));

        config.Bind("Branches", "Enabled", true, Describe("Show the local controls.",
            "MCE.Id=Master", "MCE.Group=Preset controls", "PEAK.Group=预设控制|Preset controls"));
        config.Bind("Branches", "Use preset", false, Describe("Apply a preset once when enabled.",
            "MCE.Parent=Master", "MCE.ShowIf=Master", "MCE.Id=Preset", "MCE.SetIf=Preset=>Size=16"));
        config.Bind("Branches", "Size", 8, new ConfigDescription("Retained while the branch is inactive.",
            new AcceptableValueRange<int>(1, 24), "MCE.Id=Size", "MCE.Parent=Preset", "MCE.ShowIf=Preset",
            "MCE.Advanced=true"));
        config.Bind("Branches", "Primary", false, Describe("Switch off Secondary.",
            "PEAK.Page=互斥开关|Exclusive switches", "MCE.Id=Primary", "MCE.SetIf=Primary=>Secondary=false"));
        config.Bind("Branches", "Secondary", false, Describe("Switch off Primary.",
            "PEAK.Page=互斥开关|Exclusive switches", "MCE.Id=Secondary", "MCE.SetIf=Secondary=>Primary=false"));
        config.Bind("Internal", "Managed hidden", true, Describe("Never shown by v2.", "MCE.Hidden=true"));

        config.Bind("Internal", "Hidden sentinel", true,
            Describe("Native hidden entry. Search must never reveal it.", "Hidden", "MCE.ShowIf=Overhead"));
    }

    private static ConfigDescription Describe(string text, params object[] tags) => new(text, null, tags);
}
