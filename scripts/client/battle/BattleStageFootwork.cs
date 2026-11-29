using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using UnityWorld.Core;
using UnityWorld.Game.Domain.Combat;

namespace Xianxia.Client.Battle;

/// <summary>单个演员从起脚、接触到落稳的舞台脚点。固定脚点仍可播放身体动作。</summary>
internal readonly record struct BattleStageStep(int NpcId, Vector2 Start, Vector2 Contact, Vector2 Landing, bool Moves)
{
    internal Vector2 Sample(float progress, float contactProgress)
    {
        if (!Moves || progress <= 0) return Start;
        if (progress >= 1) return Landing;
        if (progress <= contactProgress)
            return Vector2.Lerp(Start, Contact, Smooth(progress / contactProgress));
        return Vector2.Lerp(Contact, Landing, Smooth((progress - contactProgress) / (1 - contactProgress)));
    }

    internal static float Smooth(float progress) => progress * progress * (3 - 2 * progress);
}

/// <summary>一次交手的双人步法。保留未经边界裁切的候选供落脚前复核。</summary>
internal sealed record BattleStageMove(BattleStageStep First, BattleStageStep Second, Vector2 Contact, bool IsRanged,
    Vector2 FirstCandidate, Vector2 SecondCandidate)
{
    internal BattleStageStep? For(int npcId) =>
        npcId == First.NpcId ? First : npcId == Second.NpcId ? Second : null;
}

/// <summary>用战斗事实选择可复现的舞台坐标。每个交手的两个落点一起提交。</summary>
internal sealed class BattleStageFootwork
{
    private const float Center = 50;
    private const float MinX = 4;
    private const float MaxX = 96;
    private const float MinY = 19;
    private const float MaxY = 81;
    internal const float MinimumFrontlineGap = 18;
    internal const float MinimumMeleeGap = 14;
    internal const float SameCampSpacingX = 13;
    internal const float SameCampSpacingY = 23;
    private const float LineClearance = MinimumFrontlineGap / 2;
    private const float SpacingTolerance = .0001f;
    private readonly int seed;
    private readonly bool correctCenter;
    private readonly Dictionary<int, bool> left = new();
    private readonly Dictionary<int, Vector2> feet = new();
    private HashSet<int> active;

    internal IReadOnlyDictionary<int, Vector2> Feet => feet;
    internal float? CenterLine { get; private set; }

    internal BattleStageFootwork(int seed, IReadOnlyList<NpcSnapshot> roster, bool correctCenter = true)
    {
        this.seed = seed;
        this.correctCenter = correctCenter;
        // 第一个阵营作为左方的兼容路径供既有演示夹具使用。正式 A/B 名单始终由阵营决定方向。
        string leftTeam = roster.Any(npc => npc.Team == "TeamA") ? "TeamA" : roster.FirstOrDefault()?.Team ?? "";
        foreach (var group in roster.GroupBy(npc => npc.Team == leftTeam))
        {
            var side = group.ToArray();
            int columns = (side.Length + 2) / 3;
            for (int index = 0; index < side.Length; index++)
            {
                int column = index / 3;
                int rowCount = Math.Min(3, side.Length - column * 3);
                int row = index % 3;
                float sideSign = group.Key ? -1 : 1;
                float distance, y;
                if (columns == 1)
                {
                    // 小队前后错开，让战场一眼能分清谁在最前。
                    distance = 16 + row * (rowCount == 3 ? 8 : 12);
                    y = Center + (row - (rowCount - 1) * .5f) * 26 + sideSign * 2;
                }
                else
                {
                    // 每列错开半个纵深间距，同侧最多 12 人仍能满足标准脚点间距。
                    float front = columns <= 3 ? 13 : 10;
                    float spacing = Math.Min(11.5f, (Center - MinX - front) / (columns - 1));
                    distance = front + column * spacing;
                    y = 21.75f + (row + (column % 2) * .5f) * 23.5f;
                }
                left[side[index].Id] = group.Key;
                feet[side[index].Id] = new(Center + sideSign * distance, y);
            }
        }
        active = roster.Where(npc => npc.Status == "Active").Select(npc => npc.Id).ToHashSet();
        RefreshCenterLine();
    }

    internal void SetActive(IEnumerable<int> ids)
    {
        var current = ids.Where(feet.ContainsKey).ToHashSet();
        if (active.SetEquals(current)) return;
        active = current;
        RefreshCenterLine();
    }

