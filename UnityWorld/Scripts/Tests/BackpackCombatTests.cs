using UnityWorld.Core;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.Data;

namespace UnityWorld.Tests
{
    /// <summary>逐 Tick 驱动真实场景、JSON 和 Lua 的行为断言。</summary>
    public static class BackpackCombatTests
    {
        private static int _count;
        private static void Check(bool condition, string message)
        {
            _count++;
            if (!condition) throw new InvalidOperationException("扫描战斗断言失败：" + message);
        }
        private static Npc Npc(string main = "bp_main_6x5", int draw = 0)
        {
            var npc = BackpackModelTests.CreateNpc(main);
            npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(draw, "scan-test"));
            npc.Stats.SetBase("AffinityJin", 100);
            foreach (var name in new[] { "Mu", "Shui", "Huo", "Tu" }) npc.Stats.SetBase("Affinity" + name, 0);
            return npc;
        }
        private static Card Place(Npc npc, string def, int x, int y) => BackpackModelTests.Place(npc, def, x, y);
        private static CombatScene Scene(Npc a, Npc b, int max = 200, bool reverse = false)
        {
            var scene = new CombatScene();
            var entries = new[] { (a, CombatTeam.TeamA), (b, CombatTeam.TeamB) };
            scene.Init(4567, reverse ? entries.Reverse() : entries, max);
            scene.PreStart(); scene.Start();
            return scene;
        }
        private static void To(CombatScene scene, int tick)
        {
            while (!scene.IsFinished && scene.CurrentTick < tick) scene.Tick();
        }
        private static CombatCard Card(CombatScene scene, Npc owner, Card source) => scene.GetCombatants()[owner.Id].GetField().Single(c => c.Id == source.Id);
        private static void Light(CombatNpc npc, CombatCard card, int count = -1)
        {
            if (count < 0) count = card.GetSize();
            for (int i = 0; i < count; i++)
            {
                // 预充灵元使用尾部空格，保留行序用例要扫描的前排资源格。
                var cell = npc.Backpack.EmptyCells()[^1];
                npc.Backpack.PlaceMana(cell, ElementType.Jin);
                Check(npc.Backpack.TryAssign(cell, card), "布置点亮状态");
            }
        }

        public static void Run()
        {
            _count = 0;
            PassiveLifecycle();
            RowOrder();
            DrawAndCarry();
            DustSupply(3, [3, 0, 3]);
            DustSupply(4, [3, 1, 3]);
            DustSupply(6, [3, 3, 3]);
            DustUnderCards();
            SlotsAndTimeline();
            DeploymentLanding();
            RecallCards();
            RecallThenDeploy(canFit: true);
            RecallThenDeploy(canFit: false);
            RepeatedReserveTransitions();
            ReserveTransitions();
            using (var lua = new NLua.Lua())
            {
                lua["API"] = APIMgr.Instance;
                var dataDir = Path.GetDirectoryName(CardDefineMgr.Instance.DataDir)!;
                lua.DoString(File.ReadAllText(Path.Combine(dataDir, "LuaScripts", "CombatCard_Action.lua")));
                VerifyDeploySelection(lua);
            }
            VerifyReserveSelection();
            Wounds();
            FullBattles();
            CombatManaRuleTests.Run();
            Console.WriteLine($"BACKPACK_COMBAT_TESTS_OK assertions={_count}");
        }

        private static void DeploymentLanding()
        {
            var npc = Npc("bp_main_8x3");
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
                    "左右部署没有来源占格时保留候补");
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
            var npc = Npc("bp_main_8x3");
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

        private static void RepeatedReserveTransitions()
        {
            var npc = Npc();
            var spell = Place(npc, "bp_soul_reserve_pair", 1, 0);
            var item = Place(npc, "bp_focus", 3, 0);
            item.BaseData.Keywords.Add("Consume");
            item.BaseData.Stack = item.BaseData.StackMax = 3;
            var scene = Scene(npc, Npc());
            try
            {
                const string trigger = "OnRoundEnd";
                var fighter = scene.GetCombatants()[npc.Id];
                var spellCard = Card(scene, npc, spell);
                var itemCard = Card(scene, npc, item);
                var spellPosition = fighter.Backpack.GetCardPosition(spell.Id)!.Value;
                var itemPosition = fighter.Backpack.GetCardPosition(item.Id)!.Value;
                var scope = new ScopeKey(Scope.CombatCard, spell.Id.ToString());
                var ctx = new APIContext { Caster = fighter, SourceCard = spellCard, Scene = scene };
                var original = new CardModifier
                {
                    Id = "reserve-original", RemoveTriggerId = trigger, ExpirePolicy = ExpirePolicy.StackBased, CurrentStack = 3
                };
                var addedInReserve = new CardModifier
                {
                    Id = "reserve-added", RemoveTriggerId = trigger, ExpirePolicy = ExpirePolicy.StackBased, CurrentStack = 3
                };
                spellCard.AddCardBuff(original);
                spellCard.ConsumeAmount(2);
                Check(itemCard.TryConsume(1) == 1, "先消耗一份，留下两份");

                for (int round = 0; round < 2; round++)
                {
                    Check(spellCard.TryChargeMana(ElementType.Jin) &&
                        fighter.TryRecall(spellCard) && fighter.TryRecall(itemCard), "有蓄灵的牌和消耗卡都能回候补");
                    if (round == 0) spellCard.AddCardBuff(addedInReserve);
                    scene.TriggerCombatEvent(trigger, ctx);
                    Check(!EventMgr.Instance.GetListenerKeys(trigger, scope).Any() &&
                        original.CurrentStack == 3 - round && addedInReserve.CurrentStack == 3 - round,
                        "候补期间，包括在候补期间新增的修正器，都不响应在场触发");

                    Check(fighter.TryDeploy(spellCard, spellPosition) && fighter.TryDeploy(itemCard, itemPosition) &&
                        fighter.GetField().Contains(spellCard) && fighter.GetField().Contains(itemCard) &&
                        spellCard.CurrentAmount == 1 && spellCard.LitCount == 0 && itemCard.GetStack() == 2 &&
                        EventMgr.Instance.GetListenerKeys(trigger, scope).Count() == 1,
                        "原实例再次上场，保留一发和两份消耗，清蓄灵，同一事件只挂一个监听");
                    scene.TriggerCombatEvent(trigger, ctx);
                    Check(original.CurrentStack == 2 - round && addedInReserve.CurrentStack == 2 - round,
                        "每次上场后两个修正器都只响应同一次事件一次");
                }

                Check(fighter.TryRecall(spellCard), "移除修正器前先把原卡召回");
                spellCard.RemoveCardBuff(original.Id);
                Check(fighter.TryDeploy(spellCard, spellPosition) && EventMgr.Instance.GetListenerKeys(trigger, scope).Count() == 1,
                    "重新上场时仍在的修正器会恢复监听");
                spellCard.RemoveCardBuff(addedInReserve.Id);
                Check(!EventMgr.Instance.GetListenerKeys(trigger, scope).Any(), "最后一个修正器移除后注销监听");
            }
            finally { scene.Cleanup(); }
        }

