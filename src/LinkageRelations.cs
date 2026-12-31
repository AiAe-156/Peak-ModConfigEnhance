#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using PEAKLib.ModConfig;

namespace ModConfigEnhance;

internal static partial class ConfigLinkagePage
{
    internal sealed class Relation
    {
        internal LinkageEntry Target = null!;
        internal string Direction = "", Name = "", Detail = "";
        internal LinkSignal Tone;
        internal bool Editable;
    }

    internal static List<Relation> Related(IBepInExProperty property)
    {
        var result = new List<Relation>();
        if (property.Pluginfo == null || property.ConfigBase == null ||
            !Scopes.TryGetValue(property.Pluginfo,out var scope) || scope.Engine == null ||
            !scope.Entries.TryGetValue(property.ConfigBase,out var selected)) return result;
        var engine = scope.Engine;
        var origin = property.ConfigBase;
        var ids = new Dictionary<string,ConfigEntryBase>();
        foreach (var pair in scope.Entries)
        {
            var id = engine.Metadata(pair.Value).Id;
            if (id != null) ids[id] = pair.Key;
        }
        string W(string en,string cn,string tw) => LinkageLanguage.Words(origin,en,cn,tw);
        var relations = scope.Relations.Where(item=>item.Source == selected || item.Target == selected)
            .GroupBy(item=>(Incoming:item.Target == selected, Other:item.Target == selected ? item.Source : item.Target))
            .OrderByDescending(group=>group.Key.Incoming);
        foreach (var group in relations)
        {
            var other = group.Key.Other;
            if (other == selected || other.PermanentHidden) continue;
            bool incoming = group.Key.Incoming;
            var entry = scope.Originals[other];
            var target = incoming ? selected : other;
            var source = incoming ? entry : origin;
            var state = engine.Evaluate(target);
            var role = incoming ? W("Requires","受控于","受控於") : W("Affects","影响","影響");
            bool writes = group.Any(item=>item.Rule=="SetIf");
            bool editable = group.Any(item=>item.Rule is "EnableIf" or "DisableIf");
            var tone = writes ? LinkSignal.Value : LinkSignal.None;
            if (!incoming && !writes)
            {
                foreach (var option in Choices(source))
                {
                    if (Equals(option,source.BoxedValue)) continue;
                    var next = engine.Evaluate(target,selected,option);
                    if (state.Visible != next.Visible)
                    {
                        tone = next.Visible ? LinkSignal.Added : LinkSignal.Removed;
                        editable = false;
                        break;
                    }
                }
            }
            string title = LinkageLanguage.Name(entry);
            string section = LinkageLanguage.Text(entry,"Section",other.DisplaySection);
            string shortName = LinkageText.ShortName(title, LinkageLanguage.Code(entry)=="en");
            var explanation = new List<string>();
            foreach (var relation in group)
            {
                string effect = relation.Rule switch
                {
                    "ShowIf"=>W("Show when","显示条件","顯示條件"),
                    "HideIf"=>W("Hide when","隐藏条件","隱藏條件"),
                    "EnableIf"=>W("Enable when","启用条件","啟用條件"),
                    "DisableIf"=>W("Disable when","禁用条件","停用條件"),
                    _=>W("Set value","自动改值","自動改值")
                };
                string expression = Regex.Replace(relation.Condition, @"[A-Za-z_][\w.\-]*(?:==|!=)[A-Za-z_][\w.\-]*|[A-Za-z_][\w.\-]*", match =>
                {
                    string[] parts = match.Value.Split(new[] {"==","!="},StringSplitOptions.None);
                    if (!ids.TryGetValue(parts[0],out var control)) return match.Value;
                    return LinkageLanguage.Name(control) + (parts.Length == 1 ? "" :
                        (match.Value.Contains("!=") ? " ≠ " : " = ") + LinkageLanguage.Option(control,parts[1]));
                }).Replace("&&", W(" and "," 且 "," 且 ")).Replace("||", W(" or "," 或 "," 或 "))
                  .Replace("!", W("not ","非 ","非 "));
                explanation.Add(effect+"  "+expression);
            }
            result.Add(new Relation { Target=other, Direction=role, Tone=tone, Editable=editable && !writes,
                Name=other.DisplaySection == selected.DisplaySection ? shortName : section + " · " + shortName,
                Detail=section+" / "+title+"\n"+string.Join("\n",explanation) });
        }
        return result;
    }

    private static IEnumerable<object> Choices(ConfigEntryBase entry)
    {
        if (entry.SettingType == typeof(bool)) return new object[]{true,false};
        if (entry.SettingType.IsEnum) return Enum.GetValues(entry.SettingType).Cast<object>();
        if (entry.Description.AcceptableValues is AcceptableValueList<string> choices) return choices.AcceptableValues;
        return Array.Empty<object>();
    }
}
