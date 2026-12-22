using UnityWorld.Core;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.Data;

namespace UnityWorld.Tests
{
    /// <summary>验证部署落位、主动召回和召回后的再次部署。</summary>
    public static partial class BackpackCombatTests
    {
        private static void DeploymentLanding()
        {
            var npc = Npc(8, 3);
            var source = Place(npc, "bp_focus", 5, 1);
            Place(npc, "bp_focus", 4, 1);
            Place(npc, "bp_focus", 6, 1);
            var pair = npc.GainCard("bp_soul_reserve_pair");
            var right = npc.GainCard("bp_focus");
            var random = npc.GainCard("bp_focus");
            foreach (var candidate in new[] { pair, right, random }) npc.AssignToReserve(candidate.Id);

            var scene = Scene(npc, Npc());
            try
            {
                To(scene, 2 * scene.TicksPerRow);
                var fighter = scene.GetCombatants()[npc.Id];
                var sourceCard = Card(scene, npc, source);
                var leftCard = fighter.GetReserve().Single(card => card.Id == pair.Id);
                var rightCard = fighter.GetReserve().Single(card => card.Id == right.Id);
                var randomCard = fighter.GetReserve().Single(card => card.Id == random.Id);
                Check(!fighter.TryDeploy(leftCard, CombatCardSlideType.Left, null) && fighter.GetReserve().Contains(leftCard),
                    "定向部署没有来源占格时保留候补");
                Check(fighter.TryDeploy(leftCard, CombatCardSlideType.Left, sourceCard) &&
                    fighter.Backpack.GetCardCells(pair.Id).SequenceEqual([new BackpackCell(2, 1), new(3, 1)]),
                    "向左跳过相邻的挡牌，在同一行找最近的两格");
                Check(!fighter.Backpack.IsCardCompleteAt(pair.Id, new(3, 1)),
                    "部署到扫过的行，本轮不补算卡牌末格");
                Check(fighter.TryDeploy(rightCard, CombatCardSlideType.Right, sourceCard) &&
                    fighter.Backpack.GetCardPosition(right.Id) == new BackpackPosition(8, 2),
                    "向右跳过挡牌，落到来源右侧同一行");
                var legal = fighter.Backpack.FindPlacementAnchors(randomCard.BaseData.Shape, CombatCardSlideType.Random, []);
                Check(legal.Count == fighter.Backpack.Capacity - fighter.GetSp() &&
                    fighter.TryDeploy(randomCard, CombatCardSlideType.Random, null) &&
                    fighter.Backpack.GetCardPosition(random.Id) is { } position && legal.Contains(position),
                    "随机部署在整包的合法位置取一个，部署后有本场坐标");
            }
            finally { scene.Cleanup(); }

            npc = Npc();
            source = Place(npc, "bp_focus", 2, 4);
            Place(npc, "bp_focus", 2, 3);
            var rotated = BackpackModelTests.Place(npc, "bp_soul_reserve_pair", 4, 0, BackpackRotation.Clockwise60);
            var single = npc.GainCard("bp_focus");
            npc.AssignToReserve(single.Id);
            scene = Scene(npc, Npc());
            try
            {
                var fighter = scene.GetCombatants()[npc.Id];
                var origin = Card(scene, npc, source);
                var candidate = fighter.GetReserve().Single();
                Check(!fighter.TryDeploy(candidate, CombatCardSlideType.Up, origin) &&
                    !fighter.TryDeploy(candidate, CombatCardSlideType.UpRight, null) &&
                    fighter.TryDeploy(candidate, CombatCardSlideType.UpRight, origin) &&
                    fighter.Backpack.CardAt(new(3, 2)) == single.Id, "右上首格被挡，沿同一条斜线找到第二格");
                var spell = Card(scene, npc, rotated);
                Check(fighter.TryRecall(spell) && fighter.Backpack.GetCardRotation(spell.Id) == null &&
                    fighter.TryDeploy(spell, CombatCardSlideType.Left, origin) &&
                    fighter.Backpack.GetCardCells(spell.Id).SequenceEqual([new(0, 4), new(1, 4)]) &&
                    fighter.Backpack.GetCardRotation(spell.Id) == BackpackRotation.None &&
                    npc.GetBackpackSnapshot().GetRotation(spell.Id) == BackpackRotation.Clockwise60,
                    "召回清理战中朝向，再部署按初始横形，战前朝向不变");
            }
            finally { scene.Cleanup(); }
        }

