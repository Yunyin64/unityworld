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
    private static readonly Regex Placeholder = new(@"\{([\p{L}_][\w]*)\}", RegexOptions.CultureInvariant);

    internal static string ParameterText(JsonElement value, string? label) =>
        !string.IsNullOrEmpty(label) ? label :
        value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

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
            }
            yield return (text, parameter);
            start = match.Index + match.Length;
        }
        if (start < pattern.Length) yield return (pattern[start..], null);
    }

    internal static (string Description, string[] OutcomeTexts) Describe(TcaEffectResult result)
    {
        var descriptions = new List<string>();
        var outcomes = new List<string>();
        for (int index = 0; index < result.SlotResults.Length; index++)
        {
            var row = result.SlotResults[index];
            if (row.IsEmpty) continue;
            var slots = result.Template.Effects[index].Slots;
            var phrases = new List<string>();
            if (row[0].Kind != APIType.Trigger)
            {
                string timing = row[^1].Kind switch
                {
                    APIType.Action => "本卡结算时",
                    APIType.Contest => "生成拼点时",
                    APIType.Aura => "光环生效时",
                    _ => ""
                };
                if (timing.Length > 0) phrases.Add(timing);
            }

            for (int column = 0; column < row.Length; column++)
            {
                string phrase = string.Concat(TextParts(slots[column], row[column]).Select(part => part.Text))
                    .TrimEnd('，', '。', '；', ' ');
                phrases.Add(phrase.Length > 0 ? phrase : $"〔待填 {row[column].Kind}〕");
                if (column == row.Length - 1) outcomes.Add(phrase);
            }
            descriptions.Add(string.Join("，", phrases) + "。");
        }
        if (result.StructureIssue is { } issue) descriptions.Add(issue);
        return (string.Join("\n", descriptions), outcomes.ToArray());
    }
}
