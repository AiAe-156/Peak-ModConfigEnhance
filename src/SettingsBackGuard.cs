#nullable enable
using System;
using HarmonyLib;
using PEAKLib.ModConfig.Components;
using UnityEngine;
using UnityEngine.InputSystem;
using Zorro.UI;

namespace ModConfigEnhance;

// PauseMenuHandler polls the back action and a boolean sampled in CharacterMovement.Update.
// If movement runs later, the same press can be sampled again and survive into the next frame.
internal static class SettingsBackGuard
{
    private static PauseMenuHandler? _handler;
    private static UIPage? _parent;
    private static int _frame;

    internal static void Install(Harmony harmony)
    {
        try
        {
            var update = AccessTools.DeclaredMethod(typeof(PauseMenuHandler), "Update", Type.EmptyTypes)
                ?? throw new MissingMethodException("PauseMenuHandler.Update");
            harmony.Patch(update,
                prefix: new HarmonyMethod(typeof(SettingsBackGuard), nameof(Before)) { priority = Priority.Last },
                postfix: new HarmonyMethod(typeof(SettingsBackGuard), nameof(After)) { priority = Priority.Last });
        }
        catch (Exception ex) { Plugin.Log.LogWarning("[SettingsBackGuard] " + ex.Message); }
    }

    private static bool Before(PauseMenuHandler __instance, out bool __state)
    {
        __state = false;
        if (!Plugin.IsActive || __instance.currentPage == null) return true;
        var page = __instance.currentPage;
        int age = Time.frameCount - _frame;
        if (_handler != null && (age > 1 || age < 0 ||
            (ReferenceEquals(_handler, __instance) && !ReferenceEquals(_parent, page))))
        {
            _handler = null;
            _parent = null;
        }
        bool returning = ReferenceEquals(_handler, __instance) && ReferenceEquals(_parent, page);
        var local = Character.localCharacter;
        if (local == null || local.input == null) return true;
        var back = __instance.backButton;
        bool backPressed = back != null && back.action != null && back.action.WasPressedThisFrame();
        bool sampled = local.input.pauseWasPressed;
        if (!backPressed && !sampled) return true;
        if (returning)
        {
            bool newPress = backPressed || CharacterInput.action_pause?.WasPressedThisFrame() == true ||
                Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                Gamepad.current?.buttonEast.wasPressedThisFrame == true;
            if (age != 0)
            {
                _handler = null;
                _parent = null;
            }
            if (age == 1 && (!sampled || newPress)) return true;
            if (sampled) local.input.pauseWasPressed = false;
            Plugin.Log.LogInfo($"[SettingsBackGuard] Ignored replay of frame={_frame} at frame={Time.frameCount}, pause={sampled} back={backPressed}");
            return false;
        }
        // Only arm after an input-driven return from the actual mod settings page.
        bool inSettings = page.name == "ModSettings" ||
            (ModSettingsMenu.Instance != null && page == ModSettingsMenu.Instance.MainPage);
        __state = inSettings && (backPressed || CharacterInput.action_pause?.WasPressedThisFrame() == true);
        return true;
    }

    private static void After(PauseMenuHandler __instance, bool __state)
    {
        if (!__state || __instance.currentPage is not PauseMenuSettingsMenuPage) return;
        _handler = __instance;
        _parent = __instance.currentPage;
        _frame = Time.frameCount;
    }
}
