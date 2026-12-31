#nullable enable
using System.Collections;
using System.Collections.Generic;
using PEAKLib.ModConfig.Components;
using PEAKLib.UI;
using PEAKLib.UI.Elements;
using ModConfigEnhance.Overview;
using UnityEngine;
using UnityEngine.UI;

namespace ModConfigEnhance;

/// <summary>
/// 左栏的逐行出现：与原版设置页 / ModConfig 右侧单元格同一套做法——每行一个 CanvasGroup，alpha 从 0 Lerp 到 1，
/// 每行间隔 <see cref="Interval"/> 秒，出现时播单元格预制体上的 <c>fadeInSFX</c>（借 <c>Templates.SettingsCellPrefab</c> 的那份）。
/// 页面每次打开时模组列表跑一遍；选中模组、分区行重建时分区行跑一遍。
/// </summary>
internal sealed class SidebarCascade : MonoBehaviour
{
    private const float Interval = 0.05f;
    private const float LerpSpeed = 10f;

    internal PeakHorizontalTabs? ModTabs;
    internal GameObject? Header;

    private static SFX_Instance? _sfx;
    private static bool _sfxResolved;

    private Coroutine? _modRun;
    private Coroutine? _sectionRun;
    private readonly List<CanvasGroup> _modFading = new List<CanvasGroup>();
    private readonly List<CanvasGroup> _sectionFading = new List<CanvasGroup>();
    private readonly List<CanvasGroup> _modPrepared = new List<CanvasGroup>();
    private readonly List<CanvasGroup> _sectionPrepared = new List<CanvasGroup>();

    private static SFX_Instance? Sfx
    {
        get
        {
            if (!_sfxResolved)
            {
                _sfxResolved = true;
                try
                {
                    SettingsUICell? cell = Templates.SettingsCellPrefab != null ? Templates.SettingsCellPrefab.GetComponent<SettingsUICell>() : null;
                    _sfx = cell != null ? cell.fadeInSFX : null;
                }
                catch
                {
                    _sfx = null;
                }
            }

            return _sfx;
        }
    }

    private static SFX_Instance? _focusSfx;

    /// <summary>
    /// 焦点框移到新控件时的那一声：逐行载入同一段音色，但用自己的一份副本（ScriptableObject 复制，不动游戏资源）。
    /// 实测修正（2026-11-17，用户：太小声）：逐行载入的音量本来压得低，一页几十行连响才不吵；单独一声就听不清。
    /// 副本把音量提到约 0.6（原值的两倍起、上限 0.85，接近游戏按钮音），并改成 2D、去掉资源自带的冷却：
    /// 原来 Play() 在世界原点放 3D 声，离相机远还会再衰减一截；冷却由调用方「同一控件不重响」管。
    /// </summary>
    internal static void PlayFocusSound()
    {
        if (_focusSfx == null)
        {
            SFX_Instance? source = Sfx;
            if (source == null) return;
            _focusSfx = Object.Instantiate(source);
            _focusSfx.name = source.name + " (MCE focus)";
            _focusSfx.hideFlags = HideFlags.HideAndDontSave;
            if (_focusSfx.settings != null)
            {
                float original = _focusSfx.settings.volume;
                _focusSfx.settings.volume = Mathf.Min(0.85f, Mathf.Max(original * 2f, 0.6f));
                _focusSfx.settings.spatialBlend = 0f;
                _focusSfx.settings.cooldown = 0f;
                Plugin.Log.LogInfo($"[焦点音效] 音量 {original:0.##} → {_focusSfx.settings.volume:0.##}");
            }
        }

        if (SFX_Player.instance == null) return;
        Camera? camera = Camera.main;
        SFX_Player.instance.PlaySFX(_focusSfx, camera != null ? camera.transform.position : Vector3.zero, null, null, 1f, false);
    }

    private void OnEnable() => StartMods(muteFirstWave: false);