    // 预备位置固定在动作开始时。并发动作到达落脚时只复核边界和可用空间。
    internal BattleStageMove? Plan(CombatPresentationEvent fact)
    {
        int firstId, secondId;
        bool firstMoves, secondMoves, ranged;
        if (fact.Contest is { } contest)
        {
            firstId = contest.Left.NpcId;
            secondId = contest.Right.NpcId;
            ranged = contest.Left.ContestType == "SheJi" || contest.Right.ContestType == "SheJi";
            firstMoves = StepsForward(contest.Left.ContestType);
            secondMoves = StepsForward(contest.Right.ContestType);
        }
        else if (fact.Damage is { SourceNpcId: int source } damage && source != damage.TargetNpcId &&
            damage.DamageType is "Zhan" or "Ci" or "Da" or "SheJi")
        {
            firstId = source;
            secondId = damage.TargetNpcId;
            ranged = damage.DamageType == "SheJi";
            firstMoves = !ranged;
            secondMoves = false;
        }
        else
        {
            return null;
        }

        if (!feet.TryGetValue(firstId, out var originA) || !feet.TryGetValue(secondId, out var originB))
            return null;
        Vector2 difference = originB - originA;
        float distance = difference.Length();
        Vector2 facing = Unit(difference, new(left[firstId] ? 1 : -1, 0));
        Vector2 across = new(-facing.Y, facing.X);
        ulong mixedSeed = unchecked((ulong)fact.Sequence * 0x9E3779B97F4A7C15UL + (uint)seed);
        // 每次交手用独立的 Rng，复播时不会消耗核心随机流。
        var random = new Rng(unchecked((int)(mixedSeed ^ (mixedSeed >> 32))));
        // 在两位演员之间抽取窄椭圆内的接触点。一次事件的值与当前帧率无关。
        float angle = random.Range(0f, MathF.Tau);
        float radius = MathF.Sqrt(random.Range(0f, 1f));
        Vector2 contact = (originA + originB) * .5f;
        contact += facing * (MathF.Cos(angle) * radius * Math.Min(9, distance * .20f));
        contact += across * (MathF.Sin(angle) * radius * Math.Min(5, distance * .13f));
        contact.Y = Math.Clamp(contact.Y, MinY, MaxY);

        Vector2 pointA = originA;
        Vector2 pointB = originB;
        if (firstMoves && secondMoves)
        {
            float clearance = Math.Min(3.8f, distance * .22f);
            pointA = WithinStage(contact - facing * clearance);
            pointB = WithinStage(contact + facing * clearance);
            if (!ranged)
            {
                // 接触点仍在双方之间，演员各站在武器可及的一侧。
                float halfGap = Math.Min(MinimumMeleeGap, MathF.Abs(difference.X)) / 2;
                contact.X = Math.Clamp(contact.X, Math.Min(originA.X, originB.X) + halfGap,
                    Math.Max(originA.X, originB.X) - halfGap);
                float direction = MathF.Sign(difference.X);
                pointA.X = contact.X - direction * halfGap;
                pointB.X = contact.X + direction * halfGap;
            }
        }
        else if (firstMoves || secondMoves)
        {
            // 接箭只迎出一小步。贴身直击停在受击者身前，受击者留在原脚点。
            float gap = MathF.Abs(difference.X);
            float approachLimit = gap > MinimumMeleeGap ? distance * (1 - MinimumMeleeGap / gap) : 0;
            float step = ranged ? Math.Min(approachLimit, Math.Min(11, distance * .30f)) : approachLimit;
            if (firstMoves) pointA = WithinStage(originA + facing * step);
            if (secondMoves) pointB = WithinStage(originB - facing * step);
            contact = ranged ? (firstMoves ? pointA : pointB) : (firstMoves ? originB : originA);
        }
        else
        {
            contact = originB;
        }

        Vector2 incoming = (pointA - originA) - (pointB - originB);
        Vector2 normal = Unit(incoming, facing);
        // 两侧共享一次偏角，读起来是同一次碰撞的反冲。
        float tilt = random.Range(-.34f, .34f);
        Vector2 recoil = new(normal.X * MathF.Cos(tilt) - normal.Y * MathF.Sin(tilt),
            normal.X * MathF.Sin(tilt) + normal.Y * MathF.Cos(tilt));
        float pointDifference = Math.Max(0, fact.Contest?.Difference ?? 0);
        float resultScale = .40f * pointDifference / (pointDifference + 4);
        int? winner = fact.Contest?.WinnerNpcId;
        float baseDistance = firstMoves && secondMoves ? 12 : ranged ? 8 : 15;
        float shift = CenterLine is float line && correctCenter ? CenterShift(line) : 0;

        Vector2 Candidate(int npcId, Vector2 start, Vector2 hit, Vector2 direction, bool moves)
        {
            if (!moves) return start;
            float result = winner == null ? 1 : winner == npcId ? 1 - resultScale : 1 + resultScale;
            return hit + direction * (baseDistance * result) + new Vector2(shift, 0);
        }

        Vector2 candidateA = Candidate(firstId, originA, pointA, -recoil, firstMoves);
        Vector2 candidateB = Candidate(secondId, originB, pointB, recoil, secondMoves);
        var move = new BattleStageMove(new(firstId, originA, pointA, candidateA, firstMoves),
            new(secondId, originB, pointB, candidateB, secondMoves), contact, ranged, candidateA, candidateB);
        return Revalidate(move);
    }

