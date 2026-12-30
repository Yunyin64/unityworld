using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace UnityWorld.Game.Domain
{
    /// <summary>一条效果链。链中的触发、条件、选区和缩放都只作用于本条效果。</summary>
    public sealed class TcaEffect
    {
        /// <summary>本条效果抽中的模式，在填写槽位之前确定。</summary>
        [JsonConverter(typeof(JsonStringEnumConverter<TcaMode>))]
        public required TcaMode Mode { get; init; }

        /// <summary>按本条模式规定的顺序排列的槽位。</summary>
        public List<TcaSlot> Slots { get; set; } = [];

        // 模式的结构集中在此处，组装、校验和显示共用同一份槽序。
        internal static readonly IReadOnlyDictionary<TcaMode, ImmutableArray<APIType>> ModeSlots =
            new Dictionary<TcaMode, ImmutableArray<APIType>>
            {
                [TcaMode.Action] = [APIType.Action],
                [TcaMode.TriggerAction] = [APIType.Trigger, APIType.Action],
                [TcaMode.Aura] = [APIType.Aura],
                [TcaMode.Contest] = [APIType.Contest],
                [TcaMode.ConditionAction] = [APIType.Condition, APIType.Action],
                [TcaMode.TriggerConditionAction] = [APIType.Trigger, APIType.Condition, APIType.Action],
                [TcaMode.ConditionAura] = [APIType.Condition, APIType.Aura],
                [TcaMode.ConditionContest] = [APIType.Condition, APIType.Contest],
                [TcaMode.ScopeAction] = [APIType.Scope, APIType.Action],
                [TcaMode.TriggerScopeAction] = [APIType.Trigger, APIType.Scope, APIType.Action],
                [TcaMode.ScopeAura] = [APIType.Scope, APIType.Aura],
                [TcaMode.ScopeContest] = [APIType.Scope, APIType.Contest],
                [TcaMode.ScaleAction] = [APIType.Scale, APIType.Action],
                [TcaMode.TriggerScaleAction] = [APIType.Trigger, APIType.Scale, APIType.Action],
                [TcaMode.ScaleAura] = [APIType.Scale, APIType.Aura],
                [TcaMode.ScaleContest] = [APIType.Scale, APIType.Contest],
                [TcaMode.TriggerContest] = [APIType.Trigger, APIType.Contest],
                [TcaMode.TriggerConditionContest] = [APIType.Trigger, APIType.Condition, APIType.Contest]
            }.AsReadOnly();
    }
}