    private void StartMods(bool muteFirstWave)
    {
        List<GameObject> rows = new List<GameObject>();
        if (Header != null)
        {
            rows.Add(Header);
        }

        if (ModTabs != null)
        {
            // 按当前显示顺序（置顶行在前）
            UnityEngine.UI.ScrollRect? scroll = ModTabs.GetComponent<UnityEngine.UI.ScrollRect>();
            if (scroll != null && scroll.content != null)
            {
                foreach (Transform child in scroll.content)
                {
                    if (child.gameObject.activeSelf && child.GetComponent<ModdedTABSButton>() != null)
                    {
                        rows.Add(child.gameObject);
                    }
                }
            }
        }

        List<List<GameObject>> waves = BuildModWaves(rows);
        _modRun = Restart(_modRun, waves, _modPrepared, _modFading, muteFirstWave);
    }

    /// <summary>
    /// 1.1.2.a 实测修正（用户 2026-11-27：齿轮跳到底部的模组，左栏逐行出现仍从最顶上开始）：OnEnable 定起点时左栏还在旧位置，
    /// 齿轮跳转随后才把目标行滚进视野。跳转在同一帧滚好后调用这里，按新位置重新定一次起点（此时还没有任何一行开始出现）。
    /// </summary>
    internal void Reanchor()
    {
        if (isActiveAndEnabled)
        {
            // OnEnable 那一轮的第一拍已在本帧响过（协程第一拍同步执行），重定后的第一拍不再响，免得同一帧响两遍。
            StartMods(muteFirstWave: true);
        }
    }

    private void OnDisable()
    {
        StopRun(ref _modRun, _modPrepared, _modFading);
        StopRun(ref _sectionRun, _sectionPrepared, _sectionFading);
    }

    /// <summary>分区行重建 / 展开后调用（UpdateSectionTabs 的 postfix）。</summary>
    internal void PlaySections(IEnumerable<GameObject> rows)
    {
        if (!isActiveAndEnabled)
        {
            return;
        }

        _sectionRun = Restart(_sectionRun, BuildSequentialWaves(new List<GameObject>(rows)), _sectionPrepared, _sectionFading);
    }

    private Coroutine? Restart(Coroutine? previous, List<List<GameObject>> waves,
        List<CanvasGroup> prepared, List<CanvasGroup> fading, bool muteFirstWave = false)
    {
        if (previous != null)
        {
            StopCoroutine(previous);
        }

        ResetFading(prepared, fading);
        if (waves.Count == 0)
        {
            return null;
        }

        List<List<CanvasGroup>> groups = new List<List<CanvasGroup>>(waves.Count);
        foreach (List<GameObject> wave in waves)
        {
            List<CanvasGroup> waveGroups = new List<CanvasGroup>(wave.Count);
            foreach (GameObject row in wave)
            {
                if (row == null || !row.activeInHierarchy)
                {
                    continue;
                }

                CanvasGroup group = row.GetComponent<CanvasGroup>() ?? row.AddComponent<CanvasGroup>();
                group.alpha = 0f;
                prepared.Add(group);
                waveGroups.Add(group);
            }

            if (waveGroups.Count > 0)
            {
                groups.Add(waveGroups);
            }
        }

        return StartCoroutine(Run(groups, fading, muteFirstWave));
    }

    private void StopRun(ref Coroutine? run, List<CanvasGroup> prepared, List<CanvasGroup> fading)
    {
        if (run != null)
        {
            StopCoroutine(run);
            run = null;
        }

        ResetFading(prepared, fading);
    }

    private static void ResetFading(List<CanvasGroup> prepared, List<CanvasGroup> fading)
    {
        foreach (CanvasGroup group in prepared)
        {
            if (group != null)
            {
                group.alpha = 1f;
            }
        }

        foreach (CanvasGroup group in fading)
        {
            if (group != null)
            {
                group.alpha = 1f;
            }
        }

        fading.Clear();
        prepared.Clear();
    }

    private static IEnumerator Run(List<List<CanvasGroup>> waves, List<CanvasGroup> fading, bool muteFirstWave = false)
    {
        bool mute = muteFirstWave;
        foreach (List<CanvasGroup> wave in waves)
        {
            foreach (CanvasGroup group in wave)
            {
                if (group == null)
                {
                    continue;
                }

                fading.Add(group);
                SFX_Instance? sfx = Sfx;
                if (sfx != null && !mute)
                {
                    sfx.Play();
                }
            }

            mute = false;

            yield return new WaitForSecondsRealtime(Interval);
        }
    }

