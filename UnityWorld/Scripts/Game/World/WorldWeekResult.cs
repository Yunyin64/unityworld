namespace UnityWorld.Game.World;

/// <summary>世界完成一周后的只读结果。</summary>
/// <param name="Before">本周推进前的日期。</param>
/// <param name="After">本周推进后的日期。</param>
public sealed record WorldWeekResult(WorldDate Before, WorldDate After);
