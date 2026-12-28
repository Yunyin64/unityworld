using UnityWorld.Core;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Tests
{
    /// <summary>验证部署落位、主动召回和召回后的再次部署。</summary>
    public static partial class BackpackCombatTests
    {
        private static void ExplorationActions()
        {
            // 第一排为主功法、横三格探索、空格。第二排的空格为 0、1、3。
            // 横二格物品只有一个落点，单格物品有四个，两张牌仍各占一次抽选机会。
            var seen = new HashSet<int>();
            for (int seed = 1; seed <= 12; seed++) Run("choice", seed);
            Check(seen.SetEquals([1, 2]), "不同种子能抽到两种占格的物品");
            foreach (var mode in new[] { "empty", "spell", "sp", "space" }) Run(mode, 41);

            void Run(string mode, int seed)
            {
                var npc = Npc(5, 2);
                var action = Place(npc, "Behavior_explore", 2, 0);
                var behavior = action.GetBehaviorCard()!;
                Place(npc, "bp_focus", mode == "space" ? 1 : 2, 1);
                Place(npc, "bp_focus", mode == "space" ? 3 : 4, 1);
                if (mode == "sp") npc.Stats.AddModifier("SpMax", StatModifier.Override(6, "explore-sp"));
                void Reserve(Card card) => Check(npc.AssignToReserve(card.Id).Success, $"候补装配 {card.DefineId}");
                if (mode != "empty") Reserve(npc.GainCard("bp_focus"));
                if (mode is "choice" or "space") Reserve(npc.GainCard("card_item_jian_nang"));
                if (mode is "choice" or "sp") Reserve(npc.GainCard("card_item_shou_bao_hu_lu"));
                if (mode == "choice")
                {
                    var tooWide = npc.GainCard("card_item_chang_ming_deng");
                    tooWide.BaseData.Shape = [new(0, 0), new(1, 0), new(2, 0)];
                    Reserve(tooWide);
                }

                Check(NpcMgr.Instance.Add(npc.Id, npc), "临时构筑入世后才能参与培养");
                var date = new WorldDate(6);
                var train = TrainMgr.Instance.Create(npc, date, "opening");
                var scene = new CombatStage();
                try
                {
                    var init = scene.Init(seed, [(npc, CombatTeam.TeamA), (Npc(), CombatTeam.TeamB)], 200);
                    Check(init.Success, string.Join("、", init.Issues));
                    scene.PreStart();
                    scene.Start();
                    scene.EnablePresentationRecording(true);
                    var owner = scene.GetCombatants()[npc.Id];
                    var source = Card(scene, npc, action);
                    Check(source.GetSize() == 3 && source.GetKeywords().Contains("Active") &&
                        source.GetKeywords().Contains("Behavior") && source.GetManaCost().Count == 1 &&
                        source.GetManaCost()[ElementType.None] == 3, "正式探索为三格、三任意主动行为");
                    var items = owner.GetReserve().Where(item => item.GetKeywords().Contains("Item")).OrderBy(item => item.Id).ToArray();
                    IReadOnlyList<BackpackPosition> Positions(StageCard item) =>
                        owner.Backpack.FindPlacementAnchors(item.BaseData.Shape, StageCardSlideType.Random, []);
                    StageCard expected = null;
                    BackpackPosition? landing = null;
                    if (mode == "choice")
                    {
                        var valid = items.Where(item => Positions(item).Count > 0).ToArray();
                        Check(items.Length == 3 && valid.Length == 2 && valid.Select(item => Positions(item).Count).Order().SequenceEqual([1, 4]),
                            "只保留两张能放下的物品，不按空格数加权");
                        var random = new SoulData(seed);
                        expected = valid[random.Random(0, 2)];
                        var positions = Positions(expected);
                        landing = positions[positions.Count == 1 ? 0 : random.Random(0, positions.Count)];
                        seen.Add(expected.GetSize());
                    }
                    if (mode == "sp") Check(owner.GetSp() == owner.GetSpMax() && Positions(items.Single()).Count > 0,
                        "有空格但必须先释放探索的 SP");
                    if (mode == "space") Check(Positions(items.Single()).Count == 0 && owner.CanDeploy(items.Single()),
                        "SP 足够但必须先腾出探索的连续格");

                    bool contestUsed = false;
                    Check(source.TryChargeMana(ElementType.Jin) && source.TryChargeMana(ElementType.Mu) &&
                        source.TryChargeMana(ElementType.Shui), "三种不同灵元可支付探索");
                    source.ResolveScanEnd(ref contestUsed);
                    var paid = scene.ReadPresentationEvents().Single(fact =>
                        fact.Kind == StagePresentationKind.CardUsed && fact.Card?.Id == source.Id);
                    Check(!contestUsed && paid.CardUsed.Before.Count == 3 && paid.CardUsed.After.Count == 0 &&
                        source.LitCount == 0 && source.UseCount == 1 && source.ApplyCount == 1 &&
                        owner.GetReserve().Contains(source) && owner.Backpack.GetCardPosition(source.Id) == null,
                        mode + " 探索支付三份灵元但不占拼点机会，部署落空也召回自身");
                    var deployed = owner.GetField().Where(card => items.Contains(card)).ToArray();
                    Check(expected == null ? deployed.Length == 0 : deployed.SequenceEqual([expected]) &&
                        owner.Backpack.GetCardPosition(expected.Id) == landing, "先按实例抽一张，再从该牌的合法落点中抽取");
                    Check(owner.GetReserve().Count(card => card.DefineId == "bp_focus") == (mode == "empty" ? 0 : 1),
                        "候补非物品始终不参与部署");
                    if (mode is "space" or "sp") Check(Positions(items.Single()).Count > 0 && owner.CanDeploy(items.Single()),
                        "召回后本可部署，但本次不会再补一次部署");
                    Check(behavior.UsageCount == 0 && train.CurrentDate == date && StoryMgr.Instance.KarmaCount(npc.Id) == 1 &&
                        StoryMgr.Instance.GetPending(npc) == null, "局内动作不改变行为计次、培养日期或个人劫缘池");
                }
                finally
                {
                    scene.Cleanup();
                    TrainMgr.Instance.Finish(train.Id);
                    NpcMgr.Instance.Remove(npc.Id);
                }
            }
        }

        private static void DeploymentLanding()
        {
            var npc = Npc(8, 3);
            var source = Place(npc, "bp_focus", 5, 1);
            var offset = npc.GainCard("bp_focus");
            offset.BaseData.Shape = [new(1, 1)];
            npc.AssignToReserve(offset.Id);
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
                var outside = fighter.GetReserve().Single(card => card.Id == offset.Id);
                var positions = fighter.Backpack.FindPlacementAnchors(outside.BaseData.Shape, StageCardSlideType.Random, []);
                Check(positions.Contains(new BackpackPosition(0, 1)), "部署候选允许中心在外框外");
                var leftCard = fighter.GetReserve().Single(card => card.Id == pair.Id);
                var rightCard = fighter.GetReserve().Single(card => card.Id == right.Id);
                var randomCard = fighter.GetReserve().Single(card => card.Id == random.Id);
                Check(!fighter.TryDeploy(leftCard, StageCardSlideType.Left, null) && fighter.GetReserve().Contains(leftCard),
                    "定向部署没有来源占格时保留候补");
                Check(fighter.TryDeploy(leftCard, StageCardSlideType.Left, sourceCard) &&
                    fighter.Backpack.GetCardCells(pair.Id).SequenceEqual([new BackpackCell(2, 1), new(3, 1)]),
                    "向左跳过相邻的挡牌，在同一行找最近的两格");
                Check(!fighter.Backpack.IsCardCompleteAt(pair.Id, new(3, 1)),
                    "部署到扫过的行，本轮不补算卡牌末格");
                Check(fighter.TryDeploy(rightCard, StageCardSlideType.Right, sourceCard) &&
                    fighter.Backpack.GetCardPosition(right.Id) == new BackpackPosition(8, 2),
                    "向右跳过挡牌，落到来源右侧同一行");
                var legal = fighter.Backpack.FindPlacementAnchors(randomCard.BaseData.Shape, StageCardSlideType.Random, []);
                Check(legal.Count == fighter.Backpack.Capacity - fighter.GetSp() &&
                    fighter.TryDeploy(randomCard, StageCardSlideType.Random, null) &&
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
                Check(!fighter.TryDeploy(candidate, StageCardSlideType.Up, origin) &&
                    !fighter.TryDeploy(candidate, StageCardSlideType.UpRight, null) &&
                    fighter.TryDeploy(candidate, StageCardSlideType.UpRight, origin) &&
                    fighter.Backpack.CardAt(new(3, 2)) == single.Id, "右上首格被挡，沿同一条斜线找到第二格");
                var spell = Card(scene, npc, rotated);
                Check(fighter.TryRecall(spell) && fighter.Backpack.GetCardRotation(spell.Id) == null &&
                    fighter.TryDeploy(spell, StageCardSlideType.Left, origin) &&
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
            fighter.Backpack.ManaDustEnabled = true;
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
                Check(fighter.SlideStageCard(blade, StageCardSlideType.Right) && fighter.Backpack.CardAt(dust) == sword.Id,
                    "把法宝滑到仍带尘的格上");
                blade.SetPhase(StageCardPhase.Active);
                int sp = fighter.GetSp();
                Check(fighter.TryRecall(blade) && !fighter.TryRecall(blade) &&
                    blade.CheckPhase(StageCardPhase.Waiting) && fighter.GetReserve().Contains(blade) &&
                    fighter.GetSp() == sp - 2 && fighter.Backpack.GetCardPosition(sword.Id) == null &&
                    !fighter.Backpack.Mana.ContainsKey(dust) && fighter.Backpack.Mana.ContainsKey(otherMana) &&
                    departures.SequenceEqual(["Recall"]), "召回仅提交一次，法宝失活，腾格和清尘只作用于原占格");
                var recalls = scene.ReadPresentationEvents()
                    .Where(fact => fact.Kind == StagePresentationKind.CardRecalledFromBackpack).ToArray();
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

                Check(fighter.TryDeploy(deployed, StageCardSlideType.Left, Card(scene, npc, source)) == canFit &&
                    fighter.GetReserve().Contains(recalled), "部署成败都不撤销前一步召回");
                var changes = scene.ReadPresentationEvents()
                    .Where(fact => fact.Kind is StagePresentationKind.CardRecalledFromBackpack or StagePresentationKind.CardAddedToBackpack)
                    .Select(fact => (fact.Kind, fact.Card!.Id)).ToArray();
                if (canFit)
                {
                    Check(fighter.Backpack.GetCardCells(incoming.Id).SequenceEqual([new BackpackCell(2, 1), new(3, 1)]) &&
                        fighter.GetSp() == spAfterRecall + 2 && changes.SequenceEqual([
                            (StagePresentationKind.CardRecalledFromBackpack, outgoing.Id),
                            (StagePresentationKind.CardAddedToBackpack, incoming.Id)]),
                        "腾出两格时补进整张牌，回放先收走再放入");
                }
                else
                {
                    Check(fighter.Backpack.CardAt(new(2, 1)) == null && fighter.GetReserve().Contains(deployed) &&
                        fighter.GetSp() == spAfterRecall &&
                        changes.SequenceEqual([(StagePresentationKind.CardRecalledFromBackpack, outgoing.Id)]),
                        "只腾出一格时部署失败，空位和 SP 保持召回后的状态，回放只记录召回");
                }
            }
            finally { scene.Cleanup(); }
        }
    }
}
