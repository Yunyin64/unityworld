using UnityWorld.Core;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Battle;

public static partial class PresentationPlayerChecks
{
    // 接箭使用真实对拼事实，射手的旧斩不属于这一对。
    private static void ShotContestLeavesShootersPendingAlone(CheckContext checks)
    {
        var oldAttack = Pending(Card(301));
        var guard = Card(201);
        var initial = Change(Change(Snapshot(0), 10, n => n with { Pending = oldAttack }),
            20, n => n with { Pending = Pending(guard) });
        var final = Change(initial with { Tick = 1 }, 20, n => n with { Pending = null });
        var pair = Contest(2) with
        {
            Contest = new(new(10, Card(101), 90, "SheJi", "Huo", 5),
                new(20, guard, 92, "Parry", "None", 7), 20, 2)
        };
        var player = new BattlePresentationPlayer();
        player.Submit(Frame(initial, 0, initialization: true));
        player.Submit(Frame(final, 0, [PendingFact(1, 20, guard, false), pair]));
        checks.Check(player.DisplaySnapshot.Participants[0].Pending == oldAttack,
            "shot duel never replaces the attacker's pending slot");
        checks.Drain(player);
        checks.Same(final, player.DisplaySnapshot, "shot duel clears only the defending slot");
    }

    // 新增卡牌只保留一个显示身份，插入完成才释放依赖事件。
    private static void CardInsertionPrecedesDependentEvents(CheckContext checks)
    {
        var player = Start();
        var wound = Card(301) with { Name = "伤口", Keywords = new[] { "Wound" }, Cells = new[] { new PresentationCell(3, 0) } };
        var replaced = new PresentationManaCell(new(3, 0), "Shui");
        var cleared = Fact(StagePresentationKind.ManaRemoved, 1) with { ManaRemoved = replaced };
        var added = Fact(StagePresentationKind.CardAddedToBackpack, 2, 10, wound) with
        { CardAdded = new([replaced]), Changes = [new StageValueChange(10, "Sp", 2, 4)] };
        var mana = Mana(3, wound, 10, 4, Array.Empty<string>(), new[] { "Shui" });
        var final = Change(Snapshot(1), 10, n => n with
        { Sp = 4, Backpack = n.Backpack with { Mana = [] }, Cards = n.Cards.Append(BattlePresentationState.Copy(wound, 0) with { AssignedElements = new[] { "Shui" } }).ToArray() });
        player.Submit(Frame(final, 0, [cleared, added, mana]));
        checks.Check(!player.DisplaySnapshot.Participants[0].Cards.Any(c => c.Id == 301) &&
            player.DisplaySnapshot.Participants[0].Sp == 2, "飞行中尚未落格，不会多占 SP");
        checks.Check(player.ActiveCues.Single(c => c.Event.CardAdded != null).AddedCard?.Id == 301, "只有一张飞行中的新牌");
        player.Update(.401);
        checks.Check(player.DisplaySnapshot.Participants[0].Cards.Count(c => c.Id == 301) == 1 &&
            player.DisplaySnapshot.Participants[0].Sp == 4 && player.DisplaySnapshot.Participants[0].Backpack.Mana.Count == 0,
            "落格后只出现一张牌，占用实际 SP，被替代灵元和刚起飞的第二枚均已离格");
        checks.Check(player.ActiveCues.Single().Event.ManaAssigned != null, "subsequent new-card event waits for insertion animation");
        checks.Check(player.ActiveCues.All(c => c.Event.CardAdded == null), "insertion end releases static-card hiding");
        checks.Drain(player);
        checks.Same(final, player.DisplaySnapshot, "new card settles actual snapshot");
        var removed = Change(Snapshot(2), 10, n => n with { Backpack = n.Backpack with { Mana = [] } });
        player.Submit(Frame(removed, 3, [Fact(StagePresentationKind.CardRemovedFromBackpack, 4, 10, wound) with
            { Tick = 2, Changes = [new StageValueChange(10, "Sp", 4, 2)] }]));
        checks.Check(player.DisplaySnapshot.Participants[0].Cards.All(c => c.Id != 301), "later removal is retained after insertion callbacks");
        checks.Same(removed, player.DisplaySnapshot, "later card removal final consistency");
    }

