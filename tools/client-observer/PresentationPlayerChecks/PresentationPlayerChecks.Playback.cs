using UnityWorld.Game.Domain;

namespace Xianxia.Client.Battle;

public static partial class PresentationPlayerChecks
{
    private static void HitsCommitAtContact(CheckContext checks)
    {
        var start = Change(Snapshot(0), 20, n => n with { Hp = 10 });
        var end = Change(start with { Tick = 1 }, 20, n => n with { Hp = 3 });
        var first = TeamHit(1, 10, 20, "Zhan");
        var second = TeamHit(2, 10, 20, "Ci");
        var frame = Frame(end, 0, [
            first with { Damage = first.Damage! with { HpBefore = 10, HpAfter = 7, ShieldAbsorbed = 0 } },
            second with { Damage = second.Damage! with { HpBefore = 7, HpAfter = 3, HpDamage = 4, ShieldAbsorbed = 0 } }
        ]);
        foreach (bool jump in new[] { false, true })
        {
            var player = Start(start);
            int Hp() => player.DisplaySnapshot.Participants[1].Hp;
            BattleRecord Row(int row, long? sequence) =>
                new(row, 1, "event", "hit", $"记录 {row}", null, null, 20, null, new Dictionary<string, string>())
                    { PresentationSequence = sequence };
            BattleRecord[] records = [Row(1, 1), Row(2, 2), Row(3, null)];
            var values = new List<int>();
            player.CueApplied += _ => values.Add(Hp());
            player.Submit(frame);
            checks.Check(Hp() == 10 && player.Reveal(records).Count == 0, "已收齐整步也不能提前扣血或展示战报");
            if (!jump)
            {
                for (int i = 0; i < 150 && Hp() == 10; i++) player.Update(.01);
                checks.Check(Hp() == 7 && player.Reveal(records).SequenceEqual(records.Take(1)),
                    "第一击命中时只扣三点，展开战报也只看得到第一击");
                player.Update(0);
                player.Submit(frame);
                checks.Check(Hp() == 7 && values.Count == 1, "暂停与重复提交均保留第一击");
                for (int i = 0; i < 200 && !player.IsIdle; i++) player.Update(i < 10 ? .005 : .03);
            }
            checks.Drain(player);
            checks.Check(values.SequenceEqual([7, 3]), "单步、切速和跨时点均只提交一次");
            checks.Check(player.Reveal(records).SequenceEqual(records), "命中与未知关联的记录收尾后保持原序");
            checks.Same(end, player.DisplaySnapshot, "两次命中之后显示实际血量");
        }
    }

    // 初始化直接展示快照，空 Tick 立即提交扫描时钟。
    private static void InitialAndEmptyFramesDisplayImmediately(CheckContext checks)
    {
        var player = new BattlePresentationPlayer();
        var initial = Snapshot(0);
        var add = Fact(StagePresentationKind.CardAddedToBackpack, 1, 10, Card(101)) with
        { Tick = 0, IsInitialization = true, CardAdded = new(Array.Empty<PresentationManaCell>()) };
        player.Submit(Frame(initial, 0, new[] { add }, initialization: true));
        checks.Check(player.IsIdle && player.StartedCueCount == 0, "initial cards do not fly into backpack");
        checks.Same(initial, player.DisplaySnapshot, "initial snapshot direct display");
        var next = Snapshot(1);
        player.Submit(Frame(next, 1));
        checks.Check(player.IsIdle && player.DisplaySnapshot.Tick == 1, "empty Tick is delivered without animation");
        checks.Same(next, player.DisplaySnapshot, "empty Tick commits all ordinary state");
    }

