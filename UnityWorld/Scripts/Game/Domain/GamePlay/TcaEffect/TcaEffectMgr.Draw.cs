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

        private static TcaTemplate DrawOne(CatalogSnapshot catalog, Rng rng, Dictionary<(int, int), string> messages)
        {
            if (!TryPickWeighted(catalog.Composition.Modes, row => row.Value, rng, out var mode))
                return new TcaTemplate();
            var template = CreateTemplate(mode.Key.First, mode.Key.Second);
            for (int row = 0; row < template.Effects.Count; row++)
            {
                var effect = template.Effects[row];
                var remaining = Enumerable.Range(0, effect.Slots.Count).ToList();
                while (PickNextSlot(catalog.Composition, effect, remaining, rng, out int index))
                {
                    remaining.Remove(index);
                    var slot = DrawTemplate(catalog.Slots, effect, index, rng, null, out string message);
                    if (slot != null) effect.Slots[index] = slot;
                    if (message.Length > 0) messages[(row, index)] = message;
                }
                foreach (int index in remaining)
                    messages[(row, index)] = $"{effect.Slots[index].Kind} 槽的先抽权重为零。";
            }
            return template;
        }

        private static TcaSlot? DrawTemplate(TcaSlotCatalog catalog, TcaEffect effect, int slotIndex, Rng rng,
            string? slotTemplateId, out string message)
        {
            var current = effect.Slots[slotIndex];
            var choices = Candidates(catalog, effect, slotIndex);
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
            message = FillParameters(catalog, effect, slotIndex, chosen, slot, rng);
            return slot;
        }

        private static string FillParameters(TcaSlotCatalog catalog, TcaEffect effect, int slotIndex,
            TcaSlotCatalog.Entry chosen, TcaSlot slot, Rng rng)
        {
            var bound = BoundSelection(catalog, effect, slotIndex, chosen);
            foreach (var parameter in chosen.ParamDefs)
            {
                var indices = ParameterChoices(chosen, parameter, bound, slot.Parameters, random: true);
                // 选区绑定直接填入 Selected，即使该档的自由抽取权重为零。
                if (!TryPickWeighted(indices, i => parameter == bound ? 1 : ParameterWeight(parameter, i), rng, out int index))
                    return $"{chosen.Name} 的 {parameter.Name} 没有可抽的相容档位。";
                slot.Parameters.Add(parameter.Name, parameter.Value[index]);
            }
            return "";
        }

        /// <summary>按同一份配置连续抽取指定张数，返回各自的复核结果。</summary>
        public IReadOnlyList<TcaEffectResult> Draw(int count, Rng rng)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            ArgumentNullException.ThrowIfNull(rng);
            if (count == 0) return [];
            var snapshot = CurrentCatalog();
            var drawn = new List<TcaEffectResult>(count);
            for (int i = 0; i < count; i++)
            {
                var messages = new Dictionary<(int, int), string>();
                var template = DrawOne(snapshot, rng, messages);
                drawn.Add(Evaluate(snapshot, template, messages));
            }
            return drawn.AsReadOnly();
        }

        /// <summary>只替换指定效果的一个槽。指定素材 ID 时直选该素材，其自由参数按当前配置填写。</summary>
        public TcaEffectResult DrawSlot(TcaTemplate template, int effectIndex, int slotIndex, Rng rng, string? slotTemplateId = null)
        {
            ArgumentNullException.ThrowIfNull(template);
            ArgumentNullException.ThrowIfNull(rng);
            var snapshot = CurrentCatalog();
            if (StructureIssue(template) != null) return Evaluate(snapshot, template);
            ArgumentOutOfRangeException.ThrowIfNegative(effectIndex);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(effectIndex, template.Effects.Count);
            var effect = template.Effects[effectIndex];
            ArgumentOutOfRangeException.ThrowIfNegative(slotIndex);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slotIndex, effect.Slots.Count);

            var replacement = DrawTemplate(snapshot.Slots, effect, slotIndex, rng, slotTemplateId, out string message);
            if (replacement == null || message.Length > 0)
                return Evaluate(snapshot, template, new() { [(effectIndex, slotIndex)] = message });
            var edited = template.Copy();
            edited.Effects[effectIndex].Slots[slotIndex] = replacement;
            return Evaluate(snapshot, edited);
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
