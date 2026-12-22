using System.Collections.Generic;
using System.Text.Json.Serialization;
using UnityWorld.Game.Domain.Combat;

namespace Xianxia.Client.Battle;

/// <summary>一次完整逻辑步的值包。空事件步也提交；显示帧率不参与编号。</summary>
public sealed record BattlePresentationFrame(int SchemaVersion, string SessionId, int Tick, bool IsInitialization,
    BattleSnapshot Snapshot, IReadOnlyList<CombatPresentationEvent> Events, long FirstSequence, long LastSequence)
{
    /// <summary>版本 2 记录角色扫描批次和卡牌事件朝向。</summary>
    public const int CurrentSchemaVersion = 2;

    /// <summary>客户端从原有战报提取的本批直击点数，以对应的伤害事件序号为键。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<long, int>? StrikePoints { get; init; }
}
