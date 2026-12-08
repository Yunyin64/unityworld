using System.Text.Json;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public sealed partial class TcaEffectMgr
    {
        // 替换候选在原槽的位置参与检查；整段及各槽实际参数始终由调用者持有。
        private static IEnumerable<TcaSlotCatalog.Entry> Candidates(TcaSlotCatalog catalog, TcaEffect effect, int slotIndex)
        {
            foreach (var candidate in catalog.Available[effect.Slots[slotIndex].Kind])
                if (ConnectionIssue(catalog, effect, slotIndex, candidate) == null &&
                    CanFillParameters(candidate, BoundSelection(catalog, effect, slotIndex, candidate), [], 0, false))
                    yield return candidate;
        }

        private static bool AllowsTrigger(TcaSlotCatalog.Entry entry, string eventId)
        {
            var config = entry.Assembly;
            return config == null || (config.AllowedTriggers.Count == 0 || config.AllowedTriggers.Contains(eventId))
                && !config.BlockedTriggers.Contains(eventId);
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
            string? eventId = triggerIndex >= 0 ? trigger?.ID : NativeHook(slots[^1].Kind, terminal);
            for (int i = 0; i < slots.Count; i++)
            {
                if (At(i) is not { Assembly: { } config } material) continue;
                if (config.RequiresEvent != TcaEventRequirement.None && triggerIndex < 0)
                    return $"{material.Name} 需要本段有触发槽。";
                // 有槽但尚未抽触发时，留到填写触发的那一步再匹配来源卡。
                if (config.RequiresEvent == TcaEventRequirement.SourceCard && trigger?.Tca.SourceCard == TcaEventSourceCard.None)
                    return $"{material.Name} 需要事件来源卡，{trigger.DisplayName} 不提供。";
                if (eventId != null && !AllowsTrigger(material, eventId))
                    return $"{material.Name} 的触发名单不允许 {eventId}。";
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

        private static APIParamDef? BoundSelection(TcaSlotCatalog catalog, TcaEffect effect, int slotIndex, TcaSlotCatalog.Entry entry)
        {
            if (slotIndex != effect.Slots.Count - 1) return null;
            var scope = effect.Slots.Find(slot => slot.Kind == APIType.Scope);
            return scope == null ? null : FindSelectionParameter(entry, catalog.Entries.GetValueOrDefault(scope.TemplateId));
        }

        private static bool CanBindScale(TcaSlotCatalog.Entry terminal, bool hasScale)
        {
            string? name = terminal.Assembly?.ScaleParam;
            return hasScale ? terminal.ParamDefs.Any(parameter => parameter.Name == name && parameter.Type is "Int" or "Float" or "Double")
                : string.IsNullOrEmpty(name);
        }

        // 返回 Value 中的原下标，标签、权重和评分始终引用同一档。
        private static IEnumerable<int> ParameterChoices(TcaSlotCatalog.Entry entry, APIParamDef parameter,
            APIParamDef? bound, IReadOnlyDictionary<string, JsonElement> selected, bool random = false)
        {
            var values = new Dictionary<string, JsonElement>(selected, StringComparer.Ordinal);
            foreach (int index in AllowedIndices(parameter, bound, random))
            {
                values[parameter.Name] = parameter.Value[index];
                if (CanFillParameters(entry, bound, values, 0, random))
                    yield return index;
            }
        }

        private static IEnumerable<int> AllowedIndices(APIParamDef parameter, APIParamDef? bound, bool random)
        {
            bool isTarget = parameter.Name == "Domain" || parameter.Type is "NpcDomain" or "CardDomain";
            for (int i = 0; i < parameter.Value.Count; i++)
            {
                if (isTarget && IsSelected(parameter.Value[i]) != (parameter == bound)) continue;
                if (random && parameter != bound && ParameterWeight(parameter, i) <= 0) continue;
                yield return i;
            }
        }

        // 一条互斥声明中的所有取值都命中才排除。剩余参数只试到找到一种合法填法，
        // 因此一个模板有多少种填法都不会增加它在素材池里的份数。
        private static bool CanFillParameters(TcaSlotCatalog.Entry entry, APIParamDef? bound,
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
