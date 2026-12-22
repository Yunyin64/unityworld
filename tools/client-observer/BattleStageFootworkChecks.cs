using System.Numerics;
using UnityWorld.Game.Domain.Combat;

namespace Xianxia.Client.Battle;

/// <summary>用真实表现值验证五种步法、点差、落点边界和回正。</summary>
internal static class BattleStageFootworkChecks
{
    internal static void Run()
    {
        Movement();
        RetireDistance();
        RecalculateDivider();
        AvoidTeammates();
        DenseFormation();
        var duel = CompareCorrection(1);
        var teams = CompareCorrection(2);
        Console.WriteLine($"BATTLE_STAGE_FOOTWORK_OK scenes=5 seeds=100 actionsPerSeed=100 " +
            $"duelDrift={duel.Without:F2}/{duel.With:F2} teamDrift={teams.Without:F2}/{teams.With:F2} " +
            $"meleeMin={BattleStageFootwork.MinimumMeleeGap} frontlineMin={BattleStageFootwork.MinimumFrontlineGap} " +
            "dense=12v12 crossed=0 fixedMoved=0 occupied=0");
    }

    private static void Movement()
    {
        var stage = new BattleStageFootwork(73, Roster(1));
        var original = stage.Feet.ToDictionary();
        var facts = new[]
        {
            (Contest("Zhan", "Da"), true, true),
            (Contest("Zhan", "Dodge"), true, true),
            (Contest("SheJi", "Block"), false, true),
            (Direct("Ci"), true, false),
            (Direct("SheJi"), false, false)
        };
        foreach (var (fact, firstMoves, secondMoves) in facts)
        {
            var move = stage.Plan(fact)!;
            Check(move.First.Moves == firstMoves && move.Second.Moves == secondMoves, "实际类型决定谁能移动");
            if (!move.IsRanged)
            {
                CheckMeleeGap(move);
                if (fact.Damage != null)
                    Check(move.Contact == move.Second.Start, "近战直击的受击特效以站定目标为锚点");
            }
            foreach (var step in new[] { move.First, move.Second })
            {
                Check(step.Sample(0, .5f) == original[step.NpcId] && step.Sample(.5f, .5f) == step.Contact &&
                    step.Sample(1, .5f) == step.Landing, "可精确读取起脚、接触与落稳");
                if (step.Moves)
                    Check(Vector2.Distance(step.Start, step.Contact) > 1, "近战或接招者实际前进");
                else
                    for (int frame = 0; frame <= 60; frame++)
                        Check(step.Sample(frame / 60f, .5f) == original[step.NpcId], "站定者全程脚点固定");
            }
            Check(stage.Plan(fact) == move, "相同事实多次读取得到同一轨迹");
        }
        var first = stage.Commit(stage.Plan(Contest("Zhan", "Parry"))!);
        var second = stage.Plan(Contest("Zhan", "Parry", sequence: 2))!;
        Check(second.First.Start == first.First.Landing && second.Second.Start == first.Second.Landing,
            "下一次交手从上一次的两个落点起脚");
    }

    private static void RetireDistance()
    {
        var stage = new BattleStageFootwork(771, Roster(1));
        var tie = stage.Plan(Contest("Zhan", "Parry", pointsA: 5, pointsB: 5))!;
        var smallWin = stage.Plan(Contest("Zhan", "Parry", pointsA: 8, pointsB: 5))!;
        var largeWin = stage.Plan(Contest("Zhan", "Parry", pointsA: 12, pointsB: 3))!;
        float Retreat(BattleStageStep step) => Vector2.Distance(step.Contact, step.Landing);
        Check(tie.Contact == smallWin.Contact && tie.Contact == largeWin.Contact &&
            Retreat(tie.First) > Retreat(smallWin.First) && Retreat(smallWin.First) > Retreat(largeWin.First) &&
            Retreat(tie.Second) < Retreat(smallWin.Second) && Retreat(smallWin.Second) < Retreat(largeWin.Second),
            "点差只改变退距，胜方少退、负方多退");
        Check(Vector2.Dot(Vector2.Normalize(tie.First.Landing - tie.First.Contact),
            Vector2.Normalize(tie.Second.Landing - tie.Second.Contact)) < -.9f, "平局沿同一接触方向分开");
    }

