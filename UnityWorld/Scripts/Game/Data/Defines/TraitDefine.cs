using System.Text.Json.Serialization;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// Trait 修正器数据（JSON 内嵌结构）
    /// </summary>
    public class TraitModifierData
    {
        [JsonPropertyName("statId")]
        public string StatId { get; set; } = "";

        /// <summary>"flat"（固定值）或 "percent"（百分比）</summary>
        [JsonPropertyName("type")]
        public string Type { get; set; } = "flat";

        [JsonPropertyName("value")]
        public float Value { get; set; }
    }

    /// <summary>
    /// 从 Data/Trait 加载的对象特质定义，可组合属性修正、描述和玩法参数。
    /// </summary>
    public class TraitDefine : DefineBase
    {
        /// <summary>持有此特质时可随对象展示的补充描述。</summary>
        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        /// <summary>特质携带的属性修正（可为空，表示纯描述性特质）</summary>
        [JsonPropertyName("StatModifiers")]
        public List<TraitModifierData> StatModifiers { get; set; } = [];

        /// <summary>是否有属性修正效果</summary>
        [JsonIgnore]
        public bool HasModifiers => StatModifiers.Count > 0;

        /// <summary>可以持有此特质的对象类型，如 Npc 或 Card。</summary>
        public string Type { get; set; } = "";

        /// <summary>配置必填的主分类。</summary>
        public string Category { get; set; } = "";

        /// <summary>天道池内的世界总份数。0 表示不入池，正数按份额分配，与稀有度无关。</summary>
        public int WorldCount { get; set; }

        /// <summary>与本特质不能在同一对象上共存的定义编号。</summary>
        public List<string> Conflicts { get; set; } = [];

        /// <summary>同一对象只能持有非空互斥组中的一个特质。组外冲突仍用 Conflicts 指定。</summary>
        public string ExclusiveGroup { get; set; } = "";

        /// <summary>持续世界周数，-1 代表永久。</summary>
        public int DurationWeeks { get; set; } = -1;

        /// <summary>供策划查阅的原始性格点数。本期仅供参考。</summary>
        public Dictionary<string, float> PersonalityPoints { get; set; } = [];

        /// <summary>获得时随特质附带的卡牌定义。</summary>
        public List<string> Cards { get; set; } = [];

        /// <summary>由其他玩法解释的标记。</summary>
        public List<string> Flags { get; set; } = [];

        /// <summary>供玩法按名称读取的数值参数。</summary>
        public Dictionary<string, float> Numbers { get; set; } = [];

        /// <summary>持有者对目标特质的好感增量。</summary>
        public Dictionary<string, float> Opinion { get; set; } = [];

        /// <summary>与目标特质配对的相性增量。</summary>
        public Dictionary<string, float> Compatibility { get; set; } = [];

        /// <summary>可选的双份显现遗传配置。</summary>
        public TraitInheritance? Inheritance { get; set; }

        /// <summary>按骨架插槽叠加的外观部件。</summary>
        public List<TraitAppearance> Appearance { get; set; } = [];

    }

    /// <summary>显现亲本和潜在携带亲本各自的传递概率，取值 0～1。</summary>
    public sealed record TraitInheritance(float ExpressedChance, float CarrierChance);

    /// <summary>特质外观的骨架、目标槽、目录地址和同槽优先级。</summary>
    public sealed record TraitAppearance(string Rig, string Slot, string Address, int Priority = 0);
}
