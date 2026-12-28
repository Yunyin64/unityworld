using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Templates;

/// <summary>为工作台和抽样报告组装卡面文案。</summary>
internal static class TcaEffectText
{
    private static readonly Regex Placeholder = new(@"\{([\p{L}_][\w]*)\??\}", RegexOptions.CultureInvariant);

    // 空标签表示省略这段文字，只有缺少标签时才显示参数原值。
    internal static string ParameterText(JsonElement value, string? label) =>
        label ?? (value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText());

    internal static IEnumerable<(string Text, string? ParameterName)> TextParts(TcaSlot slot, TcaSlotResult result)
    {
        if (result.Description is not { } pattern) yield break;
        if (pattern.Length == 0) pattern = result.Name.Length > 0 ? result.Name : slot.TemplateId;

        // 控件和卡面按描述里的参数名取值，模板可以随文案调整参数的语序。
        int start = 0;
        foreach (Match match in Placeholder.Matches(pattern))
        {
            if (start < match.Index) yield return (pattern[start..match.Index], null);
            string parameter = match.Groups[1].Value;
            string text = match.Value;
            if (slot.Parameters.TryGetValue(parameter, out var value))
            {
                var option = result.ParameterChoices.FirstOrDefault(choice => choice.ParameterName == parameter &&
                    JsonNode.DeepEquals(JsonValue.Create(choice.Value), JsonValue.Create(value)));
                text = ParameterText(value, option.Label);
                if (slot.TemplateId == "scale_resource" && parameter == "Mode" &&
                    slot.Parameters.TryGetValue("Resource", out var resource) && resource.ValueEquals("SP"))
                    text = value.GetString() switch { "Current" => "每占用", "Missing" => "每剩余", _ => text };
            }
            yield return (text, parameter);
            start = match.Index + match.Length;
        }
        if (start < pattern.Length) yield return (pattern[start..], null);
    }

    internal static (string Description, string[] OutcomeTexts) Describe(TcaEffectResult result, bool eventActivation = false)
    {
        var descriptions = new List<string>();
        var outcomes = new List<string>();
        string? timing = null;
        for (int index = 0; index < result.SlotResults.Length; index++)
        {
            var row = result.SlotResults[index];
            if (row.IsEmpty) continue;
            var slots = result.Template.Effects[index].Slots;
            var phrases = new List<string>();
            for (int column = 0; column < row.Length; column++)
            {
                string phrase = string.Concat(TextParts(slots[column], row[column]).Select(part => part.Text))
                    .TrimEnd('，', '。', '；', ' ');
                phrases.Add(phrase.Length > 0 ? phrase : $"〔待填 {row[column].Kind}〕");
                if (column == row.Length - 1) outcomes.Add(phrase);
            }
            if (eventActivation && slots[0].Kind == APIType.Trigger)
            {
                // 触发段即使排在第二条，也先说明整张牌何时支付，动作仍按原段序显示。
                bool gated = slots.Count > 1 && slots[1].Kind == APIType.Condition;
                timing = gated && slots[1].TemplateId == "cond_this_card_filled" &&
                    slots[0].Parameters.TryGetValue("Subject", out var subject) && subject.GetString() == "Self"
                    ? "本卡刚充满时发动。错过后须重新充满。"
                    : gated ? $"{phrases[0]}，{phrases[1].TrimEnd('则', '，')}才发动。" : $"{phrases[0]}发动。";
                phrases.RemoveRange(0, gated ? 2 : 1);
            }
            string prefix = eventActivation && slots[^1].Kind == APIType.Aura ? "在场时，" : "";
            var sentence = string.Concat(phrases.Select((phrase, i) =>
                i == 0 || phrases[i - 1].EndsWith('则') ? phrase : "，" + phrase));
            descriptions.Add(prefix + sentence + "。");
        }
        if (timing != null) descriptions.Insert(0, timing);
        if (result.StructureIssue is { } issue) descriptions.Add(issue);
        return (string.Join("\n", descriptions), outcomes.ToArray());
    }
}