    private static void RecalculateDivider()
    {
        var stage = new BattleStageFootwork(11, Roster(2));
        BattleStageMove Landing(int a, float ax, int b, float bx)
        {
            var startA = stage.Feet[a];
            var startB = stage.Feet[b];
            var pointA = new Vector2(ax, startA.Y);
            var pointB = new Vector2(bx, startB.Y);
            return new(new(a, startA, new(50, startA.Y), pointA, true),
                new(b, startB, new(50, startB.Y), pointB, true), new(50, 50), false, pointA, pointB);
        }

        stage.Commit(Landing(1, 41, 3, 65));
        Check(stage.CenterLine == 53, "用整个战场的两名前排求中点");
        var other = stage.Revalidate(Landing(2, 42, 4, 61));
        stage.Commit(Landing(1, 43, 3, 67));
        Check(stage.CenterLine == 55 && other.Second.Landing.X == 62, "第一对落稳立即重算至 55");
        var rechecked = stage.Commit(other);
        Check(rechecked.Second.Landing.X == 64 && stage.CenterLine == 53.5f, "另一对按新边界保持间距并再次重算");
        stage.SetActive([1, 2, 3]);
        Check(stage.CenterLine == 55, "败退前排退出分界计算");
        stage.SetActive([1, 2]);
        Check(stage.CenterLine == null, "空阵营时停止双边计算");
        Check(BattleStageFootwork.CenterShift(61) == -1.5f && BattleStageFootwork.CenterShift(52) == 0 &&
            BattleStageFootwork.CenterShift(19) == 2, "自由带及限幅以当前中线为输入");
    }

    private static void AvoidTeammates()
    {
        var stage = new BattleStageFootwork(17, Roster(2));
        var start = stage.Feet[1];
        var occupied = stage.Feet[2];
        var opponent = stage.Feet[3];
        // 故意让计划撞到同队脚点。验证可以斜让一步，而站定同伴保持位置。
        var move = stage.Commit(new(new(1, start, new(43, start.Y), occupied, true),
            new(3, opponent, opponent, opponent, false), opponent, false, occupied, opponent));
        Check(move.First.Landing != occupied && move.First.Landing != start && move.First.Landing.Y != occupied.Y &&
            stage.Feet[2] == occupied && stage.Feet[3] == opponent,
            "候选地已有人时移动者避让，固定脚点保持");
        CheckSpacing(stage, 2);
    }

    private static void DenseFormation()
    {
        const int partySize = 12;
        var stage = new BattleStageFootwork(17, Roster(partySize));
        CheckSpacing(stage, partySize);
        for (int sequence = 1; sequence <= 160; sequence++)
        {
            int first = 1 + (sequence * 7 % partySize);
            int second = 1 + partySize + (sequence * 5 % partySize);
            var fact = Contest("Zhan", "Parry", first, second, sequence: sequence);
            var move = stage.Commit(stage.Plan(fact)!);
            CheckMeleeGap(move);
            CheckSpacing(stage, partySize);
        }
    }

    private static (double Without, double With) CompareCorrection(int partySize)
    {
        double without = 0, with = 0;
        for (int seed = 1; seed <= 100; seed++)
        {
            var roster = Roster(partySize);
            var noCorrection = new BattleStageFootwork(seed, roster, false);
            var corrected = new BattleStageFootwork(seed, roster);
            uint selection = (uint)seed;
            int Next(int max)
            {
                selection = unchecked(selection * 1664525u + 1013904223u);
                return (int)((ulong)selection * (uint)max >> 32);
            }
            for (int sequence = 1; sequence <= 100; sequence++)
            {
                int a = 1 + Next(partySize);
                int b = 1 + partySize + Next(partySize);
                int first = Next(2) == 0 ? a : b;
                int second = first == a ? b : a;
                var fact = Next(5) switch
                {
                    0 => Contest("Zhan", "Da", first, second, 14, 5, sequence),
                    1 => Contest("Ci", "Dodge", first, second, 6, 8, sequence),
                    2 => Contest("SheJi", "Block", first, second, 6, 9, sequence),
                    3 => Direct("Da", first, second, sequence),
                    _ => Direct("SheJi", first, second, sequence)
                };
                Advance(noCorrection, fact);
                Advance(corrected, fact);
            }
            without += Math.Abs(noCorrection.CenterLine!.Value - 50);
            with += Math.Abs(corrected.CenterLine!.Value - 50);
        }
        Check(with < without, "同一随机样本开回正后的长期偏移更小");
        return (without / 100, with / 100);

        void Advance(BattleStageFootwork stage, CombatPresentationEvent fact)
        {
            var move = stage.Commit(stage.Plan(fact)!);
            Check((move.First.Moves || stage.Feet[move.First.NpcId] == move.First.Start) &&
                (move.Second.Moves || stage.Feet[move.Second.NpcId] == move.Second.Start), "落地提交保留站定角色");
            CheckMeleeGap(move);
            CheckSpacing(stage, partySize);
        }
    }