    private static void ManaDrawShowsActualPayment(CheckContext checks)
    {
        var player = new BattlePresentationPlayer();
        var opening = Fact(StagePresentationKind.ManaDrawPaid, 1, 10) with
            { Tick = 0, IsInitialization = true, ManaDrawMp = 3 };
        var initial = Change(Snapshot(0), 10, n => n with { Mp = 27 });
        player.Submit(Frame(initial, 0, [opening], initialization: true));
        checks.Check(player.ActiveCues.Single().Event == opening, "开场即显示玩家补灵实扣");
        checks.Same(initial, player.DisplaySnapshot, "飘字不重复扣减蓝条");
        checks.Drain(player);

        // 对方本轮补两枚又回了两点，快照 MP 不变。
        var payment = Fact(StagePresentationKind.ManaDrawPaid, 2, 20) with { ManaDrawMp = 2 };
        var frame = Frame(initial with { Tick = 1 }, 1, [payment]);
        player.Submit(frame);
        player.Update(.25);
        player.Submit(frame);
        checks.Check(player.ActiveCues.Single().Event == payment && player.ActiveCues[0].Progress is > 0 and < 1,
            "同帧回蓝照常显示对方实扣，重复提交不重播");
        player.Cancel();
        checks.Check(player.ActiveCues.Count == 0, "跳过清除补灵飘字");
    }

    // 生成灵元的是法术，响应事件并执行获得修为的是主功法。两张卡共用发动编号。
    private static void CultivationFollowsGrantingCard(CheckContext checks)
    {
        var player = new BattlePresentationPlayer();
        var method = Card(101);
        var spell = Card(102);
        BattleSnapshot Board(int tick) => Change(Snapshot(tick), 10, n => n with
        {
            Cards = [BattlePresentationState.Copy(method, 101), BattlePresentationState.Copy(spell, 101)]
        });
        var gain = Fact(StagePresentationKind.CultivationGained, 1, 10, method) with { CultivationGain = 2 };
        var initial = gain with { Tick = 0, IsInitialization = true };
        player.Submit(Frame(Board(0), 0, [initial], initialization: true));
        checks.Check(player.ActiveCues.Single().Event == initial, "开场获得修为也显示在执行卡上");
        checks.Drain(player);

        var use = Fact(StagePresentationKind.CardUsed, 2, 10, spell) with
            { CardUsed = new(["Shui"], []), ActionId = 46 };
        var earned = gain with { Sequence = 3, ActionId = 46, EffectId = 47, CultivationGain = 6 };
        var frame = Frame(Board(1), 1, [use, earned]);
        player.Submit(frame);
        checks.Check(player.ActiveCues.Single().Event == use, "先播放生成灵元的卡发动");
        player.Update(.15);
        var text = player.ActiveCues.Single();
        checks.Check(text.Event.Card?.Id == method.Id && text.Event.CultivationGain == 6 && text.Progress is > 0 and < 1,
            "生成三枚后在主功法上只播放一次修为加六");
        float held = text.Progress;
        player.Submit(frame);
        player.Update(0);
        checks.Check(player.ActiveCues.Single().Progress == held, "重复提交与暂停不重播飘字");
        player.Cancel();
        checks.Check(player.IsIdle && player.ActiveCues.Count == 0, "跳过回放立即清空飘字");
    }

    // 同卡灵元逐个到达，全部到达后才播放使用动画。
    private static void SameCardAbsorptionPrecedesUse(CheckContext checks)
    {
        var player = Start();
        var callbacks = new List<string>();
        player.CueStarted += c => callbacks.Add("S" + c.Event.Sequence);
        player.CueCompleted += c => callbacks.Add("E" + c.Event.Sequence);
        var first = Mana(1, Card(101), 10, 3, Array.Empty<string>(), new[] { "Shui" });
        var second = Mana(2, Card(101), 10, 4, new[] { "Shui" }, new[] { "Shui", "Shui" });
        var used = Fact(StagePresentationKind.CardUsed, 3, 10, Card(101) with { UseCount = 1 }) with
        { CardUsed = new(new[] { "Shui", "Shui" }, Array.Empty<string>()) };
        var end = Change(Snapshot(1), 10, n => n with
        {
            Cards = n.Cards.Select(c => c.Id == 101 ? c with { UseCount = 1 } : c).ToArray(),
            Backpack = n.Backpack with { Mana = Array.Empty<ManaSnapshot>() }
        });
        player.Submit(Frame(end, 0, new[] { first, second, used }));
        checks.Check(Visible(player, 101).AssignedElements.Count == 0, "resource is not lit before arrival");
        checks.Check(player.DisplaySnapshot.Participants[0].Backpack.Mana.Any(m => m.X == 4), "later resource stays at source");
        checks.Check(player.ActiveCues.Count == 1, "same card resource arrivals serialize");
        player.Update(.181);
        checks.Check(Visible(player, 101).AssignedElements.Count == 1, "first arrival lights half of size two card");
        player.Update(.18);
        checks.Check(Visible(player, 101).AssignedElements.Count == 2, "full light remains during use flash");
        checks.Check(player.ActiveCues.Single().Event.Kind == StagePresentationKind.CardUsed, "use waits for both arrivals");
        checks.Drain(player);
        checks.Same(end, player.DisplaySnapshot, "use returns to final zero light state");
        checks.Check(string.Join(",", callbacks) == "S1,E1,S2,E2,S3,E3", "same Tick absorption and use preserve causal order");
    }