        private static void RecallCards()
        {
            var npc = Npc();
            var sword = Place(npc, "card_fabao_jian", 1, 1);
            var spell = Place(npc, "bp_soul_reserve_pair", 2, 2);
            var scene = Scene(npc, Npc());
            scene.EnablePresentationRecording(true);
            var fighter = scene.GetCombatants()[npc.Id];
            var blade = Card(scene, npc, sword);
            var cast = Card(scene, npc, spell);
            var departures = new List<string>();
            var listener = new DelegateEventListener((_, _, args) =>
            {
                if (args is APIContext ctx && ReferenceEquals(ctx.SourceCard, blade))
                    departures.Add(ctx.GetStringValue("RemovalReason"));
            });
            EventMgr.Instance.RegisterEvent("recall-card-leave", "OnCardLeave", ScopeKey.Global, listener);
            try
            {
                Check(!fighter.TryRecall(fighter.GetField().Single(card => card.IsMainCard())), "主功法不能召回");
                var dust = new BackpackCell(5, 1);
                var otherMana = new BackpackCell(0, 4);
                fighter.Backpack.PlaceMana(dust, ElementType.Dust);
                fighter.Backpack.PlaceMana(otherMana, ElementType.Jin);
                Check(fighter.SlideCombatCard(blade, CombatCardSlideType.Right) && fighter.Backpack.CardAt(dust) == sword.Id,
                    "把法宝滑到仍带尘的格上");
                blade.SetPhase(CombatCardPhase.Active);
                int sp = fighter.GetSp();
                Check(fighter.TryRecall(blade) && !fighter.TryRecall(blade) &&
                    blade.CheckPhase(CombatCardPhase.Waiting) && fighter.GetReserve().Contains(blade) &&
                    fighter.GetSp() == sp - 2 && fighter.Backpack.GetCardPosition(sword.Id) == null &&
                    !fighter.Backpack.Mana.ContainsKey(dust) && fighter.Backpack.Mana.ContainsKey(otherMana) &&
                    departures.SequenceEqual(["Recall"]), "召回仅提交一次，法宝失活，腾格和清尘只作用于原占格");
                var recalls = scene.ReadPresentationEvents()
                    .Where(fact => fact.Kind == CombatPresentationKind.CardRecalledFromBackpack).ToArray();
                Check(recalls.Length == 1 && recalls[0].Card is { } recalled &&
                    recalled.Id == sword.Id && recalled.Size == 2 &&
                    recalled.Cells.SequenceEqual([new PresentationCell(4, 1), new(5, 1)]),
                    "只记录成功的召回，回放保留收走前的两个占格");

                cast.ConsumeAmount(2);
                Check(cast.TryChargeMana(ElementType.Jin) && cast.Freeze(), "给目标法术布置蓄灵和冻结");
                cast.Root();
                Check(cast.IsRooted, "给目标法术布置定身");
                fighter.AddContestData(new ContestData { SourceCard = cast });
                Check(!fighter.TryRecall(cast) && cast.LitCount == 1 && cast.IsFrozen && cast.IsRooted,
                    "召回失败时保留蓄灵、冻结和定身");
                fighter.TakePending();
                Check(fighter.TryRecall(cast) && cast.CurrentAmount == 1 && cast.LitCount == 0 && !cast.IsFrozen && !cast.IsRooted,
                    "召回清蓄灵、冻结和定身，保留剩余一发");
            }
            finally
            {
                EventMgr.Instance.RemoveEvent("OnCardLeave", ScopeKey.Global, listener);
                scene.Cleanup();
            }
        }

        private static void RecallThenDeploy(bool canFit)
        {
            var npc = Npc(8, 3);
            var outgoing = Place(npc, canFit ? "card_fabao_jian" : "bp_focus", 2, 1);
            var source = Place(npc, "bp_focus", 4, 1);
            Place(npc, "bp_focus", 0, 1);
            Place(npc, "bp_focus", 1, 1);
            if (!canFit) Place(npc, "bp_focus", 3, 1);
            var incoming = npc.GainCard("bp_soul_reserve_pair");
            npc.AssignToReserve(incoming.Id);

            var scene = Scene(npc, Npc());
            try
            {
                scene.EnablePresentationRecording(true);
                var fighter = scene.GetCombatants()[npc.Id];
                var recalled = Card(scene, npc, outgoing);
                var deployed = fighter.GetReserve().Single(card => card.Id == incoming.Id);
                int spAfterRecall = fighter.GetSp() - recalled.GetSize();
                Check(fighter.TryRecall(recalled) && fighter.GetSp() == spAfterRecall &&
                    fighter.GetReserve().Contains(recalled) && fighter.Backpack.CardAt(new(2, 1)) == null,
                    "召回先结算，原牌进入候补并释放实际占格和 SP");

                Check(fighter.TryDeploy(deployed, CombatCardSlideType.Left, Card(scene, npc, source)) == canFit &&
                    fighter.GetReserve().Contains(recalled), "部署成败都不撤销前一步召回");
                var changes = scene.ReadPresentationEvents()
                    .Where(fact => fact.Kind is CombatPresentationKind.CardRecalledFromBackpack or CombatPresentationKind.CardAddedToBackpack)
                    .Select(fact => (fact.Kind, fact.Card!.Id)).ToArray();
                if (canFit)
                {
                    Check(fighter.Backpack.GetCardCells(incoming.Id).SequenceEqual([new BackpackCell(2, 1), new(3, 1)]) &&
                        fighter.GetSp() == spAfterRecall + 2 && changes.SequenceEqual([
                            (CombatPresentationKind.CardRecalledFromBackpack, outgoing.Id),
                            (CombatPresentationKind.CardAddedToBackpack, incoming.Id)]),
                        "腾出两格时补进整张牌，回放先收走再放入");
                }
                else
                {
                    Check(fighter.Backpack.CardAt(new(2, 1)) == null && fighter.GetReserve().Contains(deployed) &&
                        fighter.GetSp() == spAfterRecall &&
                        changes.SequenceEqual([(CombatPresentationKind.CardRecalledFromBackpack, outgoing.Id)]),
                        "只腾出一格时部署失败，空位和 SP 保持召回后的状态，回放只记录召回");
                }
            }
            finally { scene.Cleanup(); }
        }
    }
}
