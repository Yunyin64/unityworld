using UnityWorld.Game.Domain;

namespace UnityWorld.Game.World;

/// <summary>世界完成一周后的只读结果。</summary>
/// <param name="Before">本周推进前的日期。</param>
/// <param name="After">本周推进后的日期。</param>
/// <param name="Npcs">按位面及出生顺序记录的角色行动结果。</param>
public sealed record WorldWeekResult(WorldDate Before, WorldDate After, IReadOnlyList<NpcWeekResult> Npcs);
