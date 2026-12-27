using System.Linq;
using System.Text.Json.Serialization;
using UnityWorld.Core;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 战斗修正静态配置模板。
    /// 描述一种战斗修正（Buff/Debuff）的属性修正、触发机制及特殊实现。
    /// 运行时由 <see cref="StageNpcModifierDefineMgr"/> 加载，通过 <see cref="CreateModifier"/> 实例化为 <see cref="StageNpcModifier"/>
    /// 挂载到战斗 NPC 上。
    /// </summary>
    public class StageNpcModifierDefine : DefineBase
    {
        /// <summary>玩家看到的效果说明。{Stacks} 显示当前层数，{SignedStacks} 保留增减方向。</summary>
        [JsonPropertyName("Desc")]
        public string Desc { get; set; } = "";

        // ── A. 生命周期 ──────────────────────────────────────

        /// <summary>
        /// 持续时间（战斗 Tick）。
        /// -1 = 永久有效；大于 0 = 有限时长，到期后 Modifier 自动移除。
        /// </summary>
        [JsonPropertyName("Duration")]
        public float Duration { get; set; } = -1f;

        /// <summary>默认持续的持有者轮数，含施加当轮。零表示不按轮到期。</summary>
        public int DurationRounds { get; set; }

        /// <summary>最大叠层（0 表示无上限）</summary>
        [JsonPropertyName("MaxStack")]
        public int MaxStack { get; set; }

        /// <summary>叠层时是否刷新剩余时间</summary>
        [JsonPropertyName("RefreshOnStack")]
        public bool RefreshOnStack { get; set; } = true;

        /// <summary>过期策略（默认 TimeBased）</summary>
        [JsonPropertyName("ExpirePolicy")]
        public ExpirePolicy ExpirePolicy { get; set; } = ExpirePolicy.TimeBased;

        /// <summary>移除触发器 ID，引用 TriggerDefine.ID。为空表示不响应触发器事件。</summary>
        [JsonPropertyName("RemoveTriggerId")]
        public string RemoveTriggerId { get; set; } = "";

        // ── B. 数值修正 ──────────────────────────────────────

        /// <summary>对 StatBlock 的修正列表（Apply 时添加，Remove 时撤销）</summary>
        [JsonPropertyName("StatModifiers")]
        public List<StatModifierEntry> StatModifiers { get; set; } = new();


    }
}