    // 不同卡牌并行播放，并共享相同的显示时间。
    private static void UnrelatedCardsAnimateInParallel(CheckContext checks)
    {
        var player = Start();
        player.Submit(Frame(Snapshot(1), 0, new[]
        {
            Mana(1, Card(101), 10, 3, Array.Empty<string>(), new[] { "Shui" }),
            Mana(2, Card(201), 20, 3, Array.Empty<string>(), new[] { "Shui" })
        }));
        checks.Check(player.ActiveCues.Count == 2, "unrelated cards animate in parallel");
        player.Update(.09);
        checks.Check(player.ActiveCues.All(c => Math.Abs(c.Progress - .5f) < .001), "parallel cards share display time");
        checks.Drain(player);
    }

    // 同 Tick 对撞使用历史双槽，新待发卡不会被旧对撞覆盖。
    private static void HistoricalCollisionPreservesReplacement(CheckContext checks)
    {
        var player = Start();
        var replacement = Card(102);
        var end = Change(Snapshot(1), 10, n => n with { Pending = Pending(replacement) });
        var facts = new[]
        {
            PendingFact(1, 10, Card(101), true), PendingFact(2, 20, Card(201), true),
            PendingFact(3, 10, Card(101), false), PendingFact(4, 20, Card(201), false),
            Contest(5), PendingFact(6, 10, replacement, true)
        };
        player.Submit(Frame(end, 0, facts));
        checks.Check(player.DisplaySnapshot.Participants[0].Pending?.CardId == 101 &&
              player.DisplaySnapshot.Participants[1].Pending?.CardId == 201,
            "same Tick removed slots reappear as actual historical collision pair");
        checks.Check(player.ActiveCues.Count == 2 && player.ActiveCues.All(c => c.Event.Pending?.Entered == true),
            "each card flies from its own backpack before the shared contest");
        player.Update(.1);
        checks.Check(player.DisplaySnapshot.Participants[0].Pending?.CardId == 101, "replacement does not overwrite unfinished collision");
        player.Update(BattlePresentationPlayer.PendingFlightSeconds - .1 + .001);
        checks.Check(player.ActiveCues.Single().Event.Kind == StagePresentationKind.ContestResolved,
            "the contest begins once the two actual entries have arrived");
        checks.Drain(player);
        checks.Same(end, player.DisplaySnapshot, "new pending card survives old collision completion");
    }

    // 平局保留真实对撞，直接命中不凭空生成对手槽。
    private static void DrawAndDirectHitUseActualParticipants(CheckContext checks)
    {
        var player = Start();
        player.Submit(Frame(Snapshot(1), 0, new[] { Contest(1) with
        { Contest = Contest(1).Contest! with { WinnerNpcId = null, Difference = 0 } } }));
        checks.Check(player.ActiveCues.Single().Event.Contest!.WinnerNpcId == null, "draw retains a two card collision");
        checks.Drain(player);
        var straight = Start();
        straight.Submit(Frame(Snapshot(1), 0, new[]
        { PendingFact(1, 10, Card(101), true), PendingFact(2, 10, Card(101), false) }));
        checks.Check(straight.ActiveCues.All(c => c.Event.Kind != StagePresentationKind.ContestResolved), "direct hit invents no collision");
        checks.Check(straight.DisplaySnapshot.Participants[1].Pending == null, "direct hit invents no opponent slot");
        checks.Drain(straight);
    }

