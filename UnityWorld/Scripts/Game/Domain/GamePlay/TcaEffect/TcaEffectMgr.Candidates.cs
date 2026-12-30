using System.Text.Json;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public sealed partial class TcaEffectMgr
    {
        // 同为 CardDomain 的不同选区，能提供的空间关系不同。
        private readonly record struct ScopeBinding(APIParamDef? Target, string? ScopeId);

        // 已填参数视为锁定值。只遍历一个素材的档位，不做整卡参数的笛卡尔积。
        private static IEnumerable<TcaSlot> Completions(TcaSlotCatalog.Entry entry, ScopeBinding bound, TcaSlot held, bool random)
        {
            var values = new Dictionary<string, JsonElement>(held.Parameters);
            if (values.Keys.Any(name => !entry.ParamDefs.Any(p => p.Name == name))) yield break;
            foreach (var slot in Visit(0)) yield return slot;

            IEnumerable<TcaSlot> Visit(int position)
            {
                if (position == entry.ParamDefs.Count)
                {
                    if (CanFillParameters(entry, bound, values, 0, random))
                        yield return new TcaSlot { Kind = entry.Kind, TemplateId = entry.Id, Parameters = new(values) };
                    yield break;
                }
                var parameter = entry.ParamDefs[position];
                if (values.ContainsKey(parameter.Name))
                {
                    foreach (var result in Visit(position + 1)) yield return result;
                    yield break;
                }
                foreach (int index in AllowedIndices(parameter, bound, random))
                {
                    values[parameter.Name] = parameter.Value[index];
                    foreach (var result in Visit(position + 1)) yield return result;
                }
                values.Remove(parameter.Name);
            }
        }

        // 同段各节点的实参互斥只发生在节点内部。根据段倍率正负选择和的下界或上界。
        // 先匹配模板再比较预算，保留后续条件降分、负倍率等可以完成的组合。
        private static double MinimumScore(TcaSlotCatalog catalog, TcaEffect effect)
        {
            double Search(int index, double min, double max, double factor)
            {
                if (index == effect.Slots.Count) return (factor < 0 ? max : min) * factor;
                var held = effect.Slots[index];
                bool empty = held.TemplateId.Length == 0;
                double best = double.PositiveInfinity;
                foreach (var entry in catalog.Available[held.Kind])
                {
                    if (empty ? entry.Weight <= 0 : held.TemplateId != entry.Id) continue;
                    if (ConnectionIssue(catalog, effect, index, entry) != null) continue;
                    var bound = BoundSelection(catalog, effect, index, entry);
                    (double Min, double Max) Range()
                    {
                        double low = double.PositiveInfinity, high = double.NegativeInfinity;
                        foreach (var slot in Completions(entry, bound, held, true))
                        {
                            double score = NodeScore(slot, entry)!.Value;
                            low = Math.Min(low, score);
                            high = Math.Max(high, score);
                        }
                        return (low, high);
                    }

                    var key = (entry.Id, bound.ScopeId);
                    if (held.Parameters.Count > 0 || !catalog.ScoreRanges.TryGetValue(key, out var range))
                    {
                        range = Range();
                        if (held.Parameters.Count == 0) catalog.ScoreRanges.TryAdd(key, range);
                    }
                    if (!double.IsFinite(range.Min)) continue;
                    if (empty) effect.Slots[index] = new TcaSlot { Kind = held.Kind, TemplateId = entry.Id };
                    best = Math.Min(best, Search(index + 1, min + range.Min, max + range.Max, factor * entry.Multiplier));
                    effect.Slots[index] = held;
                }
                return best;
            }

            if (effect.Slots.Any(slot => slot.TemplateId.Length != 0)) return Search(0, 0, 0, 1);
            return catalog.ModeMinimum.GetOrAdd(effect.Mode, _ => Search(0, 0, 0, 1));
        }

        // 替换候选在原槽的位置参与检查；整段及各槽实际参数始终由调用者持有。
        private static IEnumerable<TcaSlotCatalog.Entry> Candidates(TcaSlotCatalog catalog, TcaEffect effect, int slotIndex)
        {
            foreach (var candidate in catalog.Available[effect.Slots[slotIndex].Kind])
                if (ConnectionIssue(catalog, effect, slotIndex, candidate) == null &&
                    CanFillParameters(candidate, BoundSelection(catalog, effect, slotIndex, candidate), [], 0, false))
                    yield return candidate;
        }

        private static bool AllowsHook(TcaAssemblyConfig config, APIType ending, string? hook)
        {
            // 模式已确定就能排除整类结尾。具体事件或光环尚未选定时，只推迟对名字的检查。
            string category = ending.ToString();
            if (config.BlockedHooks.Contains(category)) return false;
            return hook == null || (!config.BlockedHooks.Contains(hook) &&
                (config.AllowedHooks.Count == 0 || config.AllowedHooks.Contains(category) || config.AllowedHooks.Contains(hook)));
        }

        // 没有显式触发时，条件仍须支持卡本身的结算时机。尚未决定光环模板时留待后续检查。
        private static string? NativeHook(APIType ending, TcaSlotCatalog.Entry? terminal) => ending switch
        {
            APIType.Action => "Apply",
            APIType.Contest => "Contest",
            APIType.Aura => terminal?.Assembly?.Hook,
            _ => null
        };

        private static string? ConnectionIssue(TcaSlotCatalog catalog, TcaEffect effect, int slotIndex, TcaSlotCatalog.Entry candidate)
        {
            var slots = effect.Slots;
            TcaSlotCatalog.Entry? At(int index) => index == slotIndex ? candidate :
                catalog.Entries.GetValueOrDefault(slots[index].TemplateId);

            var terminal = At(slots.Count - 1);
            int triggerIndex = slots.FindIndex(slot => slot.Kind == APIType.Trigger);
            var trigger = triggerIndex >= 0 ? At(triggerIndex)?.Trigger : null;
            var ending = slots[^1].Kind;
            string? hook = triggerIndex >= 0 ? trigger?.ID : NativeHook(ending, terminal);
            if (hook == "OnBeforeDamage" && ending == APIType.Contest)
                return "受伤前只能同步结算在场效果，不能发动响应拼点。";
            if (hook?.Contains('{') == true && terminal != null)
            {
                // 例如五行亲和共用一条模板，实际回调由本段选中的五行确定。
                if (slots[^1].TemplateId == terminal.Id)
                    foreach (var (name, value) in slots[^1].Parameters)
                        hook = hook.Replace("{" + name + "}", value.ToString());
                if (hook.Contains('{')) hook = null;
            }
            for (int i = 0; i < slots.Count; i++)
            {
                if (At(i) is not { Assembly: { } config } material) continue;
                if (config.RequiresEvent != TcaEventRequirement.None && triggerIndex < 0)
                    return $"{material.Name} 需要本段有触发槽。";
                // 有槽但尚未抽触发时，留到填写触发的那一步再匹配来源卡。
                if (config.RequiresEvent == TcaEventRequirement.SourceCard && trigger?.Tca.SourceCard == TcaEventSourceCard.None)
                    return $"{material.Name} 需要事件来源卡，{trigger.DisplayName} 不提供。";
                if (!AllowsHook(config, ending, hook))
                    return $"{material.Name} 不允许在 {ending}（{hook ?? "待选回调"}）中使用。";
            }

            if (terminal == null) return null;
            if (!CanBindScale(terminal, slots.Exists(slot => slot.Kind == APIType.Scale)))
                return string.IsNullOrEmpty(terminal.Assembly?.ScaleParam)
                    ? $"{terminal.Name} 没有接收数值缩放的参数。"
                    : $"{terminal.Name} 的 {terminal.Assembly.ScaleParam} 需要本段提供数值缩放。";
            int scopeIndex = slots.FindIndex(slot => slot.Kind == APIType.Scope);
            if (scopeIndex >= 0)
            {
                var scope = At(scopeIndex);
                var target = FindSelectionParameter(terminal, scope);
                if (target == null)
                    return $"{terminal.Name} 需要与选区类型匹配、允许 Selected 的 CardDomain 或 NpcDomain 参数。";
                if (slotIndex != slots.Count - 1 && slots[^1].Parameters.TryGetValue(target.Name, out var held) && !IsSelected(held))
                    return $"{terminal.Name} 已填的 {target.Name} 与本段选区不相容。";
                // 换选区也要检查末槽已锁定的参数，不能把外移留给全场或随机选区。
                if (slotIndex == scopeIndex)
                    foreach (var parameter in terminal.ParamDefs)
                        if (slots[^1].Parameters.TryGetValue(parameter.Name, out var value) &&
                            !AllowsScope(parameter, value, scope?.Id))
                            return $"{terminal.Name} 的 {parameter.Name}={value} 与本段选区不相容。";
            }
            return null;
        }

        private static APIParamDef? FindSelectionParameter(TcaSlotCatalog.Entry terminal, TcaSlotCatalog.Entry? scope)
        {
            string? scopeDomain = scope?.Assembly?.ScopeDomain;
            APIParamDef? match = null;
            foreach (var parameter in terminal.ParamDefs)
            {
                if (!parameter.Value.Any(IsSelected)) continue;
                string domain = parameter.Type;
                if (domain is not ("CardDomain" or "NpcDomain") || (scope != null && domain != scopeDomain)) continue;
                if (match != null) return null; // 本段只提供一个选区，无法替素材决定两个输入中的哪一个。
                match = parameter;
            }
            return match;
        }

        private static bool IsSelected(JsonElement value) => value.ValueKind == JsonValueKind.String && value.GetString() == "Selected";

        private static ScopeBinding BoundSelection(TcaSlotCatalog catalog, TcaEffect effect, int slotIndex, TcaSlotCatalog.Entry entry)
        {
            if (slotIndex != effect.Slots.Count - 1) return default;
            var scope = effect.Slots.Find(slot => slot.Kind == APIType.Scope);
            return scope == null ? default :
                new ScopeBinding(FindSelectionParameter(entry, catalog.Entries.GetValueOrDefault(scope.TemplateId)), scope.TemplateId);
        }

        private static bool CanBindScale(TcaSlotCatalog.Entry terminal, bool hasScale)
        {
            string? name = terminal.Assembly?.ScaleParam;
            return hasScale ? terminal.ParamDefs.Any(parameter => parameter.Name == name && parameter.Type is "Int" or "Float" or "Double")
                : string.IsNullOrEmpty(name);
        }

        // 返回 Value 中的原下标，标签、权重和评分始终引用同一档。
        private static IEnumerable<int> ParameterChoices(TcaSlotCatalog.Entry entry, APIParamDef parameter,
            ScopeBinding bound, IReadOnlyDictionary<string, JsonElement> selected, bool random = false)
        {
            var values = new Dictionary<string, JsonElement>(selected, StringComparer.Ordinal);
            foreach (int index in AllowedIndices(parameter, bound, random))
            {
                values[parameter.Name] = parameter.Value[index];
                if (CanFillParameters(entry, bound, values, 0, random))
                    yield return index;
            }
        }

        private static bool AllowsScope(APIParamDef parameter, JsonElement value, string? scopeId) =>
            parameter.RequiredScopes == null || !parameter.RequiredScopes.TryGetValue(value.ToString(), out var required) ||
            required == scopeId;

        private static IEnumerable<int> AllowedIndices(APIParamDef parameter, ScopeBinding bound, bool random)
        {
            bool isTarget = parameter.Name == "Domain" || parameter.Type is "NpcDomain" or "CardDomain";
            for (int i = 0; i < parameter.Value.Count; i++)
            {
                if (!AllowsScope(parameter, parameter.Value[i], bound.ScopeId)) continue;
                if (isTarget && IsSelected(parameter.Value[i]) != (parameter == bound.Target)) continue;
                if (random && parameter != bound.Target && ParameterWeight(parameter, i) <= 0) continue;
                yield return i;
            }
        }

        // 一条互斥声明中的所有取值都命中才排除。剩余参数只试到找到一种合法填法，
        // 因此一个模板有多少种填法都不会增加它在素材池里的份数。
        private static bool CanFillParameters(TcaSlotCatalog.Entry entry, ScopeBinding bound,
            Dictionary<string, JsonElement> values, int position, bool random)
        {
            if (entry.Assembly?.ExcludedParameterCombinations.Any(rule =>
                rule.All(pair => values.TryGetValue(pair.Key, out var value) && TcaSlotCatalog.SameValue(value, pair.Value))) == true)
                return false;
            if (position == entry.ParamDefs.Count) return true;

            var parameter = entry.ParamDefs[position];
            if (values.TryGetValue(parameter.Name, out var held))
                return AllowedIndices(parameter, bound, false).Any(i => TcaSlotCatalog.SameValue(parameter.Value[i], held))
                    && CanFillParameters(entry, bound, values, position + 1, random);

            foreach (int index in AllowedIndices(parameter, bound, random))
            {
                values.Add(parameter.Name, parameter.Value[index]);
                bool possible = CanFillParameters(entry, bound, values, position + 1, random);
                values.Remove(parameter.Name);
                if (possible) return true;
            }
            return false;
        }
    }
}
