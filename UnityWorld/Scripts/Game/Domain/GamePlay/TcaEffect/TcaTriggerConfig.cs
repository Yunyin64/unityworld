using System.Text.Json.Serialization;

namespace UnityWorld.Game.Data
{
    /// <summary>事件作为 T 槽素材时使用的抽取权重和评分。</summary>
    public sealed class TcaTriggerConfig
    {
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