    private static void DuelCameraDoesNotBlockIndependentDamage(CheckContext checks)
    {
        var player = Start();
        var direct = Damage(1) with { ActionId = 91, Damage = Damage(1).Damage! with { DamageType = "Zhan" } };
        var nextStrike = direct with { Sequence = 3, ActionId = 92 };
        // 两次改写同一个人的气血有先后关系。独立伤害落到另一个人。
        var background = Damage(2) with { NpcId = 10, ActionId = 91, EffectId = 200,
            Damage = Damage(2).Damage! with { SourceNpcId = null, TargetNpcId = 10 } };
        DuelExchange? previousExchange = null;
        player.CueStarted += cue => { if (cue.Event.Sequence == 3) previousExchange = cue.PreviousExchange; };
        player.Submit(Frame(Snapshot(1), 0, new[] { direct, background, nextStrike }));
        checks.Check(player.ActiveCues.Select(c => c.Event.Sequence).SequenceEqual(new long[] { 1, 2 }),
            "camera serializes direct strikes but leaves unrelated damage cues active");
        checks.Check(player.ActiveCues[0].ContinuesOnStage, "immediate next strike keeps actors on stage at the end of the shot");
        checks.Drain(player);
        checks.Check(player.CompletedCueCount == 3 && previousExchange?.Fact == direct,
            "next strike inherits the previous strike facts and all cues settle");
    }

    private static void CloseUpBySpeed(CheckContext checks)
    {
        var strike = Damage(1) with { ActionId = 91, Damage = Damage(1).Damage! with { DamageType = "Zhan" } };
        foreach (double speed in BattleObserverSession.PlaybackSpeeds)
        {
            var player = Start();
            player.Submit(Frame(Snapshot(1), 0, [strike]), speed);
            checks.Check(player.ActiveCues.Single().Exchange != null && player.HasPendingCloseUp == (speed <= 1),
                $"×{speed} 直击保留动作，只有慢放和常速等特写");
            checks.Drain(player);
            var contest = Contest(3) with { Tick = 2 };
            var pending = PendingFact(2, 10, Card(101), true) with { Tick = 2 };
            player.Submit(Frame(Snapshot(2), 1, [pending, contest]), speed);
            checks.Check(player.HasPendingCloseUp && !player.ActiveCues.Any(c => c.IsCloseUp),
                $"×{speed} 等待待发卡飞入时，对拼已阻止下一 Tick");
            checks.Drain(player);
            checks.Check(!player.HasPendingCloseUp, "全部特写结束后放行");
        }
    }

    private static void ContestDamageStartsAtContact(CheckContext checks)
    {
        var player = Start();
        player.Submit(Frame(Snapshot(1), 0, new[] { Contest(1), Damage(2) with { ContestId = 700 } }));
        var contest = player.ActiveCues.Single();
        checks.Check(contest.Exchange?.ContestInjuryTarget == Damage(2).Damage!.TargetNpcId,
            "contest keeps the injury target through the end of the shot even after damage text expires");
        double contact = contest.ContactTime;
        player.Update(contact - .001);
        checks.Check(player.ActiveCues.Count == 1, "contest damage is held until blade contact");
        player.Update(.002);
        checks.Check(player.ActiveCues.Count == 2 && player.ActiveCues.Any(c => c.Event.Damage != null),
            "linked damage begins during the contest shot");
        checks.Drain(player);
    }

