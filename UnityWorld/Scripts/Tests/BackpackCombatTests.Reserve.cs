using UnityWorld.Core;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.Data;

namespace UnityWorld.Tests
{
    /// <summary>验证后备卡的状态切换和候选选择。</summary>
    public static partial class BackpackCombatTests
    {
        private static void RepeatedReserveTransitions()
        {
            var npc = Npc();
            var spell = Place(npc, "bp_soul_reserve_pair", 1, 0);
            var item = Place(npc, "bp_focus", 3, 0);
            item.AddKeyword("Consume");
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
                var scope = new ScopeKey(Scope.StageCard, spell.Id.ToString());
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
                    scene.TriggerEvent(trigger, ctx);
                    Check(!EventMgr.Instance.GetListenerKeys(trigger, scope).Any() &&
                        original.CurrentStack == 3 - round && addedInReserve.CurrentStack == 3 - round,
                        "候补期间，包括在候补期间新增的修正器，都不响应在场触发");

                    Check(fighter.TryDeploy(spellCard, spellPosition) && fighter.TryDeploy(itemCard, itemPosition) &&
                        fighter.GetField().Contains(spellCard) && fighter.GetField().Contains(itemCard) &&
                        spellCard.CurrentAmount == 1 && spellCard.LitCount == 0 && itemCard.GetStack() == 2 &&
                        EventMgr.Instance.GetListenerKeys(trigger, scope).Count() == 1,
                        "原实例再次上场，保留一发和两份消耗，清蓄灵，同一事件只挂一个监听");
                    scene.TriggerEvent(trigger, ctx);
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
            pill.AddKeyword("Consume");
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
                fighter.Backpack.ManaDustEnabled = true;
                var opponent = scene.GetCombatants()[b.Id];
                var anchors = opponent.Backpack.FindPlacementAnchors(corner.BaseData.Shape, StageCardSlideType.Random, []);
                // L3 现在以拐角为中心。上端同为内部第 4 列，下排中心随奇偶行从第 4 列移到第 5 列。
                Check(anchors.Contains(new(5, 2)) && !anchors.Contains(new(6, 3)), "L3 上端落在奇数行时右端多出一列");
                opponent.Backpack.PlaceMana(new(1, 1), ElementType.Jin);
                Check(opponent.TryDeploy(opponent.GetReserve().Single(), new(2, 3)) &&
                    opponent.Backpack.Mana.ContainsKey(new(1, 1)) &&
                    opponent.Backpack.GetCardCells(corner.Id).SequenceEqual([new(0, 1), new(1, 2), new(2, 2)]),
                    "异形按实际行落位，缺角的普通灵元保留");
                var pairInBattle = fighter.GetReserve().Single(card => card.Id == pair.Id);
                var pillInBattle = Card(scene, a, pill);
                var swordInBattle = Card(scene, a, sword);
                swordInBattle.SetPhase(StageCardPhase.Active);
                Light(fighter, Card(scene, a, source));
                To(scene, 10);
                Check(fighter.GetReserve().Contains(swordInBattle) && swordInBattle.CheckPhase(StageCardPhase.Waiting) &&
                    fighter.GetReserve().Any(card => card.Id == longCard.Id), "真实 Lua 召回左邻法宝，三格候补放不下继续候补");
                Check(fighter.GetField().Contains(pairInBattle) && fighter.Backpack.GetCardRotation(pair.Id) == BackpackRotation.None &&
                    fighter.Backpack.GetCardCells(pair.Id).SequenceEqual([new BackpackCell(2, 0), new(3, 0)]) &&
                    !fighter.Backpack.IsCardCompleteAt(pair.Id, new(3, 0)), "真实 Lua 在腾出的两格部署原实例，经过的格本轮不补扫");
                Check(scene.ReadPresentationEvents().Count(e => e.Kind == StagePresentationKind.CardRecalledFromBackpack &&
                    e.Card?.Id == sword.Id) == 1 && scene.ReadPresentationEvents().Count(e =>
                    e.Kind == StagePresentationKind.CardAddedToBackpack && e.Card?.Id == pair.Id) == 1,
                    "两次变更各产生一次回放事实");

                pairInBattle.ConsumeAmount(2);
                Light(fighter, pairInBattle, 1);
                int sp = fighter.GetSp();
                Check(!fighter.TryRecall(fighter.GetField().Single(card => card.IsMainCard())), "不能召回主功法");
                pairInBattle.SetPhase(StageCardPhase.InPending);
                Check(!fighter.TryRecall(pairInBattle) && pairInBattle.LitCount == 1, "待发召回失败保留占格与蓄灵");
                pairInBattle.SetPhase(StageCardPhase.Waiting);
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
            foreach (var card in sameName) card.RemoveKeyword("FaShu");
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
                var openPositions = fighter.Backpack.FindPlacementAnchors(candidate.BaseData.Shape, StageCardSlideType.Random, []);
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
            var directions = new[] { ("Left", 3, 2), ("Right", 5, 2), ("UpLeft", 3, 1),
                ("UpRight", 4, 1), ("DownLeft", 3, 3), ("DownRight", 4, 3) };
            var neighbors = directions.Select(direction => Place(a, "bp_focus", direction.Item2, direction.Item3)).ToArray();
            using var lua = new NLua.Lua();
            lua["API"] = APIMgr.Instance;
            var dataDir = Path.GetDirectoryName(CardDefineMgr.Instance.DataDir)!;
            lua.DoString(File.ReadAllText(Path.Combine(dataDir, "LuaScripts", "StageCard_Action.lua")));
            var scene = Scene(a, b);
            try
            {
                var fighter = scene.GetCombatants()[a.Id];
                fighter.Backpack.ManaDustEnabled = true;
                var sourceCard = Card(scene, a, source);
                var ctx = new APIContext { Caster = fighter, SourceCard = sourceCard, Scene = scene };
                for (int index = 0; index < directions.Length; index++)
                {
                    ctx.Set("Selection", directions[index].Item1);
                    ctx.Set("Keyword", "FaBao");
                    StageBaseFunc.Recall(ctx);
                    Check(!ctx.GetValue("Recalled", true), "关键词不匹配时不召回");
                    ctx.Set("Keyword", "FaShu");
                    StageBaseFunc.Recall(ctx);
                    Check(ctx.GetValue("Recalled", false) && fighter.GetReserve().Any(card => card.Id == neighbors[index].Id),
                        "只召回指定共边方位的场上目标 " + directions[index].Item1);
                    StageBaseFunc.Recall(ctx);
                    Check(!ctx.GetValue("Recalled", true), "该方位没有剩余目标时，本次召回失败");
                }

                foreach (var (side, x, y) in directions)
                {
                    foreach (var mode in new[] { "Specified", "Random" })
                    {
                        ctx.Set("Selection", mode);
                        ctx.Set("Landing", side);
                        ctx.Set("ReserveCard", fighter.GetReserve().First());
                        StageBaseFunc.Deploy(ctx);
                        var deployed = fighter.GetField().Single(c => c != sourceCard && !c.IsMainCard());
                        Check(ctx.GetValue("Deployed", false) && fighter.Backpack.GetCardPosition(deployed.Id) == new BackpackPosition(x + 1, y + 1)
                            && fighter.TryRecall(deployed), mode + " 部署到最近共边格，召回原实例 " + side);
                    }
                }

                var specified = fighter.GetReserve().Single(card => card.Id == neighbors[0].Id);
                ctx.Set("Selection", "Specified");
                ctx.Set("ReserveCard", specified);
                ctx.Set("Landing", "Left");
                fighter.Backpack.PlaceMana(new(3, 2), ElementType.Jin);
                StageBaseFunc.Deploy(ctx);
                Check(ctx.GetValue("Deployed", false) && fighter.Backpack.GetCardPosition(specified.Id) == new BackpackPosition(4, 3) &&
                    !fighter.Backpack.Mana.ContainsKey(new(3, 2)), "指定同名实例向左部署，清理最近格的普通灵元");
                StageBaseFunc.Deploy(ctx);
                Check(!ctx.GetValue("Deployed", true) && fighter.GetReserve().Count == directions.Length - 1,
                    "指定实例不在候补时不改抽同名卡");

                var rightCard = fighter.GetReserve().Single(card => card.Id == neighbors[1].Id);
                ctx.Set("ReserveCard", rightCard);
                ctx.Set("Landing", "Right");
                foreach (var element in new[] { ElementType.Jin, ElementType.Dust })
                {
                    fighter.Backpack.PlaceMana(new(5, 2), element);
                    StageBaseFunc.Deploy(ctx);
                    Check(ctx.GetValue("Deployed", false) &&
                        fighter.Backpack.GetCardPosition(rightCard.Id) == new BackpackPosition(6, 3) &&
                        !fighter.Backpack.Mana.ContainsKey(new(5, 2)),
                        $"右边最近一格有 {element} 时直接清理并成功部署原实例");
                    Check(fighter.TryRecall(rightCard), "召回测试卡以重试同一个右侧落点");
                }
                ctx.Set("ReserveCard", false);
                ctx.Set("CardDefineId", source.DefineId);
                ctx.Set("Landing", "Random");
                StageBaseFunc.Deploy(ctx);
                Check(ctx.GetValue("Deployed", false) && fighter.GetReserve().Count == directions.Length - 2,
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
                    scene.TriggerEvent("OnUse", new APIContext { Caster = opponent, SourceCard = opponentCard, Scene = scene });
                    Check(table["recalled"] is false && opponent.GetField().Contains(opponentCard), "敌方事件来源不能被己方召回");
                    scene.TriggerEvent("OnUse", new APIContext { Caster = fighter, SourceCard = specified, Scene = scene });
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
    }
}
