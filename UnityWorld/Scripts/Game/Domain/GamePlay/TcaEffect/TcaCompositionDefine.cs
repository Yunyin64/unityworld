using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Data
{
    /// <summary>同一批次共用的模式权重和槽位顺序权重。</summary>
    internal sealed class TcaCompositionDefine
    {
        internal const string SettingsFile = "GlobalSetting.json";
        internal const string ModeWeightsKey = "TcaModeWeights";
        internal const string SlotWeightsKey = "TcaSlotOrderWeights";

        private sealed record ModeWeight([property: JsonRequired] TcaMode First, TcaMode? Second, [property: JsonRequired] float Weight);
        private sealed record SlotWeight([property: JsonRequired] APIType Kind, [property: JsonRequired] float Weight);
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters =
            {
                new JsonStringEnumConverter<TcaMode>(allowIntegerValues: false),
                new JsonStringEnumConverter<APIType>(allowIntegerValues: false)
            }
        };

        internal IReadOnlyDictionary<(TcaMode First, TcaMode? Second), float> Modes { get; }
        internal IReadOnlyDictionary<APIType, float> SlotOrder { get; }
        private TcaCompositionDefine(JsonElement modeRows, JsonElement slotRows, string dataDirectory)
        {
            string path = Path.Combine(dataDirectory, SettingsFile);
            Modes = BuildModes(modeRows, path);
            var order = new Dictionary<APIType, float>();
            foreach (var entry in ReadRows<SlotWeight>(slotRows, path, SlotWeightsKey))
            {
                if (!TcaEffect.ModeSlots.Values.Any(slots => slots.Contains(entry.Kind)))
                    throw new InvalidDataException($"{path} 的 {SlotWeightsKey} 含有未知槽位 {entry.Kind}。");
                ValidateWeight(entry.Weight, path, SlotWeightsKey, entry.Kind.ToString());
                if (!order.TryAdd(entry.Kind, entry.Weight))
                    throw new InvalidDataException($"{path} 的 {SlotWeightsKey} 重复配置了 {entry.Kind}。");
            }
            SlotOrder = order.AsReadOnly();
        }

        internal static string? PairConflict(TcaMode first, TcaMode second)
        {
            var left = TcaEffect.ModeSlots[first];
            var right = TcaEffect.ModeSlots[second];
            if (left[0] == APIType.Trigger && right[0] == APIType.Trigger) return $"两条效果都带 {APIType.Trigger} 槽";
            if (left[^1] == APIType.Contest && right[^1] == APIType.Contest) return $"两条效果都以 {APIType.Contest} 结尾";
            return null;
        }

        private static IReadOnlyDictionary<(TcaMode First, TcaMode? Second), float> BuildModes(JsonElement source, string path)
        {
            var rows = new Dictionary<(TcaMode, TcaMode?), float>();
            foreach (TcaMode first in TcaEffect.ModeSlots.Keys) rows.Add((first, null), 0);
            foreach (TcaMode first in TcaEffect.ModeSlots.Keys)
            foreach (TcaMode second in TcaEffect.ModeSlots.Keys)
                rows.Add((first, second), 0);

            var configured = new HashSet<(TcaMode, TcaMode?)>();
            foreach (var entry in ReadRows<ModeWeight>(source, path, ModeWeightsKey))
            {
                var key = (entry.First, entry.Second);
                string name = entry.Second.HasValue ? $"{entry.First}。{entry.Second}" : entry.First.ToString();
                if (!rows.ContainsKey(key))
                    throw new InvalidDataException($"{path} 的 {ModeWeightsKey} 含有未知模式 {name}。");
                ValidateWeight(entry.Weight, path, ModeWeightsKey, name);
                if (entry.Weight > 0 && entry.Second is { } second && PairConflict(entry.First, second) is { } reason)
                    throw new InvalidDataException($"{path} 的 {ModeWeightsKey} 行 {name} 权重必须为 0，{reason}。");
                if (!configured.Add(key))
                    throw new InvalidDataException($"{path} 的 {ModeWeightsKey} 重复配置了 {name}。");
                rows[key] = entry.Weight;
            }
            return rows.AsReadOnly();
        }

        private static void ValidateWeight(float weight, string path, string key, string row)
        {
            if (!float.IsFinite(weight) || weight < 0)
                throw new InvalidDataException($"{path} 的 {key} 行 {row} 权重应为有限的非负数。");
        }

        private static IEnumerable<T> ReadRows<T>(JsonElement array, string path, string key) where T : class
        {
            int index = 0;
            foreach (var row in array.EnumerateArray())
            {
                T entry;
                try
                {
                    entry = row.Deserialize<T>(JsonOptions) ?? throw new JsonException("权重行应为对象。");
                }
                catch (JsonException ex)
                {
                    throw new InvalidDataException($"{path} 的 {key}[{index}] {row.GetRawText()}：{ex.Message}", ex);
                }
                yield return entry;
                index++;
            }
        }

        internal static TcaCompositionDefine Load(string dataRoot)
        {
            string directory = Path.Combine(dataRoot, "Data");
            string path = Path.Combine(directory, SettingsFile);
            try
            {
                using var global = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
                return Read(global.RootElement, directory);
            }
            catch (JsonException ex) { throw new InvalidDataException($"{path}：{ex.Message}", ex); }
        }

        // 工具可以冷启动或刷新策划刚保存的配置。只从本批文件读取两个全局 ListValue。
        internal static TcaCompositionDefine Read(JsonElement settings, string dataDirectory)
        {
            string path = Path.Combine(dataDirectory, SettingsFile);
            if (settings.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException($"{path} 的根节点应为全局配置数组。");
            return new TcaCompositionDefine(ListValue(ModeWeightsKey), ListValue(SlotWeightsKey), dataDirectory);

            JsonElement ListValue(string key)
            {
                var matches = settings.EnumerateArray().Where(row => row.ValueKind == JsonValueKind.Object &&
                    row.TryGetProperty("Key", out var name) && name.ValueKind == JsonValueKind.String && name.ValueEquals(key)).ToArray();
                if (matches.Length != 1 || !matches[0].TryGetProperty("ListValue", out var value) || value.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException($"{path} 需要一条 Key 为 {key} 的 ListValue 数组。");
                return value;
            }
        }
    }
}
