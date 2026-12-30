using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Data
{
    /// <summary>素材对所在效果的显式触发槽的要求。</summary>
    public enum TcaEventRequirement
    {
        /// <summary>可在卡牌自身结算或触发事件中使用。</summary>
        None,
        /// <summary>必须有显式触发槽，接受任意事件。</summary>
        Any,
        /// <summary>显式事件必须可能提供来源卡。</summary>
        SourceCard
    }

    /// <summary>动作或条件素材在拼装时使用的槽位、抽取、评分与连接规则。</summary>
    public sealed class TcaAssemblyConfig
    {
        /// <summary>本素材可填的槽位类型。Condition 约定返回真假，Scale 约定返回数值。</summary>
        [JsonPropertyName("APIType")]
        [JsonConverter(typeof(JsonStringEnumConverter<APIType>))]
        public APIType APIType { get; set; } = APIType.None;

        /// <summary>Scope 交给本段后续槽位的目标类型，选卡填 CardDomain，选角色填 NpcDomain。</summary>
        [JsonPropertyName("ScopeDomain")]
        public string ScopeDomain { get; set; } = "";

        /// <summary>在相容素材中抽中此模板的相对权重。</summary>
        [JsonPropertyName("Weight")]
        public float Weight { get; set; } = 1f;

        /// <summary>本模板的基础分，与本条效果的其他节点分相加。</summary>
        [JsonPropertyName("Score")]
        public float Score { get; set; } = 0f;

        /// <summary>本模板对所在效果的评分倍率。</summary>
        [JsonPropertyName("Multiplier")]
        public float Multiplier { get; set; } = 1f;

        /// <summary>允许的事件 ID、结算回调或结尾类别（如 Aura），空表表示不限。</summary>
        [JsonPropertyName("AllowedHooks")]
        public List<string> AllowedHooks { get; set; } = [];

        /// <summary>本素材需要同一段的触发事件提供什么。</summary>
        [JsonConverter(typeof(JsonStringEnumConverter<TcaEventRequirement>))]
        public TcaEventRequirement RequiresEvent { get; set; }

        /// <summary>排除的事件 ID、结算回调或结尾类别，优先于允许名单。</summary>
        [JsonPropertyName("BlockedHooks")]
        public List<string> BlockedHooks { get; set; } = [];

        /// <summary>本素材禁止的参数取值组合。一条声明中的参数全部匹配时排除此填法。</summary>
        [JsonPropertyName("ExcludedParameterCombinations")]
        public List<Dictionary<string, JsonElement>> ExcludedParameterCombinations { get; set; } = [];

        /// <summary>接收本段数值缩放的参数名，留空表示普通模板。</summary>
        [JsonPropertyName("ScaleParam")]
        public string ScaleParam { get; set; } = "";

        /// <summary>光环模板绑定的战斗回调名。</summary>
        [JsonPropertyName("Hook")]
        public string Hook { get; set; } = "";
    }
}