        private static void ReserveTransitions()
        {
            var a = Npc();
            var b = Npc();
            var corner = CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = "bp_focus", DisplayName = "异形候补", SizeShape = "L3", Keywords = ["Passive"]
            });
            b.GainCard(corner);
            b.AssignToReserve(corner.Id);
            var source = Place(a, "bp_soul_exchange", 4, 0);
            var sword = Place(a, "card_fabao_jian", 2, 0);
            Place(a, "bp_focus", 1, 0);
            var pair = a.GainCard("bp_soul_reserve_pair");
            var longCard = CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = "bp_charge", DisplayName = "横三格候补", SizeShape = "3",
                Keywords = ["Active", "FaShu"], ManaCost = new() { ["Jin"] = 3 }
            });
            a.GainCard(longCard);
            var pill = Place(a, "bp_focus", 4, 3);
            pill.BaseData.Keywords.Add("Consume");
            pill.BaseData.Stack = pill.BaseData.StackMax = 3;
            var layout = a.GetBackpackSnapshot();
            var cards = NpcMgr.Instance.CardSystem.GetData(a.Id).CloneSelection();
            cards.Reserve.AddRange([pair.Id, longCard.Id]);
            NpcSystemBackpack.SetPosition(layout, pair, new(1, 0));
            NpcSystemBackpack.SetPosition(layout, longCard, new(1, layout.Height + 1));
            Check(NpcMgr.Instance.BackpackSystem.SaveDraft(a, cards, layout, []).Success, "实战样例保存贴边候补");

            var scene = Scene(a, b);
            try
            {
                scene.EnablePresentationRecording(true);
                var fighter = scene.GetCombatants()[a.Id];
                var opponent = scene.GetCombatants()[b.Id];
                opponent.Backpack.PlaceMana(new(1, 1), ElementType.Jin);
                Check(opponent.TryDeploy(opponent.GetReserve().Single(), new(1, 2)) &&
                    opponent.Backpack.Mana.ContainsKey(new(1, 1)) &&
                    opponent.Backpack.GetCardCells(corner.Id).Count == 3, "异形缺角不清除留在缺角的普通灵元");
                var pairInBattle = fighter.GetReserve().Single(card => card.Id == pair.Id);
                var pillInBattle = Card(scene, a, pill);
                var swordInBattle = Card(scene, a, sword);
                swordInBattle.SetPhase(CombatCardPhase.Active);
                Light(fighter, Card(scene, a, source));
                To(scene, 10);
                Check(fighter.GetReserve().Contains(swordInBattle) && swordInBattle.CheckPhase(CombatCardPhase.Waiting) &&
                    fighter.GetReserve().Any(card => card.Id == longCard.Id), "真实 Lua 召回左邻法宝，三格候补放不下继续候补");
                Check(fighter.GetField().Contains(pairInBattle) && fighter.Backpack.GetCardRotation(pair.Id) == BackpackRotation.None &&
                    fighter.Backpack.GetCardCells(pair.Id).SequenceEqual([new BackpackCell(2, 0), new(3, 0)]) &&
                    !fighter.Backpack.IsCardCompleteAt(pair.Id, new(3, 0)), "真实 Lua 在腾出的两格部署原实例，经过的格本轮不补扫");
                Check(scene.ReadPresentationEvents().Count(e => e.Kind == CombatPresentationKind.CardRecalledFromBackpack &&
                    e.Card?.Id == sword.Id) == 1 && scene.ReadPresentationEvents().Count(e =>
                    e.Kind == CombatPresentationKind.CardAddedToBackpack && e.Card?.Id == pair.Id) == 1,
                    "两次变更各产生一次回放事实");

                pairInBattle.ConsumeAmount(2);
                Light(fighter, pairInBattle, 1);
                int sp = fighter.GetSp();
                Check(!fighter.TryRecall(fighter.GetField().Single(card => card.IsMainCard())), "不能召回主功法");
                pairInBattle.SetPhase(CombatCardPhase.InPending);
                Check(!fighter.TryRecall(pairInBattle) && pairInBattle.LitCount == 1, "待发召回失败保留占格与蓄灵");
                pairInBattle.SetPhase(CombatCardPhase.Waiting);
                Check(fighter.TryRecall(pairInBattle) && !fighter.TryRecall(pairInBattle) &&
                    fighter.GetSp() == sp - 2 && pairInBattle.LitCount == 0, "召回释放两格和 2 SP，清灵且重复请求无效");
                fighter.Backpack.PlaceMana(new(2, 0), ElementType.Jin);
                fighter.Backpack.PlaceMana(new(3, 3), ElementType.Jin);
                fighter.Backpack.PlaceMana(new(2, 3), ElementType.Dust);
                float spBonus = fighter.Stats.GetOrCreateEntry("SpMax").AddValue;
                fighter.Stats.SetBase("SpMax", spBonus + fighter.GetSp() + 1 - fighter.GetSpMax());
                Check(!fighter.TryDeploy(pairInBattle, new(3, 4)) && fighter.GetReserve().Contains(pairInBattle) &&
                    fighter.Backpack.HasManaDust(new(2, 3)) && fighter.Backpack.Mana.ContainsKey(new(3, 3)),
                    "超出 SP 时部署失败，落点下的灵元和软尘保留");
                fighter.Stats.SetBase("SpMax", spBonus);
                Check(fighter.TryDeploy(pairInBattle, new(3, 4)) && !fighter.Backpack.Mana.ContainsKey(new(2, 3)) &&
                    !fighter.Backpack.Mana.ContainsKey(new(3, 3)) && fighter.Backpack.Mana.ContainsKey(new(2, 0)) &&
                    pairInBattle.CurrentAmount == 1 && fighter.GetSp() == sp,
                    "成功部署只清理牌下的软尘和普通灵元，余弹保持 1 发且 SP 恢复");
                Check(scene.ReadPresentationEvents().Last(e => e.CardAdded != null && e.Card?.Id == pair.Id)
                    .CardAdded!.ReplacedMana.Select(item => item.Element).ToHashSet().SetEquals(["Dust", "Jin"]),
                    "入场回放记录被覆盖的普通灵元和软尘");
                Check(pillInBattle.TryConsume(1) == 1 && fighter.TryRecall(pillInBattle) &&
                    fighter.TryDeploy(pillInBattle, new(5, 4)) && pillInBattle.GetStack() == 2,
                    "消耗卡的两份存量跨候补往返保留");
            }
            finally
            {
                scene.Cleanup();
            }
            Check(a.GetReserveIds().ToHashSet().SetEquals([pair.Id, longCard.Id]) &&
                a.GetBackpackCardPosition(sword.Id) == new BackpackPosition(3, 1),
                "战中进出场只改战斗副本");

            layout.PlacedCards.RemoveAll(entry => entry.CardId == pair.Id);
            var remaining = NpcMgr.Instance.CardSystem.GetData(a.Id).CloneSelection();
            remaining.Reserve.Remove(pair.Id);
            Check(NpcMgr.Instance.BackpackSystem.SaveDraft(a, remaining, layout, []).Success,
                "保留唯一放不下的三格候补");
            scene = Scene(a, b, 55);
            try
            {
                var fighter = scene.GetCombatants()[a.Id];
                Light(fighter, Card(scene, a, source));
                To(scene, 55);
                Check(scene.IsFinished && fighter.GetReserve().Any(card => card.Id == sword.Id) &&
                    fighter.GetReserve().Any(card => card.Id == longCard.Id) &&
                    a.GetBackpackCardPosition(sword.Id) == new BackpackPosition(3, 1),
                    "真牌效后步无落点只提交召回，正常打完也不回写摆放");
            }
            finally
            {
                scene.Cleanup();
            }

            bool settled = false;
            var settle = new DelegateEventListener((_, _, args) =>
            {
                if (settled || args is not APIContext { Caster: { } owner } || owner.Id != a.Id) return;
                settled = true;
                var consumable = owner.GetField().Single(card => card.Id == pill.Id);
                Check(consumable.TryConsume(1) == 1 && owner.TryRecall(consumable) &&
                    owner.TryDeploy(consumable, new(5, 4)), "正式战斗中实际耗用并完成召回再部署");
            });
            EventMgr.Instance.RegisterEvent("reserve-consume-writeback", "OnBaseManaDraw", ScopeKey.Global, settle);
            try
            {
                var result = CombatMgr.Instance.RunCombat(a, b);
                Check(settled && pill.GetStack() == 2 &&
                    result.Get<List<CombatantResult>>("Combatants").Single(combatant => combatant.NpcId == a.Id)
                        .Consumption.Single(entry => entry.CardId == pill.Id).FinalCount == 2 &&
                    a.GetBackpackCardPosition(pill.Id) == new BackpackPosition(5, 4),
                    "正式战斗保留备战位置，按同一实例将消耗写回两份");
            }
            finally
            {
                EventMgr.Instance.RemoveEvent("OnBaseManaDraw", ScopeKey.Global, settle);
            }
            Console.WriteLine("SOUL_RESERVE_SAMPLE_OK success=true recall_only=true writeback=true");
        }

        internal static void VerifyDeploySelection(NLua.Lua lua)
        {
            var npc = Npc();
            var source = Place(npc, "bp_focus", 3, 1);
            Place(npc, "bp_focus", 0, 1);
            var pair = npc.GainCard("bp_soul_reserve_pair");
            var longCard = CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = "bp_charge", DisplayName = "横三格候补", SizeShape = "3",
                Keywords = ["Active", "FaShu"], ManaCost = new() { ["Jin"] = 3 }
            });
            npc.GainCard(longCard);
            var sameName = new[] { npc.GainCard("bp_focus"), npc.GainCard("bp_focus") };
            foreach (var card in sameName) card.BaseData.Keywords.Remove("FaShu");
            foreach (var card in sameName.Append(pair).Append(longCard)) npc.AssignToReserve(card.Id);

            var scene = Scene(npc, Npc());
            try
            {
                var fighter = scene.GetCombatants()[npc.Id];
                var ctx = new APIContext { Caster = fighter, SourceCard = Card(scene, npc, source), Scene = scene };
                var longCandidate = fighter.GetReserve().Single(card => card.Id == longCard.Id);
                using var deploy = lua.GetFunction("Deploy");
                var manaCell = new BackpackCell(1, 1);
                fighter.Backpack.PlaceMana(manaCell, ElementType.Jin);
                Check(!(bool)deploy.Call(ctx, "Specified", "FaShu", "Left", pair.DefineId, longCandidate)[0] &&
                    fighter.GetReserve().Count == 4 && fighter.Backpack.Mana.ContainsKey(manaCell),
                    "显式指定放不下的实例时，保留候补和格上灵元");

                lua["deployContext"] = ctx;
                var randomTemplate = ActionDefineMgr.Instance.Get("action_deploy").LuaTemplate
                    .Replace("{Keyword}", "FaShu").Replace("{Landing}", "Left");
                var randomCall = "local ctx = deployContext\nreturn " + randomTemplate;
                Check((bool)lua.DoString(randomCall)[0] && fighter.Backpack.GetCardPosition(pair.Id) == new BackpackPosition(2, 2) &&
                    fighter.GetReserve().Count == 3 && !fighter.Backpack.Mana.ContainsKey(manaCell),
                    "随机部署先排除放不下和关键词不匹配的牌，只部署两格法术");
                Check(!(bool)lua.DoString(randomCall)[0] && fighter.GetReserve().Count == 3,
                    "没有合法落点时，本次失败覆盖前一次成功结果");

                var specifiedTemplate = ActionDefineMgr.Instance.Get("action_deploy_specific");
                var defineId = sameName[0].DefineId;
                var candidate = fighter.GetReserve().Single(card => card.Id == sameName[0].Id);
                var openPositions = fighter.Backpack.FindPlacementAnchors(candidate.BaseData.Shape, CombatCardSlideType.Random, []);
                var specifiedCall = specifiedTemplate.LuaTemplate.Replace("{Keyword}", "Any")
                    .Replace("{Landing}", "Random").Replace("{CardDefineId}", defineId);
                Check((bool)lua.DoString("local ctx = deployContext\nreturn " + specifiedCall)[0], "指定定义部署成功");
                var chosen = fighter.GetField().Single(card => sameName.Any(candidate => candidate.Id == card.Id));
                Check(fighter.GetReserve().Count == 2 && openPositions.Count > 1 &&
                    fighter.Backpack.GetCardPosition(chosen.Id) is { } position && openPositions.Contains(position),
                    "先选一张同定义实例，再独立从合法位置取落点");
            }
            finally
            {
                lua["deployContext"] = null;
                scene.Cleanup();
            }
        }

        internal static void VerifyReserveSelection()
        {
            var a = Npc();
            var b = Npc();
            var source = Place(a, "bp_focus", 4, 2);
            var enemySource = Place(b, "bp_focus", 1, 0);
            var directions = new[] { ("Left", 3, 2), ("Right", 5, 2), ("Up", 4, 1), ("Down", 4, 3) };
            var neighbors = directions.Select(direction => Place(a, "bp_focus", direction.Item2, direction.Item3)).ToArray();
            using var lua = new NLua.Lua();
            lua["API"] = APIMgr.Instance;
            var dataDir = Path.GetDirectoryName(CardDefineMgr.Instance.DataDir)!;
            lua.DoString(File.ReadAllText(Path.Combine(dataDir, "LuaScripts", "CombatCard_Action.lua")));
            var scene = Scene(a, b);
            try
            {
                var fighter = scene.GetCombatants()[a.Id];
                var sourceCard = Card(scene, a, source);
                var ctx = new APIContext { Caster = fighter, SourceCard = sourceCard, Scene = scene };
                for (int index = 0; index < directions.Length; index++)
                {
                    ctx.Set("Selection", directions[index].Item1);
                    ctx.Set("Keyword", "FaBao");
                    CombatBaseFunc.Recall(ctx);
                    Check(!ctx.GetValue("Recalled", true), "关键词不匹配时不召回");
                    ctx.Set("Keyword", "FaShu");
                    CombatBaseFunc.Recall(ctx);
                    Check(ctx.GetValue("Recalled", false) && fighter.GetReserve().Any(card => card.Id == neighbors[index].Id),
                        "只召回指定正交方位的场上目标 " + directions[index].Item1);
                    CombatBaseFunc.Recall(ctx);
                    Check(!ctx.GetValue("Recalled", true), "该方位没有剩余目标时，本次召回失败");
                }

                var specified = fighter.GetReserve().Single(card => card.Id == neighbors[0].Id);
                ctx.Set("Selection", "Specified");
                ctx.Set("ReserveCard", specified);
                ctx.Set("Landing", "Left");
                fighter.Backpack.PlaceMana(new(3, 2), ElementType.Jin);
                CombatBaseFunc.Deploy(ctx);
                Check(ctx.GetValue("Deployed", false) && fighter.Backpack.GetCardPosition(specified.Id) == new BackpackPosition(4, 3) &&
                    !fighter.Backpack.Mana.ContainsKey(new(3, 2)), "指定同名实例向左部署，清理最近格的普通灵元");
                CombatBaseFunc.Deploy(ctx);
                Check(!ctx.GetValue("Deployed", true) && fighter.GetReserve().Count == 3,
                    "指定实例不在候补时不改抽同名卡");

                var rightCard = fighter.GetReserve().Single(card => card.Id == neighbors[1].Id);
                ctx.Set("ReserveCard", rightCard);
                ctx.Set("Landing", "Right");
                foreach (var element in new[] { ElementType.Jin, ElementType.Dust })
                {
                    fighter.Backpack.PlaceMana(new(5, 2), element);
                    CombatBaseFunc.Deploy(ctx);
                    Check(ctx.GetValue("Deployed", false) &&
                        fighter.Backpack.GetCardPosition(rightCard.Id) == new BackpackPosition(6, 3) &&
                        !fighter.Backpack.Mana.ContainsKey(new(5, 2)),
                        $"右边最近一格有 {element} 时直接清理并成功部署原实例");
                    Check(fighter.TryRecall(rightCard), "召回测试卡以重试同一个右侧落点");
                }
                ctx.Set("ReserveCard", false);
                ctx.Set("CardDefineId", source.DefineId);
                ctx.Set("Landing", "Random");
                CombatBaseFunc.Deploy(ctx);
                Check(ctx.GetValue("Deployed", false) && fighter.GetReserve().Count == 2,
                    "指定定义从仍在候补的同名实例中选一张，落点独立随机");

                var listener = fighter.GetField().Single(card => card.IsMainCard());
                var eventRecall = ActionDefineMgr.Instance.Get("action_recall").LuaTemplate
                    .Replace("{Selection}", "EventSource").Replace("{Keyword}", "FaShu");
                using var table = (NLua.LuaTable)lua.DoString("return {OnUse = function(self, ctx) self.recalled = " + eventRecall + " end}")[0];
                table["m_Self"] = listener;
                var previous = listener.env;
                listener.env = table;
                listener.ScanLuaHooks();
                try
                {
                    var opponent = scene.GetCombatants()[b.Id];
                    var opponentCard = Card(scene, b, enemySource);
                    scene.TriggerCombatEvent("OnUse", new APIContext { Caster = opponent, SourceCard = opponentCard, Scene = scene });
                    Check(table["recalled"] is false && opponent.GetField().Contains(opponentCard), "敌方事件来源不能被己方召回");
                    scene.TriggerCombatEvent("OnUse", new APIContext { Caster = fighter, SourceCard = specified, Scene = scene });
                    Check(table["recalled"] is true && fighter.GetReserve().Contains(specified) && fighter.GetField().Contains(listener),
                        "事件来源选法召回事件卡，效果来源留在场上");
                }
                finally
                {
                    listener.env = previous;
                    listener.ScanLuaHooks();
                }

                using var recall = lua.GetFunction("Recall");
                Check(!(bool)recall.Call(ctx, "EventSource", "Any")[0] && fighter.GetField().Contains(sourceCard),
                    "没有触发事件时，事件来源为空");
                Check(!(bool)recall.Call(ctx, "Self", "Any", listener)[0] && fighter.GetField().Contains(listener),
                    "本卡是主功法时受离场保护");
                Check((bool)recall.Call(ctx, "Self", "FaShu")[0] && fighter.GetReserve().Contains(sourceCard),
                    "本卡选法召回执行牌效的卡");
                Check((bool)recall.Call(ctx, "Random", "Any", listener)[0] && fighter.GetField().SequenceEqual([listener]),
                    "随机召回先排除主功法，只抽合法场上卡");
                Check(!(bool)recall.Call(ctx, "Random", "Any", listener)[0], "场上只有受保护的卡时，随机召回无候选");
            }
            finally
            {
                scene.Cleanup();
            }
        }

        private static void PassiveLifecycle()
        {
            var a = Npc(); var b = Npc("bp_main_8x3"); var scene = Scene(a, b);
            var owner = scene.GetCombatants()[a.Id];
            var card = owner.GetField()[0];
            using var lua = new NLua.Lua();
            card.env = (NLua.LuaTable)lua.DoString("""
                return {
                    OnPassiveTick=function(self,ctx) self.ticks=(self.ticks or 0)+1 end,
                    OnTick=function(self,ctx) self.sceneTicks=(self.sceneTicks or 0)+1 end,
                    Tick=function(self,ctx) self.genericTick=true end
                }
                """)[0];
            card.ScanLuaHooks();
            var keyword = (NLua.LuaTable)lua.DoString("return {OnTick=function(card,ctx) card.env.keywordTicks=(card.env.keywordTicks or 0)+1 end}")[0];
            KeywordMgr.Instance.RegisterKeyword(new() { ID = "BackpackPassiveTest", Script = "BackpackCombatTests.cs" }, keyword);
            card.BaseData.Keywords.Add("BackpackPassiveTest");
            owner.AddModifier("Affinity_Jin_Up");
            var modifier = owner.GetAllModifiers().Single(mod => mod.DefineId == "Affinity_Jin_Up");
            modifier.env = (NLua.LuaTable)lua.DoString("return {OnTick=function(self,ctx) self.ticks=(self.ticks or 0)+1 end}")[0];
            modifier.ScanLuaHooks();

            var ticks = new List<int>();
            var listener = new DelegateEventListener((_, _, args) =>
            {
                if (args is APIContext ctx && ctx.Scene == scene && ctx.Caster == null)
                    ticks.Add(ctx.GetValue("Tick", 0));
            });
            EventMgr.Instance.RegisterEvent("backpack-scene-tick", "OnTick", ScopeKey.Global, listener);
            try
            {
                To(scene, 3);
                Check(ticks.SequenceEqual([1, 2, 3]) && Convert.ToInt32(card.env["sceneTicks"]) == 3,
                    "每个战斗 Tick 向 C# 和卡自身各派发一次公开 OnTick");
                Check(Convert.ToInt32(card.env["ticks"]) == 3 && Convert.ToInt32(card.env["keywordTicks"]) == 3 &&
                    Convert.ToInt32(modifier.env["ticks"]) == 3, "被动、关键词和 Modifier 的局部 Tick 各执行一次");
                Check(card.env["genericTick"] == null && card.CheckPhase(CombatCardPhase.Active) && card.UseCount == 0, "被动卡不走旧Tick和主动出手流程");
            }
            finally
            {
                EventMgr.Instance.RemoveEvent("OnTick", ScopeKey.Global, listener);
                scene.Cleanup();
            }
        }

        private static void RowOrder()
        {
            // A/B 缺灵，C 满：前面缺灵不能占机会。
            var a = Npc(); var b = Npc("bp_main_8x3");
            var ca = Place(a, "bp_focus", 1, 0); var cb = Place(a, "bp_focus", 2, 0); var cc = Place(a, "bp_focus", 3, 0);
            var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
            Light(npc, Card(scene, a, cc));
            To(scene, 9); Check(npc.ShieldValue == 0, "不足10Tick不扫描");
            To(scene, 10);
            Check(Card(scene, a, ca).UseCount == 0 && Card(scene, a, cb).UseCount == 0 && Card(scene, a, cc).UseCount == 1, "连续缺灵保留机会给右侧");
            Check(npc.ShieldValue == 2, "无拼点一次Apply");
            scene.Cleanup();

            // A 缺灵、B/C 满：B 使用，C 仍保持点亮。
            scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            Light(npc, Card(scene, a, cb)); Light(npc, Card(scene, a, cc));
            To(scene, 10);
            Check(Card(scene, a, cb).UseCount == 1 && Card(scene, a, cc).UseCount == 0 && Card(scene, a, cc).LitCount == 1, "左缺灵、右先满者使用，后满者保留");
            scene.Cleanup();

            // 左灵元先点亮右卡；本行机会用完仍继续扫描右灵元。
            a = Npc(); b = Npc("bp_main_8x3"); ca = Place(a, "bp_focus", 2, 0); cb = Place(a, "bp_focus", 4, 0);
            scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            npc.Backpack.PlaceMana(new(1, 0), ElementType.Jin);
            npc.Backpack.PlaceMana(new(5, 0), ElementType.Jin);
            To(scene, 10);
            Check(Card(scene, a, ca).UseCount == 1 && Card(scene, a, cb).UseCount == 0, "左灵元先供右卡");
            Check(Card(scene, a, cb).LitCount == 1 && npc.Backpack.Mana.Values.All(e => e.Equals(ElementType.Dust)), "机会用完继续分配右灵元");
            To(scene, 50); Check(Card(scene, a, cb).UseCount == 0, "迟到补满本轮不追补");
            To(scene, 60); Check(Card(scene, a, cb).UseCount == 1, "下一轮再次扫完整才使用");
            scene.Cleanup();

            // 跨行卡最后一格才可用；旧关键词/Ready/CD 不能提前发动。
            a = Npc(); b = Npc("bp_main_8x3"); ca = Place(a, "bp_charge", 2, 0);
            scene = Scene(a, b); npc = scene.GetCombatants()[a.Id]; var active = Card(scene, a, ca);
            Light(npc, active);
            To(scene, 29); Check(active.UseCount == 0 && npc.PendingSlot == null, "点亮后等待扫描最后一格才发动");
            To(scene, 30); Check(active.UseCount == 1 && npc.PendingSlot?.SourceCard == active, "多行卡最后格入槽");
            To(scene, 50); Check(active.ApplyCount == 1, "旧关键词不覆盖入槽阶段，不重复Apply");
            active.Apply(); Check(active.ApplyCount == 1, "结算后重复Apply无效果");
            scene.Cleanup();

            // 同行三格卡：夹在首格与末格之间的灵元必须先参与点亮。
            a = Npc(); b = Npc("bp_main_8x3");
            var horizontal = a.GainCard("bp_charge");
            horizontal.BaseData.Shape = [new(0, 0), new(2, 0), new(3, 0)];
            a.PlaceBackpackCard(horizontal.Id, 2, 1);
            scene = Scene(a, b); npc = scene.GetCombatants()[a.Id]; active = Card(scene, a, horizontal);
            Light(npc, active, 2); npc.Backpack.PlaceMana(new(2, 0), ElementType.Jin);
            To(scene, 10);
            Check(active.UseCount == 1 && npc.PendingSlot?.SourceCard == active, "同一行多格卡只在末格判断，先处理中间灵元");
            Check(!active.CanAcceptMana(ElementType.Jin), "待发期间不接收下一次点亮资源");
            scene.Cleanup();
        }

        private static void DustSupply(int free, int[] expected)
        {
            var a = Npc(draw: 3);
            a.Stats.AddModifier("SpMax", StatModifier.Override(29, "软尘布局验收"));
            // 6×5 背包，第一个格是主功法，其余按真实卡牌占格，只留末尾几个供灵位。
            for (int i = 1; i < 30 - free; i++) Place(a, "bp_focus", i % 6, i / 6);
            var scene = Scene(a, Npc());
            try
            {
                var owner = scene.GetCombatants()[a.Id];
                var actual = new List<int> { owner.Backpack.Mana.Count };
                int mp = owner.GetMp();
                for (int round = 2; round <= 3; round++)
                {
                    To(scene, (round - 1) * scene.TicksPerRow * owner.Backpack.Height);
                    actual.Add(mp - owner.GetMp());
                    mp = owner.GetMp();
                    Check(owner.Backpack.Mana.Values.Count(e => e.IsBasic) == actual[^1] && !owner.GetField().Any(c => c.IsWound),
                        "当轮只为实际落格扣 MP，软尘占满时没有耗灵伤");
                }
                Check(actual.SequenceEqual(expected), $"留 {free} 格，前三轮实补 {string.Join("、", actual)}");
                Console.WriteLine($"DUST_SUPPLY free={free} draws={string.Join(",", actual)}");
            }
            finally { scene.Cleanup(); }
        }

        private static void DustUnderCards()
        {
            var a = Npc();
            var moving = Place(a, "bp_focus", 1, 1);
            var receiver = Place(a, "bp_charge", 4, 2);
            var scene = Scene(a, Npc());
            try
            {
                var owner = scene.GetCombatants()[a.Id];
                var card = Card(scene, a, moving);
                var cells = new BackpackCell[] { new(1, 0), new(3, 1), new(5, 1) };
                foreach (var cell in cells)
                {
                    owner.Backpack.PlaceMana(cell, ElementType.Jin);
                    Check(owner.Backpack.TryAssign(cell, Card(scene, a, receiver)), "先在沿途、终点和伤口位置落尘");
                }
                Check(owner.SlideCombatCard(card, CombatCardSlideType.Right) && owner.Backpack.CardAt(cells[2]) == card.Id,
                    "卡滑过尘格，可停在带尘的终点");
                var wound = owner.AddWound("bp_wound_small");
                owner.DealFieldChange();
                Check(owner.Backpack.GetCardCells(wound.Id).SequenceEqual([new BackpackCell(2, 0)]) &&
                    cells.All(owner.Backpack.HasManaDust), "伤口优先落在无资源的空格，原有软尘保留");
                card.TryChargeMana(ElementType.Jin);
                To(scene, 20);
                Check(cells.All(c => !owner.Backpack.HasManaDust(c)) && card.UseCount == 1, "扫过覆盖位置清尘，格上的牌照常发动");
            }
            finally { scene.Cleanup(); }
        }

        private static void DrawAndCarry()
        {
            var a = Npc(); var b = Npc("bp_main_8x3"); var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
            var empty = npc.Backpack.EmptyCells();
            foreach (var cell in empty.Skip(2)) npc.Backpack.PlaceMana(cell, ElementType.Huo);
            var mp = npc.GetMp(); npc.DrawMana(5);
            Check(npc.GetMp() == mp - 2 && npc.Backpack.EmptyCells().Count == 0 && npc.Backpack.Mana.Values.Count(e => e.Equals(ElementType.Jin)) == 2, "计划5只有2格生成2且扣2MP");
            mp = npc.GetMp(); npc.DrawMana(5); Check(npc.GetMp() == mp, "满背包0生成0成本");
            scene.Cleanup();
            a = Npc(); b = Npc("bp_main_8x3"); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            npc.ReduceMP(npc.GetMp() - 1); npc.DrawMana(5);
            Check(npc.GetMp() == 0 && npc.Backpack.Mana.Count == 1, "MP不足只生成可支付数量"); scene.Cleanup();

            a = Npc(draw: 5); b = Npc("bp_main_8x3", 5); scene = Scene(a, b);
            npc = scene.GetCombatants()[a.Id]; var other = scene.GetCombatants()[b.Id];
            Check(npc.Backpack.Mana.Count == 5 && other.Backpack.Mana.Count == 5, "开场抽取落格");
            To(scene, 20); Check(npc.Backpack.Mana.Count == 5 && other.Backpack.Mana.Count == 5, "没有独立抽取CD");
            To(scene, 30); Check(npc.Backpack.Mana.Count == 5 && other.Backpack.Mana.Count == 10, "短轮只补自己");
            To(scene, 50); Check(npc.Backpack.Mana.Count == 10 && other.Backpack.Mana.Count == 10, "长轮只补自己");
            var trace = scene.TraceLog.ToArray(); scene.Cleanup();
            var replay = Scene(a, b, reverse: true); To(replay, 50);
            Check(trace.SequenceEqual(replay.TraceLog), "相同种子布局可重放且交换注册顺序结果不变"); replay.Cleanup();

            a = Npc(); b = Npc("bp_main_8x3"); var c = Place(a, "bp_charge", 2, 0); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            var card = Card(scene, a, c); Light(npc, card, 2);
            npc.Backpack.PlaceMana(new(3, 4), ElementType.Huo);
            To(scene, 50); Check(card.LitCount == 2 && npc.Backpack.Mana.ContainsKey(new(3, 4)) && card.UseCount == 0, "2/3与无目标灵元跨轮保留");
            Light(npc, card, 1); To(scene, 80); Check(card.UseCount == 1 && card.LitCount == 0, "补至3/3后再次完整扫描使用，开始下次点亮"); scene.Cleanup();
        }

        private static void SlotsAndTimeline()
        {
            var a = Npc("bp_main_8x3"); var b = Npc();
            var ac = Place(a, "bp_attack", 2, 0); var bc = Place(b, "bp_guard", 2, 0);
            var scene = Scene(a, b); var na = scene.GetCombatants()[a.Id]; var nb = scene.GetCombatants()[b.Id];
            Light(na, Card(scene, a, ac)); Light(nb, Card(scene, b, bc)); var hp = nb.GetHp();
            To(scene, 10); Check(na.PendingSlot == null && nb.PendingSlot == null && nb.GetHp() == hp - 2, "每行切换双方有数据即拼，不等轮末");
            Check(Card(scene, a, ac).ApplyCount == 1 && Card(scene, b, bc).ApplyCount == 1, "配对双方各Apply一次"); scene.Cleanup();

            // A轮末槽空不能令B直击；B等自己的50Tick。
            scene = Scene(a, b); na = scene.GetCombatants()[a.Id]; nb = scene.GetCombatants()[b.Id];
            Light(nb, Card(scene, b, bc)); To(scene, 30);
            Check(nb.PendingSlot != null && nb.Backpack.Round == 1 && nb.Backpack.Row == 3 && na.Backpack.Round == 2, "A空槽轮末不清B、不重置B");
            To(scene, 50); Check(nb.PendingSlot == null && Card(scene, b, bc).ApplyCount == 1, "B自己的轮末强制唯一待发"); scene.Cleanup();

            // 攻击和防御都能交接。新防招用掉本行机会，右侧辅助仍保留点亮。
            foreach (string opening in new[] { "bp_attack", "bp_guard" })
            {
                a = Npc(); b = Npc("bp_main_8x3"); ac = Place(a, opening, 2, 0);
                var followup = Place(a, "bp_guard", 2, 1);
                var effect = Place(a, "bp_focus", 4, 1);
                scene = Scene(a, b); na = scene.GetCombatants()[a.Id]; nb = scene.GetCombatants()[b.Id];
                var oldCard = Card(scene, a, ac);
                var newGuard = Card(scene, a, followup);
                var support = Card(scene, a, effect);
                Light(na, oldCard); Light(na, newGuard); Light(na, support); hp = nb.GetHp();
                int damage = opening == "bp_attack" ? 6 : 0;
                To(scene, 20);
                Check(nb.GetHp() == hp - damage && oldCard.ApplyCount == 1 && newGuard.UseCount == 1 &&
                    newGuard.ApplyCount == 0 && ReferenceEquals(na.PendingSlot?.SourceCard, newGuard),
                    "新格让旧攻击直击或旧防御收招，然后接班");
                Check(support.UseCount == 0 && support.LitCount == 1 && na.ShieldValue == 0, "新防招只消耗自己的费用和本行额度");
                To(scene, 50);
                Check(nb.GetHp() == hp - damage && na.PendingSlot == null && newGuard.ApplyCount == 1, "轮末剩余防御只收招一次");
                To(scene, 70);
                Check(support.UseCount == 1 && na.ShieldValue == 2, "右侧辅助保留的灵元在下次扫描可用");
                scene.Cleanup();
            }

            a = Npc("bp_main_8x3"); b = Npc(); scene = Scene(a, b, 151); na = scene.GetCombatants()[a.Id]; nb = scene.GetCombatants()[b.Id];
            foreach (var tick in new[] { 10, 20, 30, 40, 50, 60, 150 })
            {
                To(scene, tick);
                Check(na.Backpack.Round == tick / 30 + 1 && na.Backpack.Row == tick / 10 % 3, $"短轮时间线{tick}");
                Check(nb.Backpack.Round == tick / 50 + 1 && nb.Backpack.Row == tick / 10 % 5, $"长轮时间线{tick}");
            }
            Check(scene.TraceLog.Count(l => l.Contains("本方新轮")) == 8, "150Tick双方各自轮末不重复"); scene.Cleanup();

            // 150Tick同时扫到末行攻击：先配对，不再分别直击。
            a = Npc("bp_main_8x3"); b = Npc();
            ac = Place(a, "bp_attack", 2, 2); bc = Place(b, "bp_guard", 2, 4);
            scene = Scene(a, b, 151); na = scene.GetCombatants()[a.Id]; nb = scene.GetCombatants()[b.Id];
            To(scene, 149); Light(na, Card(scene, a, ac)); Light(nb, Card(scene, b, bc)); hp = nb.GetHp();
            To(scene, 150);
            Check(nb.GetHp() == hp - 2 && na.PendingSlot == null && nb.PendingSlot == null, "同Tick双轮末先配对一次而非两次直击");
            Check(Card(scene, a, ac).ApplyCount == 1 && Card(scene, b, bc).ApplyCount == 1 && !scene.TraceLog.Any(l => l.StartsWith("Tick=150 ") && l.Contains("轮末强制")), "末行已配对数据不重复Apply或强制结算");
            scene.Cleanup();
        }

        private static void Wounds()
        {
            var a = Npc(); var b = Npc("bp_main_8x3"); var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
            var dust = new BackpackCell(1, 0);
            foreach (var cell in npc.Backpack.EmptyCells())
                npc.Backpack.PlaceMana(cell, cell == dust ? ElementType.Dust : ElementType.Jin);
            var before = npc.Backpack.Mana.Count; var wound = npc.AddWound("bp_wound_small"); npc.DealFieldChange();
            Check(npc.Backpack.Mana.Count == before - 1 && npc.GetSp() == 2 &&
                npc.Backpack.GetCardCells(wound.Id).SequenceEqual([dust]) && !npc.Backpack.Mana.ContainsKey(dust),
                "没有纯空格时，伤口落在第一个可让位的格上并清除软尘");
            Check(wound.env != null && wound.Phase == CombatCardPhase.Active && wound.ApplyCount == 0 && wound.Ticks.ContainsKey("Main"), "空被动伤口初始化并占格，无开场Apply");
            Check(npc.Backpack.GetCardPosition(wound.Id) == BackpackCoordinates.ToPosition(npc.Backpack.Placements[wound.Id][0]), "动态伤口位置归本场布局");
            var wide = npc.AddWound("bp_wound_wide"); npc.DealFieldChange(); var cells = npc.Backpack.Placements[wide.Id];
            Check(cells.Count == 2 && cells[0].Y == cells[1].Y && cells[1].X == cells[0].X + 1 && npc.Backpack.Mana.Count == before - 3, "多格伤口保持完整形状");
            Check(cells.All(c => !npc.Backpack.Mana.ContainsKey(c)), "被替代灵元不再存在"); scene.Cleanup();

            a = Npc(); b = Npc("bp_main_8x3"); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            npc.Backpack.PlaceMana(new(1, 0), ElementType.Jin);
            wide = npc.AddWound("bp_wound_wide"); npc.DealFieldChange();
            Check(npc.Backpack.Placements[wide.Id].SequenceEqual(new BackpackCell[] { new(2, 0), new(3, 0) }) && npc.Backpack.Mana.ContainsKey(new(1, 0)), "优先完整纯空位，保留更靠左的灵元"); scene.Cleanup();

            a = Npc(); b = Npc("bp_main_8x3"); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            foreach (var cell in npc.Backpack.EmptyCells().Where(c => c != new BackpackCell(1, 0))) npc.Backpack.PlaceMana(cell, ElementType.Jin);
            before = npc.Backpack.Mana.Count; wide = npc.AddWound("bp_wound_wide"); npc.DealFieldChange();
            Check(npc.Backpack.Placements[wide.Id].SequenceEqual(new BackpackCell[] { new(1, 0), new(2, 0) }) && npc.Backpack.Mana.Count == before - 1, "一空格加一灵元可放完整两格伤口，仅替代一个灵元"); scene.Cleanup();

            // 人为构造违反设计保证的碎片化数据：明确拒绝，不能伪装成拆格成功。
            a = Npc();
            a.Stats.SetBase("ShenShi", 16);
            for (int y = 0; y < 5; y++) for (int x = 0; x < 6; x++)
                if (x % 2 == 1) Place(a, "bp_focus", x, y);
            Check(BackpackModelTests.TryCreateBackpack(a.GetBackpackSnapshot(), a.GetCombatCardSnapshot(), out var fragmented).Success,
                "创建用于测试碎片空位的背包");
            var whole = CardMgr.Instance.InstantiateFromDefine("bp_wound_wide");
            Check(fragmented.EmptyCells().Count >= 2 && fragmented.FindPlacement(whole, true) == null, "格数够但形状不合仍判定无完整位置");
            var invalidRejected = false;
            try { fragmented.Insert(whole, true); } catch (InvalidOperationException) { invalidRejected = true; }
            Check(invalidRejected && !fragmented.Placements.ContainsKey(whole.Id), "违背设计保证报错，原子不拆格");

            a = Npc(); b = Npc("bp_main_8x3"); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id]; var attacker = scene.GetCombatants()[b.Id];
            npc.ApplyDamage(new DamageInfo(attacker, attacker.GetField()[0], npc, npc.GetHp())); npc.DealFieldChange(); npc.CheckDefeated();
            Check(npc.IsActive && npc.GetHp() == (int)(npc.GetHpMax() * npc.GetStat("HpZeroRecoverRate")) && npc.GetSp() > 1, "HP归零加伤口恢复，不直接判负");
            while (npc.GetSp() <= npc.GetSpMax()) { npc.AddWound("bp_wound_small"); npc.DealFieldChange(); }
            npc.CheckDefeated(); Check(!npc.IsActive && npc.Backpack.EmptyCells().Count > 0, "尚有空间但SP超限败退");
            var row = npc.Backpack.Row; var round = npc.Backpack.Round; To(scene, 20);
            Check(npc.Backpack.Row == row && npc.Backpack.Round == round, "败退者停止扫描"); scene.Cleanup();
        }

        private static void FullBattles()
        {
            foreach (var main in new[] { "bp_main_6x5", "bp_main_8x3" })
            {
                var a = Npc(main, 5); var b = Npc(main == "bp_main_6x5" ? "bp_main_8x3" : "bp_main_6x5", 5);
                b.Stats.SetBase("ShenShi", 1);
                var card = Place(a, "bp_attack", 5, 0);
                var keywords = card.GetKeywords().ToArray(); var before = b.GetCombatCardSnapshot();
                var scene = new CombatScene(); scene.Init(8765, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 1000);
                var result = scene.Run();
                Check(result.GetValue<CombatTeam>("WinnerTeam") == CombatTeam.TeamA && result.GetValue<CombatEndReason>("EndReason") == CombatEndReason.AllDefeated, "完整战斗SP败退 " + main);
                Check(result.Get<List<CombatantResult>>("Combatants").Single(c => c.NpcId == b.Id).IsDefeated, "结果正确记录败退");
                Check(b.GetFieldIds().SequenceEqual(before.Field) && b.GetAllCardIds().SequenceEqual(before.AllCardIds) && card.GetKeywords().SequenceEqual(keywords), "完整战斗不改世界卡与布局");
            }
        }
    }
}
