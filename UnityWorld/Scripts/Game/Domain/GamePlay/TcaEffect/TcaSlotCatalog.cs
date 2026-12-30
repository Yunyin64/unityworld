using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>一次制卡读取的素材目录。草稿只持有素材 ID 与本槽实际参数。</summary>
    internal sealed class TcaSlotCatalog
    {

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
            reader.Load();
            return reader.GetAll();
        }

        // 只缓存当前素材快照下不带手选参数的范围，按选区区分可用档位。
        internal readonly System.Collections.Concurrent.ConcurrentDictionary<(string Id, string? ScopeId), (double Min, double Max)> ScoreRanges = new();
        internal readonly System.Collections.Concurrent.ConcurrentDictionary<TcaMode, double> ModeMinimum = new();
        internal IReadOnlyDictionary<string, Entry> Entries { get; }
        internal ILookup<APIType, Entry> Available { get; }
        internal IReadOnlyDictionary<string, string> UnavailableReasons { get; }

        internal TcaSlotCatalog(string directory, IEnumerable<string> files, JsonElement settings,
            IEnumerable<(string ID, string DisplayName)> cards)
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
                    entries.Add(entry.Id, entry);
                }
            }
            ConditionDefineMgr.BindParameterChoices(entries.Values.Select(entry => entry.Definition).OfType<ConditionDefine>(),
                settings, cards);
            Entries = entries.AsReadOnly();
            var reasons = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in entries.Values)
            {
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
