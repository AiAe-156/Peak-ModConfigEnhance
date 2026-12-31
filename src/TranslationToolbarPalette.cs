using UnityEngine;
using UnityEngine.UI;

namespace ModConfigEnhance;

// Keep the scenery visible through the two stacked surfaces. Never fade the
// entire CanvasGroup for theming: its alpha is owned by the fold animation.
internal static class TranslationToolbarPalette
{
    internal enum Part { Backdrop, Primary, Secondary, Handle, Text, Arrow }

    internal static Color Get(Part part,bool dark) => part switch
    {
        Part.Backdrop => dark ? new Color(.135f,.103f,.185f,.30f) : new Color(.096f,.152f,.206f,.30f),
        Part.Primary => dark ? new Color(.255f,.196f,.342f,.82f) : new Color(.124f,.233f,.315f,.82f),
        Part.Secondary => dark ? new Color(.167f,.134f,.231f,.74f) : new Color(.103f,.168f,.225f,.74f),
        Part.Handle => dark ? new Color(.31f,.235f,.394f,.40f) : new Color(.146f,.265f,.345f,.40f),
        Part.Arrow => dark ? new Color(.878f,.762f,.961f,.93f) : new Color(.952f,.866f,.677f,.93f),
        _ => dark ? new Color(.915f,.843f,.965f,1f) : new Color(.934f,.906f,.819f,1f)
    };

    internal static void Apply(Graphic target,Part part)
    {
        Color day=Get(part,false),night=Get(part,true);
        target.color=day;
        ModConfigSidebarWidgets.Tint(target,day,night);
        if(ModConfigLook.IsDark)target.color=night;
    }
}