    private static void ApproachHoldFreezesOnlyPresentationTime(CheckContext checks)
    {
        var player = Start();
        player.Submit(Frame(Snapshot(1), 0, new[] { Contest(1) }));
        var cue = player.ActiveCues.Single();
        double stopAt = cue.MotionDuration * cue.ApproachProgress;
        player.Update(stopAt + .012);
        checks.Check(player.IsHoldingApproach && Math.Abs(cue.Progress - cue.ApproachProgress) < .0001,
            "a frame crossing the stop starts the pause at the exact approach pose");
        player.Submit(Frame(Snapshot(2), 1));
        player.Update(.06);
        checks.Check(player.DisplaySnapshot.Tick == 2 && Math.Abs(cue.Progress - cue.ApproachProgress) < .0001,
            "new logical Tick arrives while presentation progress stays frozen");
        player.Update(.04);
        checks.Check(!player.IsHoldingApproach && cue.Progress > cue.ApproachProgress && cue.Progress < cue.ContactProgress,
            "the remaining display time resumes toward contact");
        player.Update(cue.ContactTime - stopAt - .112 + .022);
        checks.Check(player.IsHoldingImpact && Math.Abs(cue.Progress - cue.ImpactProgress) < .0001,
            "the reaction pose holds at the contact before recoil starts");
        player.Update(.095);
        checks.Check(!player.IsHoldingImpact && cue.Progress > cue.ImpactProgress,
            "the held reaction releases into separation");
        checks.Drain(player);
    }

    private static void ChainedDuelCanChangeTempo(CheckContext checks)
    {
        var player = Start();
        var basis = Contest(1).Contest!;
        var smash = Contest(1) with { Contest = basis with { Left = basis.Left with { ContestType = "Da" }, WinnerNpcId = basis.Left.NpcId } };
        var dodge = Contest(2) with { ContestId = 701,
            Contest = basis with { Right = basis.Right with { ContestType = "Dodge" }, WinnerNpcId = basis.Right.NpcId } };
        var counter = Damage(3) with { ActionId = 92, Damage = Damage(3).Damage! with { DamageType = "Ci" } };
        var shots = new List<PresentationCue>();
        player.CueStarted += cue => shots.Add(cue);
        player.Submit(Frame(Snapshot(1), 0, new[] { smash, dodge, counter }));
        checks.Drain(player);
        checks.Check(shots.Count == 3 && shots[0].ContinuesOnStage && shots[1].ContinuesOnStage && !shots[2].ContinuesOnStage,
            "only the final shot disengages, even across dissimilar techniques");
        checks.Check(shots[2].PreviousExchange == shots[1].Exchange &&
            shots[2].Motion?.First.Start == shots[1].Motion?.First.Landing,
            "counter begins at the actual previous landing");
        checks.Check(shots[0].Duration > shots[1].Duration / .66,
            "a winning heavy attack leaves more time to recover than a successful dodge");
    }

    // 大步长与小步长保持同样的回调顺序和结果，且不修改输入。
    private static void LargeDeltaMatchesSmallStepsWithoutMutatingInput(CheckContext checks)
    {
        var facts = new[]
        {
            Mana(1, Card(101), 10, 3, Array.Empty<string>(), new[] { "Shui" }),
            Mana(2, Card(201), 20, 3, Array.Empty<string>(), new[] { "Shui" }),
            Fact(StagePresentationKind.CardUsed, 3, 10, Card(101)) with
                { CardUsed = new(new[] { "Shui" }, Array.Empty<string>()) },
            Contest(4), Damage(5) with { ContestId = 700 },
            Fact(StagePresentationKind.CardApplied, 6, 10, Card(101)) with
                { ContestId = 700, Applied = new("Apply", false) }
        };
        var frame = Frame(Snapshot(1), 0, facts);
        var input = System.Text.Json.JsonSerializer.Serialize(frame, BattleJson.Options);
        (BattlePresentationPlayer Player, List<string> Trace) Create()
        {
            var p = Start(); var trace = new List<string>();
            p.CueStarted += c => trace.Add("S" + c.Event.Sequence);
            p.CueCompleted += c => trace.Add("E" + c.Event.Sequence);
            p.Submit(frame);
            p.Submit(Frame(Snapshot(2), 6, new[] { Damage(7) with { Tick = 2 } }));
            return (p, trace);
        }
        var small = Create(); var large = Create();
        for (var i = 0; i < 10000 && !small.Player.IsIdle; i++) small.Player.Update(.01);
        checks.Drain(large.Player);
        checks.Check(small.Player.IsIdle, "small delta playback converges");
        checks.Check(string.Join(",", small.Trace) == string.Join(",", large.Trace), "large delta preserves every start and completion boundary order");
        checks.Same(small.Player.DisplaySnapshot, large.Player.DisplaySnapshot, "large delta final state matches small delta");
        checks.Check(input == System.Text.Json.JsonSerializer.Serialize(frame, BattleJson.Options), "reducer never mutates submitted facts or snapshots");
    }

