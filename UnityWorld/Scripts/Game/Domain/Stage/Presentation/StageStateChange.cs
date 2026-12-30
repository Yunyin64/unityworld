#nullable enable
using System.Text.Json.Serialization;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain;

/// <summary>一次已提交的可见变化。只保存值，时序和来源由所属事件提供。</summary>
[JsonDerivedType(typeof(StageValueChange), "value")]
[JsonDerivedType(typeof(StageStatusChange), "status")]
[JsonDerivedType(typeof(StageCardChange<StageCardPhase>), "phase")]
[JsonDerivedType(typeof(StageCardChange<bool>), "freeze")]
[JsonDerivedType(typeof(StageCardChange<int?>), "counter")]
[JsonDerivedType(typeof(StageCardChange<IReadOnlyList<string>>), "elements")]
[JsonDerivedType(typeof(StageCardChange<StageCardPosition>), "position")]
[JsonDerivedType(typeof(StageCellChange), "cell")]
[JsonDerivedType(typeof(StageBuffChange), "buff")]
[JsonDerivedType(typeof(StageEquipmentChange), "equipment")]
public abstract record StageStateChange(int NpcId);

/// <summary>资源、上限或目标的实际值。空目标与编号零不同。</summary>
public sealed record StageValueChange(int NpcId, string Field, int? Before, int? After) : StageStateChange(NpcId);

/// <summary>角色实际参战状态。败退不由客户端根据血量或体量计算。</summary>
public sealed record StageStatusChange(int NpcId, CombatantStatus Before, CombatantStatus After) : StageStateChange(NpcId);

/// <summary>已经在场的卡牌只记录发生变化的字段。编号由持有者和局内卡共同确定。</summary>
public abstract record StageCardChange(int NpcId, int CardId, string Field) : StageStateChange(NpcId);

/// <summary>卡牌变化的类型和前后值，集合按发生时的顺序复制。</summary>
public sealed record StageCardChange<T>(int NpcId, int CardId, string Field, T Before, T After)
    : StageCardChange(NpcId, CardId, Field);

/// <summary>滑移使用实际中心、朝向与全部本体格，空心卡不根据占格猜中心。</summary>
public sealed record StageCardPosition(PresentationCell Center, BackpackRotation Rotation, IReadOnlyList<PresentationCell> Cells);

/// <summary>新资源的落格。吸灵与移除仍由原事实交付。</summary>
public sealed record StageCellChange(int NpcId, PresentationCell Cell, string Element) : StageStateChange(NpcId);

/// <summary>光环在本次结算提供的属性修正。</summary>
public readonly record struct AuraStatValue(string StatId, string Name, ModifierType Type, float Value);

/// <summary>光环持续提供的状态及其数值。</summary>
public readonly record struct AuraEffectValue(string BuffId, string Name, int Amount);

/// <summary>回放记录的光环值。保留当时的定义名称，脱离原世界也能读取。</summary>
public sealed record StageAuraValue(bool RequiresActivation, ResourceBelowHalf? BelowHalf,
    IReadOnlyList<AuraStatValue> Stats, IReadOnlyList<AuraEffectValue> Effects)
{
    internal static StageAuraValue From(StageNpcModifier aura) =>
        new(aura.SourceCard.IsFaBao, aura.SourceCard.AuraCondition,
            Stage.PresentationCopy(aura.StatModifiers.Select(s =>
                new AuraStatValue(s.StatId, StatDefineMgr.Instance.Get(s.StatId).DisplayName, s.Type, s.Value))),
            Stage.PresentationCopy(aura.Effects.Select(e =>
                new AuraEffectValue(e.BuffId, StageNpcModifierDefineMgr.Instance.Get(e.BuffId).DisplayName, e.Amount))));
}

/// <summary>状态显示值。相同定义、相同来源也可以有不同的到期轮数。</summary>
public sealed record StageBuffValue(long ObservationId, string Id, string DefineId, string Name, string Desc,
    int Stacks, float Duration, float RemainingTime, int? RemainingRounds, string ExpirePolicy)
{
    /// <summary>动态光环的来源卡定义，用于按卡图显示状态。</summary>
    public string SourceCardDefineId { get; init; } = "";
    /// <summary>动态光环的来源卡实例，区分同名副本。</summary>
    public int? SourceCardId { get; init; }
    /// <summary>来源卡维持的效果，普通状态沿用定义中的说明模板。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StageAuraValue? Aura { get; init; }

    /// <summary>只读现有字段，不触发任何玩法查询。</summary>
    public static StageBuffValue From(StageNpcModifier buff) =>
        new(buff.ObservationId, buff.Id, buff.DefineId, buff.DisplayName, buff.Desc, buff.CurrentStack,
            buff.Duration, buff.RemainingTime, buff.RemainingRounds, buff.ExpirePolicy.ToString())
        {
            SourceCardDefineId = buff.SourceCard?.DefineId ?? "",
            SourceCardId = buff.SourceCard?.Id,
            Aura = buff.SourceCard == null ? null : buff.AuraValue
        };
}

/// <summary>首次生效没有前值，失效没有后值。</summary>
public sealed record StageBuffChange(int NpcId, StageBuffValue? Before, StageBuffValue? After) : StageStateChange(NpcId);

/// <summary>本场装备的只读数值。未绑定或无法安全取值时不提供数据。</summary>
public sealed record StageEquipmentValue(int Attack, int Defend, float Speed);

/// <summary>同一装备与绑定它的招式共享一次变化。</summary>
public sealed record StageEquipmentChange(int NpcId, int EquipmentId, StageEquipmentValue? Before, StageEquipmentValue? After)
    : StageStateChange(NpcId);
