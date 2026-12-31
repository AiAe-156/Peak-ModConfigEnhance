#nullable enable
using System;
using TMPro;
using UnityEngine;
namespace ModConfigEnhance.Overview;
/// <summary>
/// 搜索框防抖（2026-11-23）：停手 0.25 秒且输入法组字结束后才刷新一次，和模组列表的搜索框同一规则。
/// 原先每敲一个字母就同步重建整页，拼音输入法下一个词要重建好几次。
/// </summary>
internal sealed class SearchDebounce : MonoBehaviour
{
    private const float Delay = .25f;
    private Action<string>? _apply;
    private string _value = "";
    private bool _pending;
    private float _after;
    /// <summary>给自己建的搜索框接上防抖回调。</summary>
    internal static void Attach(TMP_InputField input, Action<string> apply)
    {
        var debounce = input.gameObject.GetComponent<SearchDebounce>() ?? input.gameObject.AddComponent<SearchDebounce>();
        debounce._apply = apply;
        input.onValueChanged.AddListener(debounce.Changed);
    }
    /// <summary>给别人建的搜索框（原生设置页）套上防抖：原有监听保留，改为停手后才调用。只套一次。</summary>
    internal static void Wrap(TMP_InputField? input)
    {
        if (input == null || input.gameObject.GetComponent<SearchDebounce>() != null) return;
        var original = input.onValueChanged;
        var debounce = input.gameObject.AddComponent<SearchDebounce>();
        debounce._apply = value => original.Invoke(value);
        input.onValueChanged = new TMP_InputField.OnChangeEvent();
        input.onValueChanged.AddListener(debounce.Changed);
    }
    private void Changed(string value) { _value = value; _pending = true; _after = Time.unscaledTime + Delay; }
    private void Update()
    {
        if (!_pending || Time.unscaledTime < _after || !string.IsNullOrEmpty(Input.compositionString)) return;
        _pending = false;
        try { _apply?.Invoke(_value); }
        catch (Exception error) { Plugin.Log.LogWarning("[搜索] 刷新失败: " + error.Message); }
    }
}
