#nullable enable
using System.Text.Json.Serialization;
using UnityWorld.Core;

namespace UnityWorld.Game.Domain;

/// <summary>纯值表现事实；坐标均为核心零基坐标，所有集合在创建时复制。</summary>
public enum StagePresentationKind
{
    /// <summary>灵元分配事件</summary>
    ManaAssigned,
    /// <summary>卡牌使用事件</summary>
    CardUsed,
    /// <summary>待发槽变化事件</summary>
    PendingChanged,
    /// <summary>拼点结算事件</summary>
    ContestResolved,
    /// <summary>伤害结算事件</summary>
    DamageResolved,
    /// <summary>卡牌加入背包事件</summary>
    CardAddedToBackpack,
    /// <summary>卡牌效果生效事件</summary>
    CardApplied,
    /// <summary>格上灵元或软尘被实际移除。</summary>
    ManaRemoved,
    /// <summary>场上卡被召回候补，卡牌快照保留离场前的占格。</summary>
    CardRecalledFromBackpack,
    /// <summary>闭关中卡牌直接获得修炼点数。</summary>
    CultivationGained,
    /// <summary>补灵成功落格并支付 MP。</summary>
    ManaDrawPaid,
    /// <summary>没有其他表现事实承载的状态变化。</summary>
    StateChanged,
    /// <summary>直接移除或销毁在场卡，不进入候补。</summary>
    CardRemovedFromBackpack
}
/// <summary>保存回放用的格坐标</summary>
/// <param name="X">横向格坐标</param>
/// <param name="Y">纵向格坐标</param>
public sealed record PresentationCell(int X, int Y);
/// <summary>记录一种元素的灵元需求</summary>
/// <param name="Element">需求元素</param>
/// <param name="Count">需要的灵元数量</param>
public sealed record PresentationManaCost(string Element, int Count);
/// <summary>记录盘面上的一个灵元格</summary>
/// <param name="Cell">灵元所在的格坐标</param>
/// <param name="Element">格内灵元的元素</param>
/// <param name="CoveredByCard">移除时是否处在卡牌占格内，用于定位软尘角标。</param>
public sealed record PresentationManaCell(PresentationCell Cell, string Element, bool CoveredByCard = false);
/// <summary>记录可用于局内回放的卡牌快照</summary>
/// <param name="Id">局内卡实例编号</param>
/// <param name="DefineId">卡牌定义编号</param>
/// <param name="Name">卡牌显示名</param>
/// <param name="Size">卡牌体量</param>
/// <param name="Keywords">卡牌拥有的关键词</param>
/// <param name="ManaCost">按元素列出的灵元需求</param>
/// <param name="AssignedElements">已分配给卡牌的灵元元素</param>
/// <param name="Cells">卡牌在背包中的绝对占格</param>
/// <param name="Shape">按当时朝向旋转过的局部轴坐标，未落位时为原始形状</param>
public sealed record StagePresentationCard(int Id, string DefineId, string Name, int Size,
    IReadOnlyList<string> Keywords, IReadOnlyList<PresentationManaCost> ManaCost,
    IReadOnlyList<string> AssignedElements, IReadOnlyList<PresentationCell> Cells, IReadOnlyList<PresentationCell> Shape)
{
    /// <summary>本场摆放的实际朝向。未落位的候补没有局内朝向。</summary>
    public BackpackRotation? Rotation { get; init; }
    /// <summary>事件发生时卡牌中心的内部行列，未落位时为空。</summary>
    public PresentationCell? Center { get; init; }
    /// <summary>记录当时的阶段，入场回放可直接显示已激活的被动卡。</summary>
    public StageCardPhase Phase { get; init; } = StageCardPhase.Waiting;
    /// <summary>记录本次局内所载入的卡牌说明，供拼点近景与回放展示。</summary>
    public string? Description { get; init; }
    /// <summary>卡牌关联装备的局内实例。</summary>
    public int? EquipmentId { get; init; }
    /// <summary>入场时可以安全取得的装备数值。</summary>
    public StageEquipmentValue? Equipment { get; init; }
    /// <summary>入场卡是已装备本体。</summary>
    public bool IsEquipped { get; init; }
    /// <summary>本命物本体标记。</summary>
    public bool IsVital { get; init; }
    /// <summary>该卡本场的真实使用次数。</summary>
    public int UseCount { get; init; }
    /// <summary>该卡本场实际执行 Apply 的次数。</summary>
    public int ApplyCount { get; init; }
    /// <summary>该时点的冻结状态。</summary>
    public bool IsFrozen { get; init; }
    /// <summary>事件发生后本卡的实际余弹。</summary>
    public int? AmmoRemaining { get; init; }
    /// <summary>事件发生时能只读取得的有效弹药上限。</summary>
    public int? AmmoCapacity { get; init; }
    /// <summary>事件发生时的局内物品数量，非物品为零。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Stack { get; init; }
    /// <summary>本场带入的功法进度。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? GongFaPoints { get; init; }
    /// <summary>本场带入的功法修炼加成，仅供详情展示。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<StatModifierEntry>? GongFaStats { get; init; }
}
/// <summary>记录一枚灵元从盘面分配给卡牌的变化</summary>
/// <param name="SourceCell">灵元分配前所在的格</param>
/// <param name="Element">被分配灵元的元素</param>
/// <param name="Before">分配前已充入卡牌的元素</param>
/// <param name="After">分配后已充入卡牌的元素</param>
public sealed record ManaAssignedPresentation(PresentationCell SourceCell, string Element,
    IReadOnlyList<string> Before, IReadOnlyList<string> After, bool LeavesDust = false);