    private static void CheckMeleeGap(BattleStageMove move)
    {
        for (int sample = 0; sample <= 8; sample++)
        {
            float progress = sample / 8f;
            var first = move.First.Sample(progress, .5f);
            var second = move.Second.Sample(progress, .5f);
            Check(MathF.Abs(first.X - second.X) >= BattleStageFootwork.MinimumMeleeGap - .001f,
                "起脚、接触与收势全程保留身体距离");
        }
    }

    private static void CheckSpacing(BattleStageFootwork stage, int partySize)
    {
        var left = stage.Feet.Where(pair => pair.Key <= partySize).Select(pair => pair.Value).ToArray();
        var right = stage.Feet.Where(pair => pair.Key > partySize).Select(pair => pair.Value).ToArray();
        Check(right.Min(point => point.X) - left.Max(point => point.X) >= BattleStageFootwork.MinimumFrontlineGap - .001f,
            "两队最近的落脚点保留阵线最小间隔");
        foreach (var camp in new[] { left, right })
        {
            for (int first = 0; first < camp.Length; first++)
            for (int second = first + 1; second < camp.Length; second++)
            {
                var delta = camp[first] - camp[second];
                float x = delta.X / BattleStageFootwork.SameCampSpacingX;
                float y = delta.Y / BattleStageFootwork.SameCampSpacingY;
                Check(x * x + y * y >= .999f, "同侧落脚避开队友已有脚点");
            }
        }
        Check(stage.Feet.Values.All(point => point.X >= 4 && point.X <= 96 && point.Y >= 19 && point.Y <= 81),
            "全部脚点留在场内");
    }

    private static NpcSnapshot[] Roster(int partySize) => Enumerable.Range(1, partySize * 2).Select(id =>
        new NpcSnapshot(id, id.ToString(), id <= partySize ? "TeamA" : "TeamB", "Active",
            100, 0, 0, 0, null, null, null, new(1, 1, 1, 0, 0, 1, 0, 0, 0, [new(0, 0)], []) { ScanBatches = [new(BackpackScanMode.TopDown, 0, [new(0, 0)])] }, [], [], null)).ToArray();

    private static CombatPresentationEvent Contest(string a, string b, int first = 1, int second = 2,
        int pointsA = 5, int pointsB = 5, int sequence = 1) =>
        new(1, sequence, false, CombatPresentationKind.ContestResolved, first, null, 1, null, 1, null,
            Contest: new(new(first, Card, 1, a, "None", pointsA), new(second, Card, 2, b, "None", pointsB),
                pointsA == pointsB ? null : pointsA > pointsB ? first : second, Math.Abs(pointsA - pointsB)));

    private static CombatPresentationEvent Direct(string type, int source = 1, int target = 2, int sequence = 1) =>
        new(1, sequence, false, CombatPresentationKind.DamageResolved, target, null, 1, null, null, null,
            Damage: new(source, Card, target, 10, 5, 5, 0, type, "None"));

    private static readonly CombatPresentationCard Card = new(1, "card", "测试", 1, [], [], [], [], []);

    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException("BATTLE_STAGE_FOOTWORK_FAILED " + reason);
    }
}