    // 同 Tick 新增又移除时先展示真实插入，最终仍以移除为准。
    private static void SameTickRemovalWinsAfterInsertion(CheckContext checks)
    {
        var player = Start();
        var card = Card(302);
        var states = new List<bool>();
        player.CueApplied += _ => states.Add(player.DisplaySnapshot.Participants[0].Cards.Any(c => c.Id == 302));
        player.Submit(Frame(Snapshot(1), 0, [
            Fact(StagePresentationKind.CardAddedToBackpack, 1, 10, card) with { CardAdded = new([]) },
            Fact(StagePresentationKind.CardRemovedFromBackpack, 2, 10, card)
        ]));
        checks.Drain(player);
        checks.Check(states.SequenceEqual([true, false]), "同一步入包后立刻移除的两个时点均可观察");
        checks.Check(player.DisplaySnapshot.Participants[0].Cards.All(c => c.Id != 302), "same Tick removal wins after insertion settles");
        var failed = Start();
        failed.Submit(Frame(Snapshot(1), 0));
        checks.Check(failed.StartedCueCount == 0, "failed insertion with no success fact invents no animation");
    }

    // 同一帧先用后撤，上一帧与最终快照都不能代替事件发生时的摆放。
    private static void RotatedUseBeforeRemoval(CheckContext checks)
    {
        foreach (var angle in new[] { BackpackRotation.None, BackpackRotation.Clockwise180 })
        {
            var card = Card(101) with
            {
                Cells = [new(1, 1), new(2, 1)], Rotation = angle,
                Shape = angle == BackpackRotation.None ? [new(0, 0), new(1, 0)] : [new(1, 0), new(0, 0)]
            };
            var player = Start(Change(Snapshot(0), 10, n => n with
                { Cards = [BattlePresentationState.Copy(card, 0) with { AssignedElements = ["Shui", "Shui"] }] }));
            var use = Fact(StagePresentationKind.CardUsed, 1, 10, card with { UseCount = 1 }) with { CardUsed = new(["Shui", "Shui"], []) };
            var recall = Fact(StagePresentationKind.CardRecalledFromBackpack, 2, 10, card) with { Changes = [new StageValueChange(10, "Sp", 2, 0)] };
            var final = Change(Snapshot(1), 10, n => n with { Cards = [], Sp = 0 });
            player.Submit(Frame(final, 0, [use, recall]));
            var shown = Visible(player, card.Id);
            checks.Check(shown.Rotation == (int)angle && shown.Cells.SequenceEqual([new CellSnapshot(1, 1), new(2, 1)]) &&
                shown.Shape[0].X == card.Shape[0].X && shown.AssignedElements.Count == 2, "使用时按事件恢复旋转、形状和落点");
            checks.Drain(player);
            checks.Same(final, player.DisplaySnapshot, "同 Tick 召回或消失后不复活旧卡");
        }
    }

    private static void RecallFreesSpaceBeforeDeployment(CheckContext checks)
    {
        var player = Start();
        var deployed = Card(302) with { AmmoRemaining = 1, AmmoCapacity = 3 };
        var recall = Fact(StagePresentationKind.CardRecalledFromBackpack, 1, 10, Card(101)) with { Changes = [new StageValueChange(10, "Sp", 2, 0)] };
        var add = Fact(StagePresentationKind.CardAddedToBackpack, 2, 10, deployed) with
            { CardAdded = new([]), Changes = [new StageValueChange(10, "Sp", 0, 2)] };
        var final = Change(Snapshot(1), 10, npc => npc with
        {
            Cards = npc.Cards.Where(card => card.Id != 101)
                .Append(BattlePresentationState.Copy(deployed, npc.Backpack.MainCardId)).ToArray()
        });
        player.Submit(Frame(final, 0, [recall, add]));
        var during = player.DisplaySnapshot.Participants.Single(npc => npc.Id == 10);
        checks.Check(during.Cards.All(card => card.Id != 101 && card.Id != 302) &&
            during.Sp == final.Participants.Single(npc => npc.Id == 10).Sp - deployed.Size,
            "recall releases actual SP and cells before deployment appears");
        checks.Drain(player);
        checks.Same(final, player.DisplaySnapshot, "deployment settles final snapshot and retained ammo");
    }