/// <summary>记录卡牌使用时灵元列表的变化</summary>
/// <param name="Before">使用前卡内的灵元元素</param>
/// <param name="After">使用后卡内的灵元元素</param>
public sealed record CardUsedPresentation(IReadOnlyList<string> Before, IReadOnlyList<string> After);
/// <summary>记录拼点请求进入或退出待发槽</summary>
/// <param name="Entered">是否进入待发槽</param>
/// <param name="Reason">待发状态变化原因</param>
/// <param name="ContestType">待发拼点类型</param>
/// <param name="Element">待发拼点元素</param>
/// <param name="Value">待发拼点点数</param>
public sealed record PendingPresentation(bool Entered, string Reason, string ContestType, string Element, int Value);
/// <summary>记录拼点一方的角色、来源和点数</summary>
/// <param name="NpcId">该侧角色编号</param>
/// <param name="Card">该侧来源卡牌</param>
/// <param name="ActionId">该侧发起动作编号</param>
/// <param name="ContestType">该侧拼点类型</param>
/// <param name="Element">该侧拼点元素</param>
/// <param name="Value">该侧拼点点数</param>
public sealed record ContestSidePresentation(int NpcId, StagePresentationCard Card, long? ActionId,
    string ContestType, string Element, int Value);
/// <summary>记录双方拼点及结算结果</summary>
/// <param name="Left">左侧拼点数据</param>
/// <param name="Right">右侧拼点数据</param>
/// <param name="WinnerNpcId">胜方编号，平局时为空</param>
/// <param name="Difference">双方最终点数差</param>
public sealed record ContestPresentation(ContestSidePresentation Left, ContestSidePresentation Right,
    int? WinnerNpcId, int Difference);
/// <summary>记录一次伤害对护盾和生命的实际影响</summary>
/// <param name="SourceNpcId">伤害来源角色编号</param>
/// <param name="SourceCard">伤害来源卡快照</param>
/// <param name="TargetNpcId">承伤角色编号</param>
/// <param name="HpBefore">受伤前生命值</param>
/// <param name="HpAfter">受伤后生命值</param>
/// <param name="HpDamage">扣除的生命值</param>
/// <param name="ShieldAbsorbed">护盾吸收的伤害</param>
/// <param name="DamageType">伤害类型</param>
/// <param name="Element">伤害元素</param>
public sealed record DamagePresentation(int? SourceNpcId, StagePresentationCard? SourceCard, int TargetNpcId,
    int HpBefore, int HpAfter, int HpDamage, int ShieldAbsorbed, string DamageType, string Element);
