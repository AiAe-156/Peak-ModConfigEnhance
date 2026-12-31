#nullable enable
using System;
using System.Reflection;
using HarmonyLib;
using PEAKLib.ModConfig.Components;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Zorro.UI;

namespace ModConfigEnhance;

// Only a synchronous refresh of the already open pause menu counts as a room refresh.
// Never reopen a closed page or suppress the room callback, player list or audio controls.
internal static class JoinSettingsGuard
{
    [ThreadStatic] private static Cycle? _current;
    private static bool _installed;

    private sealed class Cycle
    {
        internal readonly PauseMenuHandler Handler;
        internal readonly UIPage Page;
        internal readonly ModSettingsMenu? Menu;
        internal readonly int Frame = Time.frameCount;
        internal readonly string Event;
        internal readonly GameObject? Focus;
        internal readonly (ScrollRect View, RectTransform Content, Vector2 Position)[] Scrolls;
        internal Action? Cleanup;
        internal bool Disabled, Enabling, Resume;

        internal Cycle(PauseMenuHandler handler, UIPage page, ModSettingsMenu? menu, string roomEvent)
        {
            Handler = handler;
            Menu = menu;
            Page = page;
            Event = roomEvent;
            var selected = EventSystem.current == null ? null : EventSystem.current.currentSelectedGameObject;
            if (selected != null && selected.transform.IsChildOf(Page.transform)) Focus = selected;
            var views = Page.GetComponentsInChildren<ScrollRect>(false);
            Scrolls = new (ScrollRect, RectTransform, Vector2)[views.Length];
            for (int i = 0; i < views.Length; ++i)
            {
                var content = views[i].content;
                Scrolls[i] = (views[i], content, content != null ? content.anchoredPosition : default);
            }
        }

        internal bool SamePage => Plugin.IsActive && Time.frameCount == Frame && Handler != null &&
            Page != null && Handler.currentPage == Page && Page.gameObject.activeSelf &&
            (Page is Overview.OverviewPage || Menu != null && Menu.MainPage == Page);

        internal void Complete()
        {
            if (!SamePage || !Page.gameObject.activeInHierarchy)
            {
                Cleanup?.Invoke();
                return;
            }
            if (!Disabled) return;
            if (Resume && Menu != null && Menu.isActiveAndEnabled) SettingsCellReveal.Resume(Menu);
            var events = EventSystem.current;
            if (Focus != null && Focus.activeInHierarchy && events != null && !events.alreadySelecting &&
                events.currentSelectedGameObject == null) events.SetSelectedGameObject(Focus);
            foreach (var (view, content, position) in Scrolls)
            {
                if (view == null || content == null || view.content != content) continue;
                if (content.anchoredPosition != position) content.anchoredPosition = position;
            }
        }
    }

    internal static void Install(Harmony harmony)
    {
        try
        {
            var callbacks = AccessTools.TypeByName("Photon.Realtime.InRoomCallbacksContainer");
            var join = callbacks == null ? null : AccessTools.DeclaredMethod(callbacks, "OnPlayerEnteredRoom");
            var leave = callbacks == null ? null : AccessTools.DeclaredMethod(callbacks, "OnPlayerLeftRoom");
            var disable = AccessTools.DeclaredMethod(typeof(PauseMenuHandler), "OnDisable", Type.EmptyTypes);
            var enable = AccessTools.DeclaredMethod(typeof(PauseMenuHandler), "OnEnable", Type.EmptyTypes);
            var menuEnable = AccessTools.DeclaredMethod(typeof(ModSettingsMenu), "OnEnable", Type.EmptyTypes);
            var transition = AccessTools.DeclaredMethod(typeof(UIPageHandler), "TransistionToPage",
                new[] { typeof(UIPage), typeof(PageTransistion) });
            if (join == null || disable == null || enable == null || transition == null)
                throw new MissingMethodException("Pause menu callbacks");
            HarmonyMethod Hook(string name) => new(typeof(JoinSettingsGuard), name) { priority = Priority.First };
            harmony.Patch(disable, prefix: Hook(nameof(Disabled)));
            harmony.Patch(enable, prefix: Hook(nameof(Enabling)), finalizer: Hook(nameof(Enabled)));
            harmony.Patch(transition, prefix: Hook(nameof(AllowTransition)));
            harmony.Patch(join, prefix: Hook(nameof(Begin)), finalizer: Hook(nameof(End)));
            _installed = true;
            if (leave != null) harmony.Patch(leave, prefix: Hook(nameof(Begin)), finalizer: Hook(nameof(End)));
            else Plugin.Log.LogWarning("[JoinSettingsGuard] Missing OnPlayerLeftRoom");
            if (menuEnable != null) harmony.Patch(menuEnable, prefix: Hook(nameof(AllowMenuReselect)));
        }
        catch (Exception ex) { Plugin.Log.LogWarning("[JoinSettingsGuard] " + ex.Message); }
    }