    // 伤害等待父动作时，独立属性立即更新，血量等到命中。
    private static void OrdinaryStateUpdatesWhileDamageWaits(CheckContext checks)
    {
        var player = Start();
        var final = Change(Change(Snapshot(1), 10, n => n with { Mp = 7, Sp = 12, HpMax = 444,
            Cards = [n.Cards[0] with { AssignedElements = ["Shui"] }], Backpack = n.Backpack with { Mana = n.Backpack.Mana.Skip(1).ToArray() } }),
            20, n => n with { Hp = 80, Mp = 11, SpMax = 17 });
        var resource = Mana(1, Card(101), 10, 3, Array.Empty<string>(), new[] { "Shui" }) with { ActionId = 90 };
        var damage = Damage(2) with { ParentActionId = 90 };
        player.Submit(Frame(final, 0, [resource, damage, Value(3, 10, "Mp", 30, 7), Value(4, 10, "Sp", 2, 12),
            Value(5, 10, "HpMax", 100, 444), Value(6, 20, "Mp", 30, 11), Value(7, 20, "SpMax", 25, 17)]));
        var left = player.DisplaySnapshot.Participants[0]; var right = player.DisplaySnapshot.Participants[1];
        checks.Check(left.Mp == 7 && left.Sp == 12 && left.HpMax == 444 && right.Mp == 11 && right.SpMax == 17,
            "ordinary values untouched by events update immediately");
        checks.Check(right.Hp == 100, "父动作尚未完成，气血不能提前扣除");
        checks.Check(player.ActiveCues.Single().Event.Kind == StagePresentationKind.ManaAssigned, "damage waits for parent action");
        checks.Drain(player);
        checks.Same(final, player.DisplaySnapshot, "mixed ordinary and animated state final correctness");
    }

    // 被动效果紧随真实入场，等待落格但不等待生成者的飘字消失。
    private static void PassiveEffectWaitsForItsCardInsertion(CheckContext checks)
    {
        var player = Start();
        var newCard = Card(303) with { Name = "狼牙", Keywords = new[] { "Passive" } };
        var producer = Fact(StagePresentationKind.CardApplied, 1, 10, Card(101)) with
            { ActionId = 55, EffectId = 77, Applied = new("Apply", false) };
        var passive = Fact(StagePresentationKind.CardApplied, 3, 10, newCard) with
            { ParentActionId = 55, EffectId = 88, Applied = new("Apply", true) };
        var addition = Fact(StagePresentationKind.CardAddedToBackpack, 2, 10, newCard) with
            { ActionId = 55, EffectId = 77, CardAdded = new(Array.Empty<PresentationManaCell>()) };
        var final = Change(Snapshot(1), 10, n => n with
            { Cards = n.Cards.Append(BattlePresentationState.Copy(newCard, 0)).ToArray() });
        var events = new[] { producer, addition, passive };
        var callbacks = new List<string>();
        player.CueStarted += c => callbacks.Add("S" + c.Event.Sequence);
        player.CueCompleted += c => callbacks.Add("E" + c.Event.Sequence);
        player.Submit(Frame(final, 0, events));
        checks.Check(callbacks.SequenceEqual(new[] { "S1", "S2" }), "new insertion overlaps the existing generator name fade");
        checks.Drain(player);
        checks.Check(callbacks.SequenceEqual(new[] { "S1", "S2", "E2", "S3", "E1", "E3" }),
            "new passive card insertion completes before its Start effect is displayed");
        checks.Check(events.Select(e => e.Sequence).SequenceEqual(new long[] { 1, 2, 3 }), "playback plan never reorders authoritative facts");
        checks.Check(player.CompletedCueCount == 3, "shared creator Action and Effect locks do not form a cycle");
        checks.Same(final, player.DisplaySnapshot, "add-before-passive fact sequence settles complete snapshot");
    }