/// <summary>记录卡牌入场时覆盖的盘面灵元</summary>
/// <param name="ReplacedMana">被入场卡覆盖的灵元格</param>
public sealed record CardAddedPresentation(IReadOnlyList<PresentationManaCell> ReplacedMana);
/// <summary>记录一次卡牌生效的回放信息</summary>
/// <param name="Origin">效果的触发来源</param>
/// <param name="IsPassive">是否由被动效果生效</param>
public sealed record CardAppliedPresentation(string Origin, bool IsPassive);

/// <summary>序号与关联 ID 仅属于观察通道，不复用玩法事件计数或随机数。</summary>
/// <param name="Tick">事件发生的局内时步</param>
/// <param name="Sequence">回放事件的单调序号</param>
/// <param name="IsInitialization">是否在局内初始化期间</param>
/// <param name="Kind">回放事件类型</param>
/// <param name="NpcId">事件主体角色编号</param>
/// <param name="Card">相关卡牌快照</param>
/// <param name="ActionId">关联动作编号</param>
/// <param name="ParentActionId">上游动作编号</param>
/// <param name="ContestId">关联拼点编号</param>
/// <param name="EffectId">关联效果编号</param>
/// <param name="ManaAssigned">灵元分配详情</param>
/// <param name="CardUsed">卡牌使用详情</param>
/// <param name="Pending">待发槽变化详情</param>
/// <param name="Contest">拼点结算详情</param>
/// <param name="Damage">伤害结算详情</param>
/// <param name="CardAdded">入场覆盖灵元详情</param>
/// <param name="Applied">卡牌生效详情</param>
/// <param name="ManaRemoved">实际消散的格子和原元素。</param>
/// <param name="CultivationGain">单次动作直接贡献的点数，未计入周倍率和收功上限。</param>
/// <param name="ManaDrawMp">本次补灵实扣的 MP，按正数记录。</param>
public sealed record StagePresentationEvent(
    int Tick, long Sequence, bool IsInitialization, StagePresentationKind Kind, int NpcId,
    StagePresentationCard? Card, long? ActionId, long? ParentActionId, long? ContestId, long? EffectId,
    ManaAssignedPresentation? ManaAssigned = null, CardUsedPresentation? CardUsed = null,
    PendingPresentation? Pending = null, ContestPresentation? Contest = null, DamagePresentation? Damage = null,
    CardAddedPresentation? CardAdded = null, CardAppliedPresentation? Applied = null,
    PresentationManaCell? ManaRemoved = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int CultivationGain = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int ManaDrawMp = 0)
{
    /// <summary>卡牌已经离开实际占格，可能召回、治愈或销毁。</summary>
    [JsonIgnore]
    public bool LeavesBackpack => Kind is StagePresentationKind.CardRecalledFromBackpack or StagePresentationKind.CardRemovedFromBackpack;

    /// <summary>产生本次结果的前一笔事实。跨队列只传已发生的序号。</summary>
    public long? CauseSequence { get; init; }

    /// <summary>与本事件同时交付的附加值，原有载荷已表达的字段不重复记录。</summary>
    public IReadOnlyList<StageStateChange> Changes { get; init; } = Array.Empty<StageStateChange>();
}

/// <summary>延迟请求只携带值关联；不改原有伤害来源或玩法上下文。</summary>
/// <param name="ActionId">延迟请求关联的动作编号</param>
/// <param name="ParentActionId">延迟请求关联的上游动作编号</param>
/// <param name="ContestId">延迟请求关联的拼点编号</param>
/// <param name="EffectId">延迟请求关联的效果编号</param>
internal sealed record PresentationOrigin(long? ActionId, long? ParentActionId, long? ContestId, long? EffectId,
    long? CauseSequence = null);
