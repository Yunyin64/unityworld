using System.Text.Json.Serialization;

namespace UnityWorld.Game.Data
{
    /// <summary>派发该事件时，原始事件上下文是否携带来源卡。</summary>
    public enum TcaEventSourceCard
    {
        /// <summary>事件没有来源卡。</summary>
        None,
        /// <summary>部分派发路径带来源卡。</summary>
        Optional,
        /// <summary>每次派发都有来源卡。</summary>
        Always
    }

    /// <summary>事件作为 T 槽素材时使用的抽取权重和评分。</summary>
    public sealed class TcaTriggerConfig
    {
        /// <summary>拼装器可从本事件取得的来源卡。</summary>
        [JsonConverter(typeof(JsonStringEnumConverter<TcaEventSourceCard>))]
        public TcaEventSourceCard SourceCard { get; set; }

        /// <summary>抽中此触发事件的整数权重，默认 0。</summary>
        [JsonPropertyName("Weight")]
        public int Weight { get; set; } = 0;

        /// <summary>触发的整数基础分，与本条效果的其他节点分相加。</summary>
        [JsonPropertyName("Score")]
        public int Score { get; set; } = 0;

        /// <summary>触发对所在效果的评分倍率。</summary>
        [JsonPropertyName("Multiplier")]
        public float Multiplier { get; set; } = 1f;
    }
}
