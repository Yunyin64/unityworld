using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>一次制卡读取的素材目录。草稿只持有素材 ID 与本槽实际参数。</summary>
    internal sealed class TcaSlotCatalog
    {
        private const string TriggerSubjectParameter = "Subject";

        /// <summary>原定义的只读视图。参数档位和拼装规则直接取自该定义。</summary>
        internal sealed class Entry
        {
            internal DefineBase Definition { get; }
            internal string Source { get; }
            internal string Id => Definition.ID;
            internal string Name => Definition.DisplayName;
            internal string Desc { get; }
            internal IReadOnlyList<APIParamDef> ParamDefs { get; }
            internal TcaAssemblyConfig? Assembly { get; }
            internal TriggerDefine? Trigger => Definition as TriggerDefine;
            internal APIType Kind => Assembly?.APIType ?? APIType.Trigger;
            internal double Weight => Assembly != null ? (double)Assembly.Weight : Trigger!.Tca.Weight;
            internal double Score => Assembly != null ? (double)Assembly.Score : Trigger!.Tca.Score;
            internal double Multiplier => Assembly?.Multiplier ?? Trigger!.Tca.Multiplier;

            internal Entry(DefineBase definition, string source)
            {
                Definition = definition;
                Source = source;
                (Desc, ParamDefs, Assembly) = definition switch
                {
                    ActionDefine action => (action.Desc, action.ParamDefs, action.Tca),
                    ConditionDefine condition => (condition.Desc, condition.ParamDefs, condition.Tca),
                    TriggerDefine trigger => (trigger.Desc, trigger.ParamDefs, null),
                    _ => throw new ArgumentException($"无法用 {definition.GetType().Name} 填写效果槽。", nameof(definition))
                };
            }
        }

        // 正式管理器的构造会登记 Instance。制卡只借用基类的反序列化和索引规则。
        private sealed class Reader<T>(string path) : DefineMgrBase<T>(path) where T : DefineBase
        {
            protected override bool RejectInvalidDefinitions => true;
        }

        private static IEnumerable<T> ReadDefinitions<T>(string path) where T : DefineBase
        {
            var reader = new Reader<T>(path);
            try { reader.Load(); }
            catch (InvalidOperationException ex) { throw new InvalidDataException($"{path}：{ex.Message}", ex); }
            return reader.GetAll();
        }

        // 只缓存当前素材快照下不带手选参数的范围，选区绑定和自由选取分开计算。
        internal readonly System.Collections.Concurrent.ConcurrentDictionary<(string Id, bool Bound), (double Min, double Max)> ScoreRanges = new();
        internal readonly System.Collections.Concurrent.ConcurrentDictionary<TcaMode, double> ModeMinimum = new();
        internal IReadOnlyDictionary<string, Entry> Entries { get; }
        internal ILookup<APIType, Entry> Available { get; }
        internal IReadOnlyDictionary<string, string> UnavailableReasons { get; }

        internal TcaSlotCatalog(string directory, IEnumerable<string> files)
        {
            directory = Path.GetFullPath(directory);
            var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (string file in files)
            {
                string path = Path.GetFullPath(file);
                string? folder = Path.GetDirectoryName(path);
                IEnumerable<DefineBase> definitions;
                if (folder == Path.Combine(directory, "Trigger"))
                    definitions = ReadDefinitions<TriggerDefine>(path);
                else if (folder == Path.Combine(directory, "Condition"))
                    definitions = ReadDefinitions<ConditionDefine>(path);
                else if (folder == Path.Combine(directory, "Action"))
                    definitions = ReadDefinitions<ActionDefine>(path);
                else
                    continue;

                foreach (var definition in definitions)
                {
                    var entry = new Entry(definition, path);
                    if (!entries.TryAdd(entry.Id, entry))
                        throw new InvalidDataException($"{path} 的素材 ID {entry.Id} 与 {entries[entry.Id].Source} 重复。");
                }
            }
            Entries = entries.AsReadOnly();
            var reasons = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in entries.Values)
            {
                ValidateEntry(entry);
                string? reason = UnavailableReason(entry);
                if (reason != null)
                    reasons.Add(entry.Id, $"{entry.Source} 的 {entry.Id}：{reason}");
            }
            UnavailableReasons = reasons.AsReadOnly();
            Available = entries.Values.Where(entry => !reasons.ContainsKey(entry.Id))
                .OrderBy(entry => entry.Id, StringComparer.Ordinal).ToLookup(entry => entry.Kind);
        }

        private string? UnavailableReason(Entry entry)
        {
            foreach (var parameter in entry.ParamDefs)
                if (parameter.Value.Count == 0) return $"参数 {parameter.Name} 没有可填档位。";
            // 触发槽的定义 ID 就是战斗事件名。
            if (entry.Trigger != null) return null;
            if (entry.Kind is APIType.None or APIType.Trigger || !Enum.IsDefined(entry.Kind))
                return "缺少可填的素材类型。";
            if (entry.Kind == APIType.Aura && string.IsNullOrWhiteSpace(entry.Assembly!.Hook))
                return "光环缺少 Hook。";

            if (entry.Kind == APIType.Scope)
                return entry.Assembly!.ScopeDomain is "CardDomain" or "NpcDomain"
                    ? null : "选区的 Tca.ScopeDomain 需要填 CardDomain 或 NpcDomain。";
            return null;
        }

        private static void ValidateEntry(Entry entry)
        {
            InvalidDataException Error(string reason) => new($"{entry.Source} 的 {entry.Id}：{reason}");
            if (entry.Trigger is { Tca: null } || entry.Trigger == null && entry.Assembly == null)
                throw Error("Tca 需要是拼装配置对象。");
            if (!double.IsFinite(entry.Weight) || entry.Weight < 0 || !double.IsFinite(entry.Score) || !double.IsFinite(entry.Multiplier))
                throw Error("模板权重须为有限非负数，评分和倍率须为有限数。");
            if (entry.ParamDefs == null)
                throw Error("ParamDefs 需要是数组。");

            var parameters = new Dictionary<string, APIParamDef>(StringComparer.Ordinal);
            foreach (var parameter in entry.ParamDefs)
            {
                if (string.IsNullOrWhiteSpace(parameter?.Name) || !parameters.TryAdd(parameter.Name, parameter))
                    throw Error($"ParamDefs 有空名或重名参数 {parameter?.Name}。");
                if (parameter.Value == null || parameter.Weight == null ||
                    parameter.Score == null || parameter.Multiplier == null)
                    throw Error($"参数 {parameter.Name} 的档位配置需要是数组。");
                int count = parameter.Value.Count;
                if (parameter.Weight.Count > count ||
                    count > 0 && (parameter.Score.Count > count || parameter.Multiplier.Count > count))
                    throw Error($"参数 {parameter.Name} 的权重、评分或倍率超过实际的 {count} 档。");
                if (parameter.Weight.Any(value => !float.IsFinite(value) || value < 0) ||
                    parameter.Score.Any(value => !float.IsFinite(value)) || parameter.Multiplier.Any(value => !float.IsFinite(value)))
                    throw Error($"参数 {parameter.Name} 有无效权重、分数或倍率。");
                for (int index = 0; index < count; index++)
                {
                    var value = parameter.Value[index];
                    if (!IsParameterValue(parameter.Type, value) || parameter.Value.Take(index).Any(prior => SameValue(prior, value)))
                        throw Error($"参数 {parameter.Name} 第 {index + 1} 档 {value.GetRawText()} 类型不符或重复。");
                }
            }
            if (entry.Trigger != null && parameters.Count > 0)
            {
                if (parameters.Count != 1 || !parameters.TryGetValue(TriggerSubjectParameter, out var subject) || subject.Type != "String")
                    throw Error($"触发范围须配置为 {TriggerSubjectParameter}:String。");
                foreach (var value in subject.Value)
                    if (value.GetString() is not ("Self" or "Ally" or "Enemy" or "Target" or "All"))
                        throw Error($"未知触发范围 {value.GetRawText()}，可用 Self、Ally、Enemy、Target、All。");
            }

            if (entry.Trigger is { } trigger && !Enum.IsDefined(trigger.Tca.SourceCard))
                throw Error("未知的 SourceCard 配置。");
            if (entry.Assembly is not { } assembly) return;
            if (!Enum.IsDefined(assembly.RequiresEvent)) throw Error("未知的 RequiresEvent 配置。");
            if (assembly.AllowedTriggers == null || assembly.BlockedTriggers == null || assembly.ExcludedParameterCombinations == null)
                throw Error("事件名单和参数互斥配置需要是数组。");
            if (assembly.AllowedTriggers.Count > 0 && assembly.BlockedTriggers.Count > 0)
                throw Error("AllowedTriggers 和 BlockedTriggers 只能配置其中一种。");
            if (!string.IsNullOrEmpty(assembly.ScaleParam) && !parameters.ContainsKey(assembly.ScaleParam))
                throw Error($"ScaleParam 指定的参数 {assembly.ScaleParam} 未定义。");
            if (!string.IsNullOrEmpty(assembly.ScaleParam) && parameters[assembly.ScaleParam].Type is not ("Int" or "Float" or "Double"))
                throw Error($"ScaleParam 指定的 {assembly.ScaleParam} 需要是数值参数。");
            foreach (var combination in assembly.ExcludedParameterCombinations)
            {
                if (combination == null || combination.Count == 0) throw Error("参数互斥条目需要至少一个参数。");
                foreach (var (name, value) in combination)
                    if (!parameters.TryGetValue(name, out var parameter) || !parameter.Value.Any(item => SameValue(item, value)))
                        throw Error($"互斥条目中的 {name}={value.GetRawText()} 没有对应档位。");
            }
        }

        private static bool IsParameterValue(string type, JsonElement value) => type switch
        {
            "Int" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _),
            "Float" or "Double" => value.ValueKind == JsonValueKind.Number && double.IsFinite(value.GetDouble()),
            "Bool" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            _ => value.ValueKind == JsonValueKind.String
        };

        internal static bool SameValue(JsonElement left, JsonElement right)
        {
            if (left.ValueKind != right.ValueKind) return false;
            return left.ValueKind switch
            {
                JsonValueKind.Number => left.TryGetDecimal(out decimal a) && right.TryGetDecimal(out decimal b)
                    ? a == b : left.GetDouble() == right.GetDouble(),
                JsonValueKind.String => left.GetString() == right.GetString(),
                JsonValueKind.True or JsonValueKind.False => true,
                _ => false
            };
        }
    }
}
