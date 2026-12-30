using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Battle;

// Value-only contracts. No core entities, Lua contexts, or live collections cross this boundary.
/// <summary>Zero-based core backpack coordinates.</summary>
public sealed record CellSnapshot(int X, int Y);
/// <summary>A copied unassigned mana entity at its actual cell.</summary>
public sealed record ManaSnapshot(int X, int Y, string Element);
/// <summary>A copied card resource requirement.</summary>
public sealed record ElementAmount(string Element, int Amount);
/// <summary>The currently occupied pending slot; absent means currently empty, not no prior action.</summary>
public sealed record PendingSnapshot(int CardId, string DefineId, string Name, string ContestType, int Value, string Element);
/// <summary>Already-existing NPC modifier values, without dynamic stat evaluation.</summary>
public sealed record BuffSnapshot(string Id, string DefineId, string Name, int Stacks, float Duration, float RemainingTime, string ExpirePolicy)
{
    /// <summary>同一场内稳定唯一的状态编号。</summary>
    public long ObservationId { get; init; }
    /// <summary>录制时的效果说明模板，独立试战窗口无需重新加载出战方的配置。</summary>
    public string Desc { get; init; } = "";
    /// <summary>维持光环的卡牌实例，区分同名来源。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SourceCardId { get; init; }
    /// <summary>光环所用的来源卡图，普通状态仍按自身定义查图。</summary>
    public string SourceCardDefineId { get; init; } = "";
    /// <summary>剩余的持有者轮数，包含当前轮。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? RemainingRounds { get; init; }
}
/// <summary>A single card instance with copied occupancy, resources, and actual activation counters.</summary>
public sealed record CardSnapshot(int Id, string DefineId, string Name, int Size, string Phase, bool IsFrozen,
    int UseCount, int ApplyCount, bool IsMain, bool IsWound, IReadOnlyList<CellSnapshot> Cells,
    IReadOnlyList<string> AssignedElements, IReadOnlyList<ElementAmount> RequiredElements)
{
    /// <summary>按本场朝向归一化的局部轴坐标，与合成盘上的实际占格区分。</summary>
    public required IReadOnlyList<BackpackCell> Shape { get; init; }
    /// <summary>当前帧的内部中心，未落位时为空。</summary>
    public CellSnapshot? Center { get; init; }
    /// <summary>本场卡牌相对于初始形状的朝向。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Rotation { get; init; }
    /// <summary>此实例是战前生效的装备。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsEquipped { get; init; }
    /// <summary>此实例属于本命物本体。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsVital { get; init; }
    /// <summary>本场卡牌现有的关键词。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<string>? Keywords { get; init; }
    /// <summary>本场已提交的余弹。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? AmmoRemaining { get; init; }
    /// <summary>仅在可安全读取有效上限时填入。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? AmmoCapacity { get; init; }
    /// <summary>这一帧的局内物品数量，非物品为零。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Stack { get; init; }
    /// <summary>招式和装备本体的关联编号。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? EquipmentId { get; init; }
    /// <summary>本卡装备或绑定装备在该时点的实际属性。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StageEquipmentValue? Equipment { get; init; }
    /// <summary>随战斗快照带出的功法实例进度。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? GongFaPoints { get; init; }
    /// <summary>录制时这册功法已领取的修炼加成。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<StatModifierEntry>? GongFaStats { get; init; }
}
/// <summary>一名角色的实际布局和独立时钟。BatchIndex 指向下一批，从 0 开始。</summary>
public sealed record BackpackSnapshot(int Width, int Height, int Capacity, int MainCardId, int BatchIndex, int Round,
    decimal ScanProgress, int HasteTicks, int SlowTicks, IReadOnlyList<CellSnapshot> ValidCells, IReadOnlyList<ManaSnapshot> Mana)
{
    /// <summary>整轮有序格，保留本体标记、跳过空圈后的实际圈号和每批起点。</summary>
    public required IReadOnlyList<BackpackScanBatch> ScanBatches { get; init; }
    /// <summary>扫法随出战主功法固定。</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<BackpackScanMode>))]
    public BackpackScanMode ScanMode => ScanBatches[0].Mode;
    /// <summary>一轮实际消耗间隔的批数。</summary>
    public int BatchCount => ScanBatches.Count;
    /// <summary>累计已结算批数。跨轮统计和显示过渡使用同一基准。</summary>
    [JsonIgnore] public int CompletedBatches => (Round - 1) * BatchCount + BatchIndex;
    /// <summary>扩圈使用合成盘内的真实圆心。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CellSnapshot? ScanCenter { get; init; }
    /// <summary>眩晕时停止自然推进，充能仍按真实进度显示。</summary>
    public int StunTicks { get; init; }
    /// <summary>战斗详情按出战时的功法等级读取固定格和圆心。</summary>
    public int MainGongFaLevel { get; init; } = 1;
    /// <summary>原主包偏移。错行以此为基准，向上扩包不改变格间关系。</summary>
    public CellSnapshot MainOrigin { get; init; } = new(0, 0);
    /// <summary>本帧已落尘的真实坐标。旧快照与旧演示数据默认无尘。</summary>
    public IReadOnlyList<CellSnapshot> ManaDust { get; init; } = Array.Empty<CellSnapshot>();
    /// <summary>武修专用装备位。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<CellSnapshot>? EquipmentCells { get; init; }
    /// <summary>本命物提供的可用扩展格。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<CellSnapshot>? ExpansionCells { get; init; }
}
/// <summary>Copied current numbers. Nullable maxima are only initial existing-cache references, never final dynamic limits.</summary>
public sealed record NpcSnapshot(int Id, string Name, string Team, string Status, int Hp, int Mp, int Sp, int Shield,
    float? HpMaxReference, float? MpMaxReference, float? SpMaxReference, BackpackSnapshot Backpack,
    IReadOnlyList<CardSnapshot> Cards, IReadOnlyList<BuffSnapshot> Buffs, PendingSnapshot? Pending)
{
    // 参考字段保留以兼容旧逐 Tick 基线；显示使用当前只读求值结果。
    public int? HpMax { get; init; }
    public int? MpMax { get; init; }
    public int? SpMax { get; init; }
    public string? StatReadError { get; init; }
    /// <summary>该角色装配时解析出的外观副本。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BattleActorLook? Appearance { get; init; }
    /// <summary>角色类型，用于没有完整装束时挑选演出轮廓。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NpcType { get; init; }
}
/// <summary>One participant's explicit core result.</summary>
public sealed record CombatantResultSnapshot(int NpcId, string Team, string Status);
/// <summary>A normal core result; runtime failure is represented separately.</summary>
public sealed record BattleResultSnapshot(string Reason, string WinnerTeam, int TotalTicks, IReadOnlyList<CombatantResultSnapshot> Combatants);
/// <summary>Complete immutable value projection committed after initialization or one whole logical Tick.</summary>
public sealed record BattleSnapshot(int Tick, int WorldTick, int TicksPerBatch, bool IsFinished,
    IReadOnlyList<NpcSnapshot> Participants, BattleResultSnapshot? Result, string? Error)
{
    /// <summary>本场视角所属的玩家实例编号。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MainPlayerId { get; init; }
    /// <summary>玩家当前有效对手的实例编号。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CurrentTargetId { get; init; }
    /// <summary>供可重复演出使用的案例战斗种子。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CombatSeed { get; init; }
    /// <summary>用于舞台初始站位的参战者装配顺序。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? ParticipantOrder { get; init; }
    /// <summary>Value state before successful initialization.</summary>
    public static BattleSnapshot Empty { get; } = new(0, 0, 10, false, Array.Empty<NpcSnapshot>(), null, null);
}
/// <summary>Received original trace or known event fields, with actual battle Tick and local receipt order.</summary>
public sealed record BattleRecord(long Sequence, int Tick, string Source, string Name, string Text,
    long? EventId, long? ChainId, int? CasterId, int? SourceCardId, IReadOnlyDictionary<string, string> Fields)
{
    /// <summary>可靠关联的表现事实。未关联的战报保留到该步收尾。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? PresentationSequence { get; init; }
}
/// <summary>Canonical comparison data shared by the Godot host and standalone verification process.</summary>
public sealed record BattleVerificationFrame(BattleSnapshot Snapshot, IReadOnlyList<string> Trace);

/// <summary>Shared wire format for case replay and per-Tick verification.</summary>
public static class BattleJson
{
    /// <summary>Stable camel-case JSON serialization options.</summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };
    /// <summary>Serialize a value snapshot without referencing core runtime objects.</summary>
    public static string SerializeSnapshot(BattleSnapshot snapshot) => JsonSerializer.Serialize(snapshot, Options);
    /// <summary>Serialize one canonical JSONL verification frame.</summary>
    public static string SerializeFrame(BattleVerificationFrame frame) => JsonSerializer.Serialize(frame, Options);
}