    // The pause home page is inactive while browsing the overview. Resolve its
    // handler even then, without relying on the separate ModConfig settings tab.
    internal static PauseMenuHandler? OpenOverviewHandler()
    {
        var gui = GUIManager.instance;
        if (gui == null || gui.pauseMenuMainPage == null) return null;
        var handler = gui.pauseMenuMainPage.GetComponentInParent<PauseMenuHandler>(true);
        return handler != null && handler.currentPage is Overview.OverviewPage page &&
            page != null && page.gameObject.activeInHierarchy ? handler : null;
    }

    private static void Begin(MethodBase __originalMethod, out Cycle? __state)
    {
        __state = _current;
        _current = null;
        if (!_installed || !Plugin.IsActive) return;
        try
        {
            var overview = OpenOverviewHandler();
            if (overview != null)
            {
                _current = new Cycle(overview, overview.currentPage, null, __originalMethod.Name);
                return;
            }
            var menu = ModSettingsMenu.Instance;
            if (menu == null || menu.MainPage == null || !menu.MainPage.gameObject.activeInHierarchy) return;
            var handler = menu.MainPage.GetComponentInParent<PauseMenuHandler>();
            if (handler == null || handler.currentPage != menu.MainPage) return;
            _current = new Cycle(handler, menu.MainPage, menu, __originalMethod.Name);
        }
        catch (Exception ex) { Plugin.Log.LogWarning("[JoinSettingsGuard] " + ex.Message); }
    }

    private static void End(Cycle? __state)
    {
        var cycle = _current;
        _current = __state;
        try { cycle?.Complete(); }
        catch (Exception ex) { Plugin.Log.LogWarning("[JoinSettingsGuard] " + ex.Message); }
    }

    // Child OnDisable can run before its parent. Delay destructive cleanup only until
    // this callback ends, then perform it if the page really closed.
    internal static bool DeferClose(UIPage? page, Action cleanup)
    {
        if (_current is not { } cycle || page == null || page != cycle.Page || !cycle.SamePage) return false;
        cycle.Cleanup += cleanup;
        return true;
    }

    private static void Disabled(PauseMenuHandler __instance)
    {
        if (_current is not { } cycle || !ReferenceEquals(cycle.Handler, __instance) || !cycle.SamePage) return;
        cycle.Disabled = true;
        cycle.Enabling = false;
    }

    private static void Enabling(PauseMenuHandler __instance)
    {
        if (_current is { Disabled: true } cycle && ReferenceEquals(cycle.Handler, __instance) && cycle.SamePage)
            cycle.Enabling = true;
    }

    private static void Enabled(PauseMenuHandler __instance)
    {
        if (_current is { } cycle && ReferenceEquals(cycle.Handler, __instance)) cycle.Enabling = false;
    }

    // ModConfig.OnEnable normally reselects the mod, rebuilding its section, filters
    // and cells. Keep the existing tree for this reactivation only.
    private static bool AllowMenuReselect(ModSettingsMenu __instance)
    {
        if (_current is not { Disabled: true } cycle || !ReferenceEquals(cycle.Menu, __instance) ||
            !cycle.SamePage) return true;
        cycle.Resume = true;
        return false;
    }

    private static bool AllowTransition(UIPageHandler __instance, UIPage __0)
    {
        if (_current is not { Enabling: true } cycle || __0 is not PauseMenuMainPage ||
            !ReferenceEquals(cycle.Handler, __instance) || !cycle.SamePage) return true;
        cycle.Enabling = false;
        Plugin.Log.LogInfo($"[JoinSettingsGuard] {cycle.Event} kept {cycle.Page.name} during pause menu refresh, frame={cycle.Frame}");
        return false;
    }
}
