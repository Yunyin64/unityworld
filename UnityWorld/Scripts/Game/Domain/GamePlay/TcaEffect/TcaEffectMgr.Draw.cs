using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public sealed partial class TcaEffectMgr
    {
        // 始终使用 Value 的原始下标，前面某一档被排除时，后面的权重仍对准原值。
        private static float ParameterWeight(APIParamDef parameter, int valueIndex) =>
            valueIndex < parameter.Weight.Count ? parameter.Weight[valueIndex] : 1f;

        private static bool TryPickWeighted<T>(IEnumerable<T> source, Func<T, double> weight, Rng rng, out T picked)
        {
            var intervals = new List<(T Value, double End)>();
            double total = 0;
            foreach (var value in source)
            {
                double chance = weight(value);
                if (chance <= 0) continue;
                total += chance;
                intervals.Add((value, total));
            }
            if (intervals.Count == 0)
            {
                picked = default!;
                return false;
            }
            // 只有一个正权重选项时不用随机数。浮点取到上界时仍落在最后一个区间。
            double point = intervals.Count == 1 ? 0 : Math.Min(rng.Range(0f, 1f) * total, Math.BitDecrement(total));
            picked = intervals.First(interval => point < interval.End).Value;
            return true;
        }

        private static TcaTemplate CreateTemplate(TcaMode first, TcaMode? second)
        {
            static TcaEffect CreateEffect(TcaMode mode) => new()
            {
                Mode = mode,
                Slots = TcaEffect.ModeSlots[mode].Select(kind => new TcaSlot { Kind = kind }).ToList()
            };

            var template = new TcaTemplate { Effects = [CreateEffect(first)] };
            if (second.HasValue) template.Effects.Add(CreateEffect(second.Value));
            return template;
        }

        private static bool PickNextSlot(TcaCompositionDefine composition, TcaEffect effect, List<int> remaining, Rng rng, out int index) =>
            TryPickWeighted(remaining, i => composition.SlotOrder.GetValueOrDefault(effect.Slots[i].Kind), rng, out index);

        /// <summary>响应牌由唯一一个触发段决定整卡发动时机，允许该段直接发起拼点。</summary>
        public static string? EventActivationIssue(TcaTemplate template)
        {
            if (template.Effects.Any(e => e.Slots.FirstOrDefault()?.TemplateId == "OnBeforeDamage"))
                return "受伤前只结算受击者的在场效果，不能作为响应卡的发动时机。";
            int triggers = template.Effects.Count(e => e.Slots.Count > 0 &&
                e.Slots[0].Kind == APIType.Trigger && e.Slots[^1].Kind is APIType.Action or APIType.Contest);
            return triggers switch
            {
                0 => "请为整卡选择一个带触发的动作或拼点段。",
                1 => null,
                _ => "整张卡只能有一个发动时机。"
            };
        }

        private static TcaTemplate DrawOne(CatalogSnapshot catalog, Rng rng, Dictionary<(int, int), string> messages,
            double? budget, KeywordDefine? main)
        {
            double lowest = double.PositiveInfinity;
            bool Fits(TcaMode first, TcaMode? second)
            {
                if (budget == null && main == null) return true;
                var candidate = CreateTemplate(first, second);
                if (main?.UsesEventTrigger == true && EventActivationIssue(candidate) != null) return false;
                if (candidate.Effects.Any(effect => effect.Slots.Any(slot => catalog.Composition.SlotOrder.GetValueOrDefault(slot.Kind) <= 0)))
                    return false;
                bool contest = candidate.Effects.Any(e => e.Slots[^1].Kind == APIType.Contest);
                bool requiresUse = contest || candidate.Effects.Any(e => e.Slots[0].Kind != APIType.Trigger && e.Slots[^1].Kind == APIType.Action);
                if ((main?.ID == "Passive" && requiresUse) || (main?.ID == "Active" && !requiresUse) ||
                    (contest && main != null && main.ID != "Active" && !main.UsesEventTrigger) ||
                    (main != null && !main.UsesEventTrigger && candidate.Effects.Any(e =>
                        e.Slots[0].Kind == APIType.Trigger && e.Slots[^1].Kind == APIType.Contest))) return false;
                if (budget == null) return true;
                double minimum = candidate.Effects.Sum(effect => MinimumScore(catalog.Slots, effect));
                lowest = Math.Min(lowest, minimum);
                return minimum <= budget.Value;
            }
            if (!TryPickWeighted(catalog.Composition.Modes.Where(row => row.Value > 0 && Fits(row.Key.First, row.Key.Second)),
                row => row.Value, rng, out var mode))
            {
                if (budget != null) throw new InvalidDataException(double.IsFinite(lowest)
                    ? $"预算 {budget:0.##} 不足，最低可行分为 {lowest:0.##}。" : "没有符合主关键词和素材限制的可抽模式。");
                return new TcaTemplate();
            }
            var template = CreateTemplate(mode.Key.First, mode.Key.Second);
            for (int row = 0; row < template.Effects.Count; row++)
            {
                var effect = template.Effects[row];
                // 两段共用整卡上限，未填的一段先预留其最低可行分。
                double other = budget.HasValue && template.Effects.Count == 2
                    ? MinimumScore(catalog.Slots, template.Effects[1 - row]) : 0;
                var remaining = Enumerable.Range(0, effect.Slots.Count).ToList();
                while (PickNextSlot(catalog.Composition, effect, remaining, rng, out int index))
                {
                    remaining.Remove(index);
                    var slot = DrawTemplate(catalog.Slots, effect, index, rng, null, out string message, budget - other);
                    if (slot != null) effect.Slots[index] = slot;
                    if (message.Length > 0) messages[(row, index)] = message;
                }
                foreach (int index in remaining)
                    messages[(row, index)] = $"{effect.Slots[index].Kind} 槽的先抽权重为零。";
            }
            return template;
        }

        private static TcaSlot? DrawTemplate(TcaSlotCatalog catalog, TcaEffect effect, int slotIndex, Rng rng,
            string? slotTemplateId, out string message, double? limit)
        {
            var current = effect.Slots[slotIndex];
            var choices = Candidates(catalog, effect, slotIndex);
            if (limit.HasValue)
            {
                var test = new TcaEffect { Mode = effect.Mode, Slots = [.. effect.Slots] };
                bool Fits(TcaSlot slot)
                {
                    test.Slots[slotIndex] = slot;
                    return MinimumScore(catalog, test) <= limit.Value;
                }
                var compatible = choices.Where(e => slotTemplateId == null
                    ? e.Weight > 0 && e.Id != current.TemplateId : e.Id == slotTemplateId).ToArray();
                var affordable = compatible.Where(entry => Fits(new TcaSlot { Kind = current.Kind, TemplateId = entry.Id })).ToArray();
                if (compatible.Length > 0 && affordable.Length == 0)
                {
                    message = "没有预算内可完成的相容档位。";
                    return null;
                }
                choices = affordable;
            }
            TcaSlotCatalog.Entry? chosen;
            if (slotTemplateId != null)
            {
                chosen = choices.FirstOrDefault(entry => entry.Id == slotTemplateId);
                if (chosen == null)
                {
                    message = catalog.UnavailableReasons.GetValueOrDefault(slotTemplateId) ??
                        $"素材 {slotTemplateId} 与本段的 {current.Kind} 槽不相容。";
                    return null;
                }
            }
            else if (!TryPickWeighted(choices.Where(entry => entry.Id != current.TemplateId), entry => entry.Weight, rng, out chosen))
            {
                string material = current.Kind == APIType.Action ? "动作" : $"模板（{current.Kind}）";
                message = string.IsNullOrEmpty(current.TemplateId) ? $"没有相容{material}" : $"没有其他相容{material}";
                return null;
            }

            var slot = new TcaSlot { Kind = current.Kind, TemplateId = chosen.Id };
            message = FillParameters(catalog, effect, slotIndex, chosen, slot, rng, limit);
            return slot;
        }

        private static string FillParameters(TcaSlotCatalog catalog, TcaEffect effect, int slotIndex,
            TcaSlotCatalog.Entry chosen, TcaSlot slot, Rng rng, double? limit)
        {
            var bound = BoundSelection(catalog, effect, slotIndex, chosen);
            foreach (var parameter in chosen.ParamDefs)
            {
                var indices = ParameterChoices(chosen, parameter, bound, slot.Parameters, random: true);
                if (limit.HasValue)
                {
                    var test = new TcaEffect { Mode = effect.Mode, Slots = [.. effect.Slots] };
                    test.Slots[slotIndex] = slot;
                    indices = indices.Where(i =>
                    {
                        slot.Parameters[parameter.Name] = parameter.Value[i];
                        double score = MinimumScore(catalog, test);
                        slot.Parameters.Remove(parameter.Name);
                        return score <= limit.Value;
                    });
                }
                // 选区绑定直接填入 Selected，即使该档的自由抽取权重为零。
                if (!TryPickWeighted(indices, i => parameter == bound.Target ? 1 : ParameterWeight(parameter, i), rng, out int index))
                    return $"{chosen.Name} 的 {parameter.Name} 没有可抽的相容档位。";
                slot.Parameters.Add(parameter.Name, parameter.Value[index]);
            }
            return "";
        }

        /// <summary>按同一份配置连续抽取指定张数，返回各自的复核结果。</summary>
        public IReadOnlyList<TcaEffectResult> Draw(int count, Rng rng, double? budget = null, KeywordDefine? main = null)
        {
            if (count == 0) return [];
            var snapshot = CurrentCatalog();
            var drawn = new List<TcaEffectResult>(count);
            for (int i = 0; i < count; i++)
            {
                var messages = new Dictionary<(int, int), string>();
                var template = DrawOne(snapshot, rng, messages, budget, main);
                var result = Evaluate(snapshot, template, messages);
                if (budget.HasValue && !(result.Score <= budget.Value))
                    throw new InvalidDataException(messages.Values.FirstOrDefault() ?? "整卡未通过预算复核。");
                drawn.Add(result);
            }
            return drawn.AsReadOnly();
        }

        /// <summary>只替换指定效果的一个槽。指定素材 ID 时直选该素材，其自由参数按当前配置填写。</summary>
        public TcaEffectResult DrawSlot(TcaTemplate template, int effectIndex, int slotIndex, Rng rng, string? slotTemplateId = null, double? budget = null)
        {
            var snapshot = CurrentCatalog();
            if (StructureIssue(template) != null) return Evaluate(snapshot, template);
            var effect = template.Effects[effectIndex];

            double? limit = budget;
            if (budget.HasValue && template.Effects.Count == 2)
            {
                var other = template.Effects[1 - effectIndex];
                limit -= MinimumScore(snapshot.Slots, new TcaEffect { Mode = other.Mode, Slots = [.. other.Slots] });
            }
            var replacement = DrawTemplate(snapshot.Slots, effect, slotIndex, rng, slotTemplateId, out string message, limit);
            if (replacement == null || message.Length > 0)
                return Evaluate(snapshot, template, new() { [(effectIndex, slotIndex)] = message });
            var edited = template.Copy();
            edited.Effects[effectIndex].Slots[slotIndex] = replacement;
            var result = Evaluate(snapshot, edited);
            return result.Score > budget
                ? Evaluate(snapshot, template, new() { [(effectIndex, slotIndex)] = "换槽后超出预算。" })
                : result;
        }

        private static string? StructureIssue(TcaTemplate template)
        {
            if (!template.HasSupportedEffectCount) return "草稿需要一条或两条效果。";
            for (int row = 0; row < template.Effects.Count; row++)
            {
                var effect = template.Effects[row];
                if (!TcaEffect.ModeSlots.TryGetValue(effect.Mode, out var kinds) ||
                    !kinds.SequenceEqual(effect.Slots.Select(slot => slot.Kind)))
                    return $"第 {row + 1} 条效果的槽位与模式 {effect.Mode} 不一致。";
            }
            return template.Effects.Count == 2
                ? TcaCompositionDefine.PairConflict(template.Effects[0].Mode, template.Effects[1].Mode) : null;
        }

        private static Dictionary<(int, int), string> ValidateTemplate(TcaSlotCatalog catalog, TcaTemplate template)
        {
            var issues = new Dictionary<(int, int), string>();
            foreach (var (effect, row) in template.Effects.Select((effect, i) => (effect, i)))
            for (int column = 0; column < effect.Slots.Count; column++)
            {
                var slot = effect.Slots[column];
                string? reason;
                if (string.IsNullOrEmpty(slot.TemplateId))
                    reason = $"{slot.Kind} 槽尚未选择素材。";
                else if (!catalog.Entries.TryGetValue(slot.TemplateId, out var entry))
                    reason = $"未知素材 {slot.TemplateId}。";
                else if (catalog.UnavailableReasons.TryGetValue(entry.Id, out string? unavailable))
                    reason = unavailable;
                else if (entry.Kind != slot.Kind)
                    reason = $"素材 {entry.Id} 属于 {entry.Kind}，此槽需要 {slot.Kind}。";
                else
                    reason = ConnectionIssue(catalog, effect, column, entry) ?? ParameterIssue(catalog, effect, column, entry);
                if (reason != null) issues[(row, column)] = reason;
            }
            return issues;
        }

        private static string? ParameterIssue(TcaSlotCatalog catalog, TcaEffect effect, int column, TcaSlotCatalog.Entry entry)
        {
            var values = effect.Slots[column].Parameters;
            var bound = BoundSelection(catalog, effect, column, entry);
            foreach (var parameter in entry.ParamDefs)
            {
                if (!values.TryGetValue(parameter.Name, out var value))
                    return $"{entry.Name} 缺少参数 {parameter.Name}。";
                if (!AllowedIndices(parameter, bound, false).Any(i => TcaSlotCatalog.SameValue(parameter.Value[i], value)))
                    return $"{entry.Name} 的 {parameter.Name}={value} 不属于本段的可用档位。";
            }
            foreach (string name in values.Keys)
                if (entry.ParamDefs.All(parameter => parameter.Name != name))
                    return $"{entry.Name} 没有参数 {name}。";
            if (entry.Assembly?.ExcludedParameterCombinations.Any(rule =>
                rule.All(pair => values.TryGetValue(pair.Key, out var value) && TcaSlotCatalog.SameValue(value, pair.Value))) == true)
                return $"{entry.Name} 的所选参数命中了互斥组合。";
            return null;
        }
    }
}