    // 同卡跨 Tick 保持点亮与使用顺序，旧到达不能回退全局 Tick。
    private static void CrossTickCardChainPreservesLatestTick(CheckContext checks)
    {
        var player = Start();
        var one = Change(Snapshot(1), 10, n => n with
            { Cards = n.Cards.Select(c => c with { AssignedElements = new[] { "Shui" } }).ToArray() });
        player.Submit(Frame(one, 0, new[] { Mana(1, Card(101), 10, 3, Array.Empty<string>(), new[] { "Shui" }) }));
        player.Update(.05);
        var two = Change(Snapshot(2), 10, n => n with { Backpack = n.Backpack with { Mana = [] }, Cards = n.Cards.Select(c => c with { UseCount = 1 }).ToArray() });
        player.Submit(Frame(two, 1, new[]
        {
            Mana(2, Card(101), 10, 4, new[] { "Shui" }, new[] { "Shui", "Shui" }) with { Tick = 2 },
            Fact(StagePresentationKind.CardUsed, 3, 10, Card(101) with { UseCount = 1 }) with
                { Tick = 2, CardUsed = new(new[] { "Shui", "Shui" }, Array.Empty<string>()) }
        }));
        checks.Check(player.DisplaySnapshot.Tick == 2 && player.ActiveCues.Count == 1, "only same-card transition waits across Ticks");
        player.Update(.131);
        checks.Check(Visible(player, 101).AssignedElements.Count == 1 && player.DisplaySnapshot.Tick == 2,
            "old Tick arrival updates only local light and never rolls global Tick back");
        player.Update(.18);
        checks.Check(Visible(player, 101).AssignedElements.Count == 2 && player.ActiveCues.Single().Event.CardUsed != null,
            "cross Tick full light is preserved until use flash completes");
        checks.Drain(player);
        checks.Same(two, player.DisplaySnapshot, "local cross Tick chain finishes at newest authoritative card state");
    }

    // 同角色多组文字可并行，旧文字完成不能回写旧血量。
    private static void ConcurrentHeadTextPreservesLatestHp(CheckContext checks)
    {
        var player = Start();
        StagePresentationEvent Name(long sequence, int tick) => Fact(StagePresentationKind.CardApplied, sequence, 20, Card(201)) with
            { Tick = tick, ActionId = 22, EffectId = sequence, Applied = new("Apply", false) };
        var first = Change(Snapshot(1), 20, n => n with { Hp = 80 });
        player.Submit(Frame(first, 0, new[] { Name(1, 1), Damage(2) with { Card = Card(201), ActionId = 22 } }));
        player.Update(.2);
        var second = Change(Snapshot(2), 20, n => n with { Hp = 60 });
        player.Submit(Frame(second, 2, new[]
        {
            Name(3, 2), Damage(4) with { Tick = 2, Card = Card(201), ActionId = 22,
                Damage = Damage(4).Damage! with { HpBefore = 80, HpAfter = 60 } }
        }));
        checks.Check(player.ActiveCues.Count(c => c.Event.Applied != null) == 2 && player.ActiveCues.Count(c => c.Event.Damage != null) == 2,
            "same actor can display two names and two damage numbers concurrently");
        checks.Check(player.DisplaySnapshot.Participants[1].Hp == 60, "concurrent damage uses latest HP immediately");
        player.Update(.61);
        checks.Check(player.DisplaySnapshot.Tick == 2 && player.DisplaySnapshot.Participants[1].Hp == 60 && player.ActiveCues.Count == 2,
            "old text completion cannot restore old HP or finish new texts");
        checks.Drain(player);
        checks.Same(second, player.DisplaySnapshot, "concurrent head text final state is latest");
    }

    // 下一 Tick 的新卡、护盾、治疗和待发槽不被旧文字完成覆盖。
    private static void OldHeadTextCannotOverwriteNewSnapshot(CheckContext checks)
    {
        var player = Start();
        player.Submit(Frame(Snapshot(1), 0, new[] { Damage(1), Fact(StagePresentationKind.CardApplied, 2, 10, Card(101)) with
            { Applied = new("Apply", false) } }));
        player.Update(.1);
        var card = Card(102) with { Name = "最新卡面", AssignedElements = ["Shui", "Shui"] };
        var latest = Change(Change(Snapshot(2), 20, n => n with { Hp = 95, Shield = 12 }), 10, n => n with
        {
            Pending = Pending(card),
            Cards = [BattlePresentationState.Copy(card, 0)]
        });
        player.Submit(Frame(latest, 2, [
            Value(3, 20, "Hp", 80, 95) with { Tick = 2 },
            Value(4, 20, "Shield", 0, 12) with { Tick = 2 },
            Fact(StagePresentationKind.CardRemovedFromBackpack, 5, 10, Card(101)) with { Tick = 2 },
            Fact(StagePresentationKind.CardAddedToBackpack, 6, 10, card) with { Tick = 2, CardAdded = new([]) },
            PendingFact(7, 10, card, true) with { Tick = 2 }
        ]));
        player.Update(.41);
        checks.Check(player.ActiveCues.Any(c => c.Event.Tick == 1), "第一步文字仍在场");
        checks.Same(latest, player.DisplaySnapshot, "第二步落格和待发不受旧文字影响");
        checks.Drain(player);
        checks.Same(latest, player.DisplaySnapshot, "late old text cannot overwrite newer cards shield healing or slots");
    }

