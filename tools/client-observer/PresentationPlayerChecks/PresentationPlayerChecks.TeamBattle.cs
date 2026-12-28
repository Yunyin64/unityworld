using System.Numerics;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Battle;

public static partial class PresentationPlayerChecks
{
    private static BattleSnapshot TeamSnapshot(int tick) => Snapshot(tick) with
    {
        CombatSeed = 12345,
        MainPlayerId = 11,
        CurrentTargetId = 20,
        ParticipantOrder = new[] { 10, 11, 20, 21 },
        Participants = new[]
        {
            Npc(10, 101) with { Team = "TeamA", Status = "Active" },
            Npc(11, 111) with { Team = "TeamA", Status = "Active" },
            Npc(20, 201) with { Team = "TeamB", Status = "Active" },
            Npc(21, 211) with { Team = "TeamB", Status = "Active" }
        }
    };

    private static StagePresentationEvent TeamContest(long sequence, int first, int second,
        string firstType = "Zhan", string secondType = "Parry") =>
        Fact(StagePresentationKind.ContestResolved, sequence, first) with
        {
            ContestId = sequence + 700,
            Contest = new(new(first, Card(first * 10 + 1), null, firstType, "Shui", 12),
                new(second, Card(second * 10 + 1), null, secondType, "Jin", 10), first, 2)
        };

    private static StagePresentationEvent TeamHit(long sequence, int source, int target, string type, long? contestId = null) =>
        Fact(StagePresentationKind.DamageResolved, sequence, target) with
        {
            ActionId = sequence + 900,
            ContestId = contestId,
            Damage = new(source, Card(source * 10 + 1), target, 100, 97, 3, 2, type, "Jin")
        };

    private static void TeamExchangesReserveOnlyTheirOwnActors(CheckContext checks)
    {
        var player = Start(TeamSnapshot(0));
        var ally = TeamContest(1, 10, 20, "Da");
        var playerContest = TeamContest(2, 11, 21);
        var next = TeamContest(3, 11, 20);
        var finished = new List<PresentationCue>();
        player.CueCompleted += finished.Add;
        player.Submit(Frame(TeamSnapshot(1), 0, new[] { ally, playerContest, next }));
        var active = player.ActiveCues.ToArray();
        checks.Check(active.Length == 2 && active[0].Start == active[1].Start,
            "two disjoint pairs begin together");
        checks.Check(!active[0].IsCloseUp && active[1].IsCloseUp && active[1].Exchange?.RightNpcId == 21 &&
            player.DisplaySnapshot.CurrentTargetId == 20,
            "only the real player pair earns the close-up and the lock-on target stays independent");
        checks.Drain(player);
        checks.Check(finished[2].Start >= finished[1].End && finished[2].Motion?.First.Start == finished[1].Motion?.First.Landing,
            "the next shared actor starts at the landing of their previous exchange");
        checks.Check(player.Footwork != null &&
            player.Footwork.Feet[11] == finished[2].Motion?.First.Landing,
            "the last committed landing survives the end of the shot");
    }

    private static void TeamFootworkSurvivesSkippedAndRepeatedPlayback(CheckContext checks)
    {
        var initial = TeamSnapshot(0);
        var frames = Enumerable.Range(1, 12).Select(i =>
        {
            var index = (i - 1) * 3 + (i > 9 ? 1 : 0);
            var state = initial with { Tick = i };
            if (i > 8) state = Change(state, 21, n => n with { Status = "Defeated" });
            var facts = new List<StagePresentationEvent>
            {
                TeamContest(index + 1, 10, 20, "Da") with { Tick = i },
                TeamContest(index + 2, 11, i <= 8 ? 21 : 20) with { Tick = i },
                TeamHit(index + 3, 20, 11, "SheJi") with { Tick = i }
            };
            if (i == 9) facts.Add(Defeat(index + 4, 21) with { Tick = i });
            return Frame(state, index, facts);
        }).ToArray();
        var slow = Start(initial);
        var replay = Start(initial);
        var disabled = Start(initial);
        var toggled = Start(initial);
        disabled.AnimationsEnabled = false;
        foreach (var frame in frames)
        {
            slow.Submit(frame);
            while (!slow.IsIdle) slow.Update(.031);
            replay.Submit(frame);
            disabled.Submit(frame);
            toggled.Submit(frame);
            if (frame.Tick == 5) toggled.AnimationsEnabled = false;
            if (frame.Tick == 6) toggled.AnimationsEnabled = true;
        }
        checks.Drain(replay);
        checks.Drain(toggled);
        var expected = slow.Footwork!.Feet.OrderBy(x => x.Key).ToArray();
        foreach (var result in new[] { replay, disabled, toggled })
            checks.Check(expected.SequenceEqual(result.Footwork!.Feet.OrderBy(x => x.Key)) &&
                result.Footwork.CenterLine == slow.Footwork.CenterLine,
                "final stage fits are deterministic across frame delivery, skips and toggles");
        checks.Check(slow.Footwork.Feet[10].X < slow.Footwork.Feet[20].X &&
            expected.All(p => p.Value != Vector2.Zero), "final feet stay inside their stage halves");
    }

    private static void TeamShotsKeepTheirActualDefenseAndDamage(CheckContext checks)
    {
        var player = Start(TeamSnapshot(0));
        var defense = TeamContest(1, 20, 11, "SheJi", "Block");
        var linkedDamage = TeamHit(2, 20, 11, "SheJi", defense.ContestId);
        var firstShot = TeamHit(3, 10, 21, "SheJi");
        var reverseShot = TeamHit(4, 21, 10, "SheJi");
        var started = new List<PresentationCue>();
        player.CueStarted += started.Add;
        player.Submit(Frame(TeamSnapshot(1), 0, new[] { defense, linkedDamage, firstShot, reverseShot }));
        var guardCue = player.ActiveCues.Single(c => c.IsCloseUp);
        checks.Check(guardCue.Event == defense && guardCue.Exchange?.ContestImpact == linkedDamage.Damage &&
            guardCue.Motion is { First.Moves: false, Second.Moves: true },
            "an intercepted shot is one real player contest with planted shooter and advancing defender");
        checks.Drain(player);
        checks.Check(started.Count(c => c.Exchange != null) == 3 &&
            started.Single(c => c.Event == linkedDamage).Exchange == null,
            "linked damage is not a duplicate shot");
        checks.Check(started.Where(c => c.Event == firstShot || c.Event == reverseShot).All(c =>
            !c.IsCloseUp && c.Motion is { First.Moves: false, Second.Moves: false }),
            "both opposing unpaired shots remain separate and keep feet planted");
    }

    private static void TeamDepartureWaitsForActualFinishingMotion(CheckContext checks)
    {
        var player = Start(TeamSnapshot(0));
        var battle = Change(TeamSnapshot(1), 21, n => n with { Status = "Defeated" });
        player.Submit(Frame(battle, 0, new[] { TeamHit(1, 11, 21, "Ci"), Defeat(2, 21) }));
        checks.Check(player.IsDeparturePending(21) && !player.IsDeparturePending(20) && !player.DisplaySnapshot.IsFinished &&
            player.ActiveCues.Any(cue => cue.IsCloseUp && cue.Event.Damage?.TargetNpcId == 21),
            "a player direct strike keeps the original close-up and actual finishing target");
        checks.Drain(player);
        checks.Check(!player.IsDeparturePending(21) && player.HasDeparted(21),
            "defeat leaves the queue after the actual exchange");
    }
}