    // 跨 Tick 的名字、伤害、吸收和对撞可以重叠，不阻塞新扫描进度。
    private static void CrossTickAnimationsOverlapWithoutBlockingProgress(CheckContext checks)
    {
        var player = Start();
        var name = Fact(StagePresentationKind.CardApplied, 1, 10, Card(101)) with
            { ActionId = 55, EffectId = 77, Applied = new("Apply", false) };
        player.Submit(Frame(Snapshot(1), 0, new[] { name, Damage(2) with { Card = Card(101), ActionId = 55, EffectId = 77 } }));
        checks.Check(player.ActiveCues.Count == 2, "name and related damage appear together instead of serial full fades");
        player.Update(.05);
        var next = Change(Change(Snapshot(2), 10, n => n with
        {
            Mp = 9, Backpack = n.Backpack with { BatchIndex = 2, ScanProgress = 7, Mana = n.Backpack.Mana.Skip(1).ToArray() },
            Cards = n.Cards.Select(c => c with { UseCount = 1 }).ToArray()
        }), 20, n => n with
        {
            Hp = 80, Backpack = n.Backpack with { Mana = n.Backpack.Mana.Skip(1).ToArray() },
            Cards = n.Cards.Select(c => c with { AssignedElements = ["Shui"] }).ToArray()
        });
        player.Submit(Frame(next, 2, new[]
        {
            Mana(3, Card(101), 10, 3, Array.Empty<string>(), new[] { "Shui" }) with { Tick = 2 },
            Fact(StagePresentationKind.CardUsed, 4, 10, Card(101) with { UseCount = 1 }) with
                { Tick = 2, CardUsed = new(new[] { "Shui" }, Array.Empty<string>()) },
            Mana(5, Card(201), 20, 3, Array.Empty<string>(), new[] { "Shui" }) with { Tick = 2 },
            Value(6, 10, "Mp", 30, 9) with { Tick = 2 }
        }));
        checks.Check(player.ActiveCues.Count(c => c.Event.ManaAssigned != null) == 2 &&
              player.ActiveCues.Count(c => c.Event.Applied != null || c.Event.Damage != null) == 2,
            "next Tick both actors absorb while prior name and damage are still fading");
        checks.Check(player.DisplaySnapshot.Tick == 2 && player.DisplaySnapshot.Participants[0].Backpack.BatchIndex == 2 &&
              player.DisplaySnapshot.Participants[0].Backpack.ScanProgress == 7 && player.DisplaySnapshot.Participants[0].Mp == 9,
            "new Tick and scan progress are visible before old animations finish");
        player.Update(.19);
        checks.Check(player.ActiveCues.Any(c => c.Event.CardUsed != null) && player.ActiveCues.Any(c => c.Event.Applied != null),
            "same-card use begins without waiting for old name fade");
        var final = next with { Tick = 3 };
        player.Submit(Frame(final, 6, new[] { Contest(7) with { Tick = 3 } }));
        player.Update(.11);
        checks.Check(player.ActiveCues.Any(c => c.Event.Contest != null) && player.ActiveCues.Any(c => c.Event.Applied != null),
            "next Tick collision overlaps old name and damage tails");
        checks.Drain(player);
        checks.Same(final, player.DisplaySnapshot, "cross Tick overlapping actors settle latest snapshot");
    }
}