    internal BattleStageMove Revalidate(BattleStageMove plan)
    {
        var first = LegalLanding(plan.First, plan.FirstCandidate);
        var second = LegalLanding(plan.Second, plan.SecondCandidate, plan.First.NpcId, first);
        if (first == plan.First.Landing && second == plan.Second.Landing) return plan;
        return plan with { First = plan.First with { Landing = first }, Second = plan.Second with { Landing = second } };
    }

    internal BattleStageMove Commit(BattleStageMove plan)
    {
        var move = Revalidate(plan);
        if (move.First.Moves) feet[move.First.NpcId] = move.First.Landing;
        if (move.Second.Moves) feet[move.Second.NpcId] = move.Second.Landing;
        RefreshCenterLine();
        return move;
    }

    internal static float CenterShift(float line)
    {
        float error = line - Center;
        return -MathF.Sign(error) * Math.Min(2, .25f * Math.Max(0, MathF.Abs(error) - 5));
    }

    private void RefreshCenterLine()
    {
        float first = float.NegativeInfinity, second = float.PositiveInfinity;
        foreach (int npcId in active)
        {
            float x = feet[npcId].X;
            if (left[npcId]) first = Math.Max(x, first);
            else second = Math.Min(x, second);
        }
        CenterLine = float.IsFinite(first) && float.IsFinite(second) ? (first + second) * .5f : null;
    }

    private Vector2 LegalLanding(BattleStageStep step, Vector2 candidate, int? other = null, Vector2 otherLanding = default)
    {
        if (!step.Moves) return step.Start;
        bool onLeft = left[step.NpcId];
        float low = !onLeft && CenterLine is float rightLine ? rightLine + LineClearance : MinX;
        float high = onLeft && CenterLine is float leftLine ? leftLine - LineClearance : MaxX;
        low = Math.Min(low, MaxX);
        high = Math.Max(high, MinX);
        float ownSide = onLeft ? -1 : 1;

        bool IsLegal(Vector2 point)
        {
            if ((point.X - step.Contact.X) * ownSide < -SpacingTolerance) return false;
            foreach (int npcId in active)
            {
                if (npcId == step.NpcId || left[npcId] != onLeft) continue;
                var offset = point - (npcId == other ? otherLanding : feet[npcId]);
                float x = offset.X / SameCampSpacingX;
                float y = offset.Y / SameCampSpacingY;
                if (x * x + y * y < 1 - SpacingTolerance) return false;
            }
            return true;
        }

        Vector2 Clip(Vector2 value) => new(Math.Clamp(value.X, low, high), Math.Clamp(value.Y, MinY, MaxY));
        Vector2 point = Clip(candidate);
        if (IsLegal(point)) return point;

        // 落点拥挤时在周围试探侧步，选离原候选最近的合法位置。
        Vector2 best = feet[step.NpcId];
        float bestDistance = Vector2.DistanceSquared(candidate, best);
        void Consider(Vector2 option)
        {
            option = Clip(option);
            float distance = Vector2.DistanceSquared(candidate, option);
            if (distance >= bestDistance || !IsLegal(option)) return;
            best = option;
            bestDistance = distance;
        }

        Consider(Vector2.Lerp(point, best, .5f));
        for (int radius = 1; radius <= 3; radius++)
        {
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                if (x != 0 || y != 0)
                    Consider(point + new Vector2(x * radius * 3.25f, y * radius * 5.75f));
        }
        return best;
    }

    private static bool StepsForward(string type) => type is "Zhan" or "Ci" or "Da" or "Shield" or "Block" or "Dodge";

    private static Vector2 WithinStage(Vector2 point) => new(Math.Clamp(point.X, MinX, MaxX), Math.Clamp(point.Y, MinY, MaxY));

    private static Vector2 Unit(Vector2 direction, Vector2 fallback) =>
        direction.LengthSquared() > .0001f ? Vector2.Normalize(direction) : fallback;
}
