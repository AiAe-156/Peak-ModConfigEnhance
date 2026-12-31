#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using PEAKLib.ModConfig;
using PEAKLib.ModConfig.Components;
using PEAKLib.UI.Elements;
using TMPro;
using UnityEngine;
using Zorro.UI;

namespace ModConfigEnhance.Overview;

/// <summary>Check the native members used to enter settings and restore the previous page.</summary>
internal static class SettingsNavigationApi
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static MethodInfo ResolveParentMethod()
    {
        var page = typeof(PeakChildPage);
        var menu = typeof(ModSettingsMenu);
        var parent = page.GetMethod("GetParentPage", Instance, null, Type.EmptyTypes, null);
        // Harmony passes the original return value to ParentPostfix by reference.
        if (parent == null || parent.ContainsGenericParameters || parent.ReturnType != typeof((UIPage, PageTransistion)))
            throw new MissingMethodException(page.FullName, "GetParentPage() : (UIPage, PageTransistion)");

        var parentPage = page.GetProperty("ParentPage", Instance);
        if (parentPage?.PropertyType != typeof(UIPage) || parentPage.GetMethod?.IsPublic != true ||
            parentPage.SetMethod?.IsPublic != true || parentPage.GetIndexParameters().Length != 0)
            throw new MissingMemberException(page.FullName, "ParentPage { get; set; }");

        RequireMethod(menu, "RefreshSettings", typeof(void));

        RequireField(menu, "search", typeof(string));
        RequireField(menu, "selectedMod", typeof(string));
        RequireField(menu, "selectedSection", typeof(string));
        RequireField(menu, "FilterValue", typeof(int));
        RequireField(menu, "settings", typeof(List<IBepInExProperty>), writable: false);
        RequireField(menu, "MainPage", page, writable: false);
        RequireGetter(menu, "ModTabs", typeof(ModdedSettingsTABS));
        RequireGetter(menu, "SectionTabs", typeof(ModdedSettingsSectionTABS));
        RequireGetter(menu, "ModTabController", typeof(PeakHorizontalTabs));
        RequireGetter(menu, "SectionTabController", typeof(PeakHorizontalTabs));
        RequireGetter(menu, "Content", typeof(Transform));
        RequireGetter(menu, "FilterDropdown", typeof(PeakDropdown));

        // The menu gives us these objects, but navigation also relies on their own members.
        var setting = typeof(IBepInExProperty);
        RequireGetter(setting, "Pluginfo", typeof(PluginInfo));
        RequireMethod(setting, "GetCategory", typeof(string));
        RequireField(typeof(PeakHorizontalTabs), "Tabs", typeof(List<GameObject>), writable: false);
        RequireGetter(typeof(PeakDropdown), "Dropdown", typeof(TMP_Dropdown));
        var button = typeof(ModdedTABSButton);
        RequireField(button, "category", typeof(string), writable: false);
        RequireGetter(button, "Selected", typeof(bool), writable: true);
        foreach (Type tabs in new[] { typeof(ModdedSettingsTABS), typeof(ModdedSettingsSectionTABS) })
        {
            RequireField(tabs, "selectedButton", button);
            RequireMethod(tabs, "Select", typeof(void), button);
        }
        return parent;
    }

    private static void RequireMethod(Type owner, string name, Type type, params Type[] parameters)
    {
        var method = owner.GetMethod(name, Instance | BindingFlags.ExactBinding, null, parameters, null);
        if (method == null || method.ContainsGenericParameters || method.ReturnType != type)
            throw new MissingMethodException(owner.FullName, name + "(" +
                string.Join(", ", Array.ConvertAll(parameters, p => p.Name)) + ") : " + type.Name);
    }

    private static void RequireField(Type owner, string name, Type type, bool writable = true)
    {
        var field = owner.GetField(name, Instance);
        if (field == null || field.FieldType != type || (writable && field.IsInitOnly))
            throw new MissingFieldException(owner.FullName, name + " : " + type.Name);
    }

    private static void RequireGetter(Type owner, string name, Type type, bool writable = false)
    {
        var property = owner.GetProperty(name, Instance);
        if (property?.PropertyType != type || !property.CanRead || property.GetIndexParameters().Length != 0 ||
            (writable && property.SetMethod?.IsPublic != true))
            throw new MissingMemberException(owner.FullName, name + (writable ? " { get; set; }" : " { get; }") + " : " + type.Name);
    }
}