    // 跨 Tick 对撞保留占用槽，结束后交给新待发卡而不误清空。
    private static void OldCollisionReleasesSlotToReplacement(CheckContext checks)
    {
        var player = Start();
        player.Submit(Frame(Snapshot(1), 0, new[] { Contest(1) }));
        double duration = player.ActiveCues.Single().Duration;
        player.Update(.1);
        var next = Change(Snapshot(2), 10, n => n with { Pending = Pending(Card(102)) });
        player.Submit(Frame(next, 1, new[] { PendingFact(2, 10, Card(102), true) with { Tick = 2 } }));
        checks.Check(player.DisplaySnapshot.Tick == 2 && player.DisplaySnapshot.Participants[0].Pending == null &&
            player.ActiveCues.Single().Event.Contest?.Left.Card.Id == 101,
            "历史对拼保留真实交手牌，不能重新写入已取出的待发槽");
        player.Update(duration - .1 + .001);
        checks.Check(player.DisplaySnapshot.Participants[0].Pending?.CardId == 102 &&
            player.ActiveCues.Single().Event.Pending?.Entered == true,
            "old collision completion releases the newer pending card's flight");
        checks.Drain(player);
        checks.Same(next, player.DisplaySnapshot, "cross Tick collision cannot clear the replacement card");
    }

    // 新 Tick 已移除卡牌时，迟到的插入动画不能让它复活。
    private static void OldInsertionCannotResurrectRemovedCard(CheckContext checks)
    {
        var player = Start();
        var newCard = Card(304);
        var added = Change(Snapshot(1), 10, n => n with { Cards = n.Cards.Append(BattlePresentationState.Copy(newCard, 0)).ToArray() });
        player.Submit(Frame(added, 0, new[] { Fact(StagePresentationKind.CardAddedToBackpack, 1, 10, newCard) with
            { CardAdded = new(Array.Empty<PresentationManaCell>()) } }));
        player.Update(.1);
        player.Submit(Frame(Snapshot(2), 1, [Fact(StagePresentationKind.CardRemovedFromBackpack, 2, 10, newCard) with { Tick = 2 }]));
        checks.Check(player.DisplaySnapshot.Tick == 2 && player.ActiveCues.Any(c => c.Event.CardAdded != null),
            "late insertion may finish locally after newer removal without holding the Tick");
        checks.Drain(player);
        checks.Check(player.DisplaySnapshot.Participants[0].Cards.All(c => c.Id != 304), "old insertion completion never resurrects removed card");
        checks.Same(Snapshot(2), player.DisplaySnapshot, "cross Tick card removal final consistency");
    }

    private static void ResourceLanding(CheckContext checks)
    {
        foreach (bool dust in new[] { false, true })
        {
            var player = Start();
            var final = Change(Snapshot(1), 10, n => n with
            {
                Backpack = n.Backpack with { Mana = [new(4, 0, "Shui")], ManaDust = dust ? [new(3, 0)] : [] },
                Cards = [n.Cards[0] with { AssignedElements = ["Shui", "Shui"], Phase = "Fulling" }]
            });
            var direct = Fact(StagePresentationKind.StateChanged, 1) with
            {
                Changes = [new StageCardChange<IReadOnlyList<string>>(10, 101, "AssignedElements", [], ["Shui"])]
            };
            var fromCell = Fact(StagePresentationKind.ManaAssigned, 2, 10, Card(101)) with
                { ManaAssigned = new(new(3, 0), "Shui", ["Shui"], ["Shui", "Shui"], dust) };
            var full = Fact(StagePresentationKind.StateChanged, 3) with
            {
                Changes = [new StageCardChange<StageCardPhase>(10, 101, "Phase", StageCardPhase.Waiting, StageCardPhase.Fulling)]
            };
            player.Submit(Frame(final, 0, [direct, fromCell, full]));
            var pack = player.DisplaySnapshot.Participants[0].Backpack;
            checks.Check(pack.Mana.Count == 1 && pack.ManaDust.Count == (dust ? 1 : 0) &&
                Visible(player, 101) is { Phase: "Waiting", AssignedElements.Count: 1 } &&
                player.ActiveCues.Single().Event.Sequence == 2, "直接充入不飞行，有源灵元先离格，落地前不能满亮");
            checks.Drain(player);
            checks.Same(final, player.DisplaySnapshot, "落地后保留真实软尘并点亮一次");
        }
    }

