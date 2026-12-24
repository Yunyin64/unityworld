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
        private TcaCompositionDefine(ModeWeight[] modes, SlotWeight[] slots)
        {
            SlotOrder = slots.ToDictionary(row => row.Kind, row => row.Weight).AsReadOnly();
            var weights = modes.ToDictionary(row => (row.First, row.Second), row => row.Weight);

            // 未配的组合权重为零。按模式表的固定顺序构造，保持相同种子的抽取顺序。
            var rows = new Dictionary<(TcaMode, TcaMode?), float>();
            foreach (var first in TcaEffect.ModeSlots.Keys)
                rows.Add((first, null), weights.GetValueOrDefault((first, (TcaMode?)null)));
            foreach (var first in TcaEffect.ModeSlots.Keys)
            foreach (var second in TcaEffect.ModeSlots.Keys)
                rows.Add((first, second), PairConflict(first, second) == null ? weights.GetValueOrDefault((first, (TcaMode?)second)) : 0);
            Modes = rows.AsReadOnly();
        }

        internal static string? PairConflict(TcaMode first, TcaMode second)
        {
            var left = TcaEffect.ModeSlots[first];
            var right = TcaEffect.ModeSlots[second];
            if (left[0] == APIType.Trigger && right[0] == APIType.Trigger) return $"两条效果都带 {APIType.Trigger} 槽";
            if (left[^1] == APIType.Contest && right[^1] == APIType.Contest) return $"两条效果都以 {APIType.Contest} 结尾";
            return null;
        }

        internal static TcaCompositionDefine Load(string dataRoot)
        {
            string directory = Path.Combine(dataRoot, "Data");
            string path = Path.Combine(directory, SettingsFile);
            using var global = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
            return Read(global.RootElement);
        }

        // 工具可以冷启动或刷新策划刚保存的配置。只从本批文件读取两个全局 ListValue。
        internal static TcaCompositionDefine Read(JsonElement settings)
        {
            JsonElement ListValue(string key) => settings.EnumerateArray()
                .Single(row => row.GetProperty("Key").ValueEquals(key)).GetProperty("ListValue");
            return new TcaCompositionDefine(ListValue(ModeWeightsKey).Deserialize<ModeWeight[]>(JsonOptions)!,
                ListValue(SlotWeightsKey).Deserialize<SlotWeight[]>(JsonOptions)!);
        }
    }
}