    private List<List<GameObject>> BuildModWaves(List<GameObject> rows)
    {
        List<List<GameObject>> waves = new List<List<GameObject>>();
        if (rows.Count == 0)
        {
            return waves;
        }

        // 1.1.2.a（同步 IGMM 2026-11-21，见 RevealOrder）：起点不再是「当前选中的模组」，而是页面打开那一刻
        // 左栏视口里的第一行（列表会保留上次的滚动位置，选中行可能早已滚出视野）。从它开始每拍往下、往上各一行，
        // 表头（列表第一行）在顶部时就是起点，滚走了就随向上展开最后出现。顺序只在 OnEnable 定一次，滚动不重排。
        foreach (int[] wave in RevealOrder.Waves(rows.Count, FirstVisibleRow(rows)))
        {
            List<GameObject> objects = new List<GameObject>(wave.Length);
            foreach (int index in wave)
            {
                objects.Add(rows[index]);
            }

            waves.Add(objects);
        }

        return waves;
    }

    /// <summary>
    /// <paramref name="rows"/>（表头 + 模组行，按显示顺序）里视口中的第一行。OnEnable 时侧栏控制器刚按分组 / 置顶重排过兄弟顺序，
    /// 布局还没重算，现成坐标可能是旧的；所以按纵向布局组自己的堆叠规则（兄弟顺序、只算参与布局的子项、首选高度 + 行距）推算各行顶边，
    /// 再与内容区当前卷走的像素比较。推算不了（没有滚动区 / 内容区）就从第一行开始。照抄 IGMM 同名方法。
    /// </summary>
    private int FirstVisibleRow(List<GameObject> rows)
    {
        ScrollRect? scroll = ModTabs != null ? ModTabs.GetComponent<ScrollRect>() : null;
        RectTransform? content = scroll != null ? scroll.content : null;
        if (content == null)
        {
            return 0;
        }

        VerticalLayoutGroup? group = content.GetComponent<VerticalLayoutGroup>();
        List<Transform> laidOut = new List<Transform>();
        List<float> heights = new List<float>();
        foreach (Transform child in content)
        {
            if (!child.gameObject.activeSelf || child is not RectTransform rect)
            {
                continue;
            }

            ILayoutIgnorer? ignorer = child.GetComponent<ILayoutIgnorer>();
            if (ignorer != null && ignorer.ignoreLayout)
            {
                continue;
            }

            laidOut.Add(child);
            heights.Add(LayoutUtility.GetPreferredHeight(rect));
        }

        float[] stacked = RevealOrder.StackTops(heights, group != null ? group.padding.top : 0f, group != null ? group.spacing : 0f);
        float[] tops = new float[rows.Count];
        float[] rowHeights = new float[rows.Count];
        for (int i = 0; i < rows.Count; i++)
        {
            int at = rows[i] != null ? laidOut.IndexOf(rows[i].transform) : -1;
            tops[i] = at >= 0 ? stacked[at] : 0f;
            rowHeights[i] = at >= 0 ? heights[at] : 0f;
        }

        int first = RevealOrder.FirstVisible(tops, rowHeights, content.anchoredPosition.y);
        return first < 0 ? 0 : first;
    }

    private static List<List<GameObject>> BuildSequentialWaves(List<GameObject> rows)
    {
        List<List<GameObject>> waves = new List<List<GameObject>>(rows.Count);
        foreach (GameObject row in rows)
        {
            waves.Add(new List<GameObject> { row });
        }

        return waves;
    }

    private void Update()
    {
        if (_modFading.Count == 0 && _sectionFading.Count == 0)
        {
            return;
        }

        UpdateFading(_modFading);
        UpdateFading(_sectionFading);
    }

    private static void UpdateFading(List<CanvasGroup> fading)
    {
        for (int i = fading.Count - 1; i >= 0; i--)
        {
            CanvasGroup group = fading[i];
            if (group == null)
            {
                fading.RemoveAt(i);
                continue;
            }

            group.alpha = Mathf.Lerp(group.alpha, 1f, Time.unscaledDeltaTime * LerpSpeed);
            if (group.alpha > 0.995f)
            {
                group.alpha = 1f;
                fading.RemoveAt(i);
            }
        }
    }
}
