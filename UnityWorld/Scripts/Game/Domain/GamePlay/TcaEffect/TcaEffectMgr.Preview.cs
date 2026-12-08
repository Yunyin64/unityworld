using System.Collections.Immutable;
using System.Text.Json;

namespace UnityWorld.Game.Domain
{
    public sealed partial class TcaEffectMgr
    {
        private static double? NodeScore(TcaSlot slot, TcaSlotCatalog.Entry entry)
        {
            double parameterScore = 0;
            double parameterMultiplier = 1;
            foreach (var parameter in entry.ParamDefs)
            {
                if (!slot.Parameters.TryGetValue(parameter.Name, out var value)) return null;
                int index = parameter.Value.FindIndex(item => TcaSlotCatalog.SameValue(item, value));
                if (index < 0) return null;
                if (index < parameter.Score.Count) parameterScore += parameter.Score[index];
                if (index < parameter.Multiplier.Count) parameterMultiplier *= parameter.Multiplier[index];
            }
            return entry.Score + parameterScore * parameterMultiplier;
        }

        private static double EffectScore(ImmutableArray<TcaSlotResult> row) =>
            row.Sum(slot => slot.NodeScore!.Value) * row.Aggregate(1d, (factor, slot) => factor * slot.Multiplier);

        /// <summary>按当前配置复核一份草稿，返回相容候选、各槽可用档位和评分。</summary>
        public TcaEffectResult Evaluate(TcaTemplate template)
        {
            ArgumentNullException.ThrowIfNull(template);
            return Evaluate(CurrentCatalog(), template);
        }

        private static TcaEffectResult Evaluate(CatalogSnapshot catalog, TcaTemplate template,
            Dictionary<(int, int), string>? notices = null)
        {
            string? structure = StructureIssue(template);
            var issues = structure == null ? ValidateTemplate(catalog.Slots, template) : new Dictionary<(int, int), string>();
            var rows = ImmutableArray.CreateBuilder<ImmutableArray<TcaSlotResult>>();
            for (int row = 0; row < template.Effects.Count; row++)
            {
                var effect = template.Effects[row];
                var results = ImmutableArray.CreateBuilder<TcaSlotResult>();
                for (int column = 0; column < effect.Slots.Count; column++)
                {
                    var slot = effect.Slots[column];
                    var entry = catalog.Slots.Entries.GetValueOrDefault(slot.TemplateId);
                    var bound = entry != null && structure == null ? BoundSelection(catalog.Slots, effect, column, entry) : null;
                    var options = ImmutableArray.CreateBuilder<(string, JsonElement, string?, bool)>();
                    if (entry != null && structure == null)
                    {
                        foreach (var parameter in entry.ParamDefs)
                        foreach (int index in ParameterChoices(entry, parameter, bound, slot.Parameters))
                            options.Add((parameter.Name, parameter.Value[index], parameter.Labels?.ElementAtOrDefault(index), parameter == bound));
                    }
                    results.Add(new TcaSlotResult(slot, entry?.Name ?? slot.TemplateId)
                    {
                        Description = entry == null ? null : entry.Desc ?? "",
                        Explain = entry?.Definition.Explain,
                        TemplateChoices = structure != null ? [] : Candidates(catalog.Slots, effect, column)
                            .Select(item => (item.Id, item.Name, item.Desc ?? "", item.Definition.Explain)).ToImmutableArray(),
                        ParameterChoices = options.ToImmutable(),
                        NodeScore = entry == null ? null : NodeScore(slot, entry),
                        Multiplier = entry?.Multiplier ?? 1,
                        Message = notices?.GetValueOrDefault((row, column)) ?? issues.GetValueOrDefault((row, column)) ?? structure ?? ""
                    });
                }
                rows.Add(results.ToImmutable());
            }
            var resultRows = rows.ToImmutable();
            double? score = structure == null && issues.Count == 0 ? resultRows.Sum(EffectScore) : null;
            return new TcaEffectResult(template, resultRows, structure, score);
        }
    }
}
