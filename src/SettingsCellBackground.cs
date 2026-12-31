#nullable enable
using System;
using System.Reflection;
using PEAKLib.ModConfig.Components;
using UnityEngine;
using UnityEngine.UI;

namespace ModConfigEnhance;

// ModConfig sets up the inner input directly, bypassing SettingsUICell.Setup.
// TimeTheme's night-time SettingsUICell.Update postfix reads the native image cache.
internal static class SettingsCellBackground
{
    private static readonly FieldInfo? ImageField = typeof(SettingsUICell).GetField("m_image",
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static bool _warned;

    internal static void Bind(ModSettingsMenu menu)
    {
        if (menu == null || menu.m_spawnedCells == null || !TimeThemeBridge.Available ||
            ImageField?.FieldType != typeof(Image)) return;
        foreach (var cell in menu.m_spawnedCells)
        {
            if (cell == null) continue;
            try
            {
                if (ImageField.GetValue(cell) is Image existing && existing != null) continue;
                // Prefer the native background, never a dropdown, slider or reset button.
                Image? background = cell.GetComponent<Image>() ?? ModConfigPaperStyle.FindBackdrop(cell.gameObject);
                if (background == null)
                {
                    // A custom prefab can have no background at all. Give it a non-rendering
                    // image so the theme cannot paint its controls or receive pointer events.
                    var placeholder = new GameObject("SettingsBackgroundCache", typeof(RectTransform), typeof(Image));
                    placeholder.transform.SetParent(cell.transform, false);
                    background = placeholder.GetComponent<Image>();
                    background.enabled = false;
                    background.raycastTarget = false;
                    placeholder.AddComponent<LayoutElement>().ignoreLayout = true;
                }
                ImageField.SetValue(cell, background);
            }
            catch (Exception ex)
            {
                if (_warned) continue;
                _warned = true;
                Plugin.Log.LogWarning("[SettingsCellBackground] " + ex.Message);
            }
        }
    }
}