    private static void IndependentBuffInstances(CheckContext checks)
    {
        var first = new StageBuffValue(1, "same", "Ci_Changed", "刺", "{Stacks}", 3, -1, -1, 1, "StackBased");
        var second = first with { ObservationId = 2, RemainingRounds = 2 };
        var reduced = first with { Stacks = 2 };
        var shown = new List<int?>();
        var player = Start();
        player.CueApplied += _ => shown.Add(player.DisplaySnapshot.Participants[0].Buffs
            .SingleOrDefault(b => b.ObservationId == 1)?.Stacks);
        StagePresentationEvent Buff(long sequence, StageBuffValue? before, StageBuffValue? after) =>
            Fact(StagePresentationKind.StateChanged, sequence) with { Changes = [new StageBuffChange(10, before, after)] };
        var final = Change(Snapshot(1), 10, n => n with { Buffs = [BattleSnapshotProjector.CopyBuff(second)] });
        player.Submit(Frame(final, 0, [Buff(1, null, first), Buff(2, null, second),
            Buff(3, first, reduced), Buff(4, reduced, null)]));
        checks.Check(shown.SequenceEqual(new int?[] { 3, 3, 2, null }), "同名状态按实例从三层到两层再消失");
        checks.Same(final, player.DisplaySnapshot, "另一轮到期的同名状态保留");

        var seal = first with
        {
            Name = "镇元印", Desc = "", SourceCardId = 101,
            Aura = new(true, new("Self", "MP"), [new("ManaDrawCost", "灵元抽取数", ModifierType.Flat, -1)],
                [new("Tu_Changed", "土系强化", 1)])
        };
        checks.Check(BattleSnapshotProjector.CopyBuff(seal).Desc ==
            "法宝激活且自身 MP 低于一半时，持续获得 1 点土系强化，基础灵元抽取数 -1",
            "回放从光环快照还原条件和两项效果，无需加载原世界");
    }

    // 旧灵元飞行动画不能移除或覆盖新 Tick 在同格生成的资源。
    private static void OldManaFlightPreservesReusedCell(CheckContext checks)
    {
        var initial = Change(Snapshot(0), 10, n => n with
            { Cards = n.Cards.Select(c => c with { AssignedElements = new[] { "Shui", "Shui" } }).ToArray(),
              Backpack = n.Backpack with { Mana = [new(3, 0, "Shui")] } });
        var player = Start(initial);
        var first = Change(Snapshot(1), 10, n => n with
        {
            Cards = n.Cards.Select(c => c with { UseCount = 1, AssignedElements = new[] { "Shui" } }).ToArray(),
            Backpack = n.Backpack with { Mana = Array.Empty<ManaSnapshot>() }
        });
        player.Submit(Frame(first, 0, new[]
        {
            Fact(StagePresentationKind.CardUsed, 1, 10, Card(101) with { UseCount = 1 }) with
                { CardUsed = new(new[] { "Shui", "Shui" }, Array.Empty<string>()) },
            Mana(2, Card(101), 10, 3, Array.Empty<string>(), new[] { "Shui" })
        }));
        player.Update(.05);
        var latest = Change(first with { Tick = 2 }, 10, n => n with
            { Backpack = n.Backpack with { Mana = new[] { new ManaSnapshot(3, 0, "Huo") } } });
        player.Submit(Frame(latest, 2, [Fact(StagePresentationKind.StateChanged, 3) with
            { Tick = 2, Changes = [new StageCellChange(10, new(3, 0), "Huo")] }]));
        checks.Check(player.DisplaySnapshot.Participants[0].Backpack.Mana.Single().Element == "Shui",
            "旧灵元尚未起飞时，同格的下一笔写入保持等待");
        player.Update(.06);
        checks.Check(player.ActiveCues.Single().Event.ManaAssigned != null &&
              player.DisplaySnapshot.Participants[0].Backpack.Mana.Single().Element == "Huo",
            "old flight start cannot remove a new resource that reused the same cell");
        checks.Check(Visible(player, 101).AssignedElements.Count == 0, "old use only resets its local chain before new resource arrival");
        checks.Drain(player);
        checks.Same(latest, player.DisplaySnapshot, "old flight completion preserves newer resource cell and latest card charge");
    }
}
