using UnityWorld.Core;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;

namespace UnityWorld.Tests
{
    /// <summary>正式数据、重复实例、坐标和装配事务验收。</summary>
    public static partial class TemplateBackpackTests
    {
        private static int _assertions;
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };
        private static void Check(bool value, string detail)
        {
            _assertions++;
            if (!value) throw new InvalidOperationException("模板背包断言失败：" + detail);
        }
        private static NpcDefine Copy(NpcDefine definition) => JsonSerializer.Deserialize<NpcDefine>(JsonSerializer.Serialize(definition, JsonOptions), JsonOptions)!;
        private static NpcDefine Basic() => new()
        {
            ID = "template-contract", MainGongFaId = "Ling_XuanRui",
            InitStat = new() { ["ShenShi"] = 12, ["QiXue"] = 10, ["QiGan"] = 20, ["TiPo"] = 10 },
            InitGongFa = [new() { DefineId = "Ling_XuanRui", CurrentPoint = 100, PlacementIndex = 1 }],
            InitCardPlacements = [new() { Key = "Ling_XuanRui", Value = new(3, 3) }, new() { Key = "card_jin_slash", Value = new(1, 1) }, new() { Key = "card_jin_slash", Value = new(1, 2) }]
        };

        public static void Run()
        {
            _assertions = 0;
            // 配置诊断与属性预览在 tools/template-editor 中验证，此处只覆盖后端装配。
            DiagonalEquipment();
            CoordinatesAndShapes();
            ConfiguredShapes();
            ConfiguredShapeBattle();
            InstanceAndSnapshotIsolation();
            GeneratedAndPlayerCardSources();
            OpeningBehaviorCards();
            PracticeSpLimit();
            TutorialCombat();
            TutorialDrops();
            TrainingHeal();
            HealingCardsInStage();
            GlobalInitialTraitCounts();
            PersonalityTraitsPreserveOriginalValues();
            TraitAppearanceUsesBaseLook();
            TraitCardUsesNormalRemoval();
            RemoveWoundAndItem();
            RejectAndRollback();
            PracticeSelection();
            FormalTemplates();
            PathModifiers();
            MartialPlacement();
            VitalItemLayouts();
            HealthGameplayTests.Run();
            // 组织用例会招募一名仙苗，紧接着的奖励用例会重建独立世界。
            SectTests.Run();
            CultivationRewardTests.Run();
            Console.WriteLine($"TEMPLATE_BACKPACK_TESTS_OK assertions={_assertions}");
        }

        private static void RemoveWoundAndItem()
        {
            var manager = NpcMgr.Instance;
            var npc = manager.Assemble(Basic());
            try
            {
                int sp = npc.GetFieldSize();
                var wound = npc.GainCard("card_wound_stab");
                var item = npc.GainCard("card_monster_meat");
                Check(npc.PlaceBackpackCard(wound.Id, 2, 1).Success && npc.PlaceBackpackCard(item.Id, 2, 2).Success,
                    "伤势和物品放入已选主功法的构筑");
                var waiting = npc.GainCard("card_wound_stab");
                manager.BackpackSystem.GetData(npc.Id).PendingWounds.Add(waiting.Id, null);
                npc.RemoveCard(waiting);
                Check(!npc.GetBackpackSnapshot().PendingWounds.ContainsKey(waiting.Id) &&
                    npc.GetBackpackCardPosition(wound.Id) == new BackpackPosition(2, 1), "移除待腾位伤势不影响同名场上伤势");
                npc.RemoveCard(wound);
                Check(npc.GetFieldSize() == sp + 1 && npc.GetBackpackSnapshot().GetPosition(wound.Id) == null &&
                    CardMgr.Instance.GetById(wound.Id) == null && npc.GetBackpackCardPosition(item.Id) == new BackpackPosition(2, 2) &&
                    npc.ValidateBackpackLayout().Success, "失去已落位伤势仅释放自身占格和 SP");

                var pending = npc.GainCard("card_wound_slash");
                manager.BackpackSystem.GetData(npc.Id).PendingWounds.Add(pending.Id, new BackpackCell(1, 1));
                npc.RemoveCard(item);
                Check(ItemMgr.Instance.GetById(item.Id) == null && npc.GetBackpackCardPosition(pending.Id) == new BackpackPosition(2, 2) &&
                    npc.GetBackpackSnapshot().PendingWounds.Count == 0 && npc.ValidateBackpackLayout().Success,
                    "移除物品会注销物品实例，等待中的伤势自动补回腾出的格子");
                npc.RemoveCard(npc.GetAllCards().Single(c => c.Id == npc.GetMainGongFa()!.Id));
                Check(npc.GetMainGongFa() == null && !npc.HasTrait("PracticePath_Ling") && npc.GetFieldIds().Count == 0 &&
                    npc.GetBackpackSnapshot().PendingWounds.ContainsKey(pending.Id), "失去主功法才清空构筑，伤势仍待重新安置");
            }
            finally { manager.Remove(npc.Id); }
        }

        private static void OpeningBehaviorCards()
        {
            var actions = BehaviorMgr.Instance;
            var bindings = BehaviorCardMgr.Instance;
            int before = bindings.Count;
            var player = PlaneMgr.Instance.MainPlane.SpawnPlayer();
            try
            {
                // 人物格查询持有卡。起手没有任何摆位，也可以选中修炼。
                var initial = actions.GetCards(player.Id).ToArray();
                Check(initial.Select(card => card.DefineId).SequenceEqual(["Behavior_practice", "Behavior_explore", "Behavior_heal"])
                    && player.GetStageCardSnapshot().AllCards.Count == 0, "空丹田已持有三个基础行为，尚未上场");
                foreach (var action in initial)
                {
                    var held = player.GetAllCards().Single(card => card.Id == action.Id);
                    Check(action.OwnerId == player.Id && held.DefineId == action.DefineId && held.GetKeywords().Contains("Behavior")
                        && held.IsBehaviorCard && ReferenceEquals(held.GetBehaviorCard(), action)
                        && ReferenceEquals(bindings.GetById(held.Id), action), "普通卡和行为数据按同一实例编号绑定");
                }
                var practice = initial[0];
                Check(!actions.UseCard(player.Id, practice.Id) && practice.UsageCount == 0
                    && NpcMgr.Instance.BehaviorSystem.IsIdle(player.Id), "修炼准备入口不触发秒制行为");

                var extra = player.GainCard(practice.DefineId);
                var duplicate = actions.GetCard(player.Id, extra.Id) ?? throw new InvalidOperationException("同名修炼卡没有绑定");
                Check(duplicate.Id != practice.Id && duplicate.DefineId == practice.DefineId
                    && actions.GetCards(player.Id).SequenceEqual(initial.Append(duplicate)), "再次获得修炼牌保留独立的第二个入口");
                PracticePreparation(player, practice, duplicate, initial[1]);
                PracticeGainEvents(player, practice);
                // 两个计分段各得 1.5，分别取整为 1，三角档的基础点不乘修炼速度。
                var rounding = new PracticeStage();
                try
                {
                    Check(rounding.Init(726, player, 2).Success, "连续两段的独立闭关夹具");
                    rounding.BindAction(practice, null, 2, 5, 1.5m);
                    rounding.PreStart();
                    rounding.Start();
                    var actor = rounding.GetParticipants()[player.Id];
                    actor.GainCultivation(1);
                    rounding.Tick();
                    actor.GainCultivation(1);
                    rounding.Tick();
                    Check(rounding.BasePoints == 10 && rounding.OperationPoints == 2 && actor.DirectPracticePoints == 2,
                        "小数按周舍去，连续保留背包和同一角色的直接点数");
                }
                finally { rounding.Cleanup(); }
                PracticeSettlement(player, duplicate, practice);
                var book = player.GetAllSlots().Single();
                int threshold = CultivationDefineMgr.Instance.Get(book.DefineId).Points[1].Threshold;
                if (book.CurrentPoint < threshold)
                    CultivationMgr.Instance.AddProgress(player, threshold - book.CurrentPoint);
                int previousDraw = player.GetBaseManaDraw();
                var beforeClaim = player.Stats.Snapshot();
                Check(book.TryClaimModifier(player, 1) && player.GetBaseManaDraw() > previousDraw &&
                    beforeClaim.GetReadOnly("ManaDrawCost") == previousDraw, "领取不反写旧场属性快照");
                var next = CultivationMgr.Instance.PreparePractice(player, practice.Id).Stage!;
                try
                {
                    Check(next.GetParticipants()[player.Id].GetBaseManaDraw() == player.GetBaseManaDraw(),
                        "新场快照使用手领后的基础抽灵与道途修正");
                }
                finally { next.Cleanup(); }
                Check(actions.RemoveCard(player.Id, extra.Id) && actions.GetCards(player.Id).SequenceEqual(initial)
                    && !player.GetAllCardIds().Contains(extra.Id) && bindings.GetById(extra.Id) == null
                    && CardMgr.Instance.GetById(extra.Id) == null, "按实例移除行动不影响同名卡");
                Check(CultivationMgr.Instance.PreparePractice(player, extra.Id).Stage == null,
                    "原选择失效后不能改用另一张同名修炼卡");
            }
            finally { NpcMgr.Instance.Remove(player.Id); }
            Check(bindings.Count == before && actions.GetCards(player.Id).Count == 0, "开局修士离开后注销全部行为绑定");
        }

        private static void PracticePreparation(Npc player, BehaviorCard practice, BehaviorCard duplicate, BehaviorCard explore)
        {
            var cultivation = CultivationMgr.Instance;
            var manager = NpcMgr.Instance;
            var book = player.GetAllSlots().Single();
            var date = WorldTime.CurrentDate;
            var held = player.GetAllCardIds().ToArray();
            int progress = book.CurrentPoint, realm = player.PracticeData.RealmProgress;
            var pending = book.GetRewards()!.Nodes.ToArray();

            // 玩家在紫府手动装书，无需领取起手法术。草稿未保存时仍按空丹田处理。
            var cards = manager.CardSystem.GetData(player.Id).CloneSelection();
            var layout = player.GetBackpackSnapshot();
            var definition = CultivationDefineMgr.Instance.Get(book.DefineId);
            cards.MainGongFaCardId = book.Id;
            cards.Field.Add(book.Id);
            layout.Path = definition.PathType;
            NpcSystemBackpack.ComposeSpace(layout, definition.GetBackpackDefinition(cards.MainGongFaLevel), []);
            var anchor = new BackpackCell(layout.MainCardCells.Min(cell => cell.X), layout.MainCardCells.Min(cell => cell.Y));
            NpcSystemBackpack.SetPosition(layout, cards.AllCards.Single(card => card.Id == book.Id), BackpackCoordinates.ToPosition(anchor));
            var empty = cultivation.PreparePractice(player, practice.Id);
            Check(empty.Stage == null && !string.IsNullOrWhiteSpace(empty.Issue), "空丹田点开始返回整备提示");
            Check(manager.BackpackSystem.SaveDraft(player, cards, layout, []).Success, "正式保存开局主功法");
            Check(cultivation.PreparePractice(player, explore.Id).Stage == null, "探索卡不能发起修炼");

            foreach (var selected in new[] { practice, duplicate })
            {
                var prepared = cultivation.PreparePractice(player, selected.Id);
                var stage = prepared.Stage ?? throw new InvalidOperationException(prepared.Issue);
                try
                {
                    var participant = stage.GetParticipants()[player.Id];
                    Check(stage.CurrentTick == 0 && participant.Backpack.MainCardId == book.Id
                        && participant.GetAllCardIds().SequenceEqual([book.Id]), "准备只复制已保存的配装，不自动装上行为卡");
                }
                finally { stage.Cleanup(); }
                var rewards = book.GetRewards()!;
                Check(player.GetAllCardIds().SequenceEqual(held) && selected.UsageCount == 0 && manager.BehaviorSystem.IsIdle(player.Id)
                    && WorldTime.CurrentDate == date && book.CurrentPoint == progress && player.PracticeData.RealmProgress == realm
                    && rewards.Nodes.SequenceEqual(pending) && pending.All(node => rewards.GetSelected(node) == null),
                    "准备同名修炼牌均不执行行为、不耗时、不增进度、不领取或解锁奖励");
            }
        }

        // 只向闭关副本加卡，正式配装仍然只有开局主功法。
        private static void PracticeGainEvents(Npc player, BehaviorCard practice)
        {
            var stage = new PracticeStage();
            try
            {
                Check(stage.Init(727, player, 2).Success, "生成与修为动作使用独立闭关场景");
                stage.BindAction(practice, null, 1, 5, 2m);
                stage.EnablePresentationRecording(true);
                stage.PreStart();
                stage.Start();
                var actor = stage.GetParticipants()[player.Id];
                var main = actor.GetField().Single();
                actor.DrawMana(1);
                Check(actor.Flags.GetLong(StageNpc.GeneratedManaCountFlag) == 0 && actor.DirectPracticePoints == 0,
                    "开场补灵和额外抽灵都不触发修炼收益");
                actor.Backpack.RemoveMana(int.MaxValue, null, stage.Soul);

                StageCard Add(string id)
                {
                    var card = StageCard.CreateFromDefine(CardDefineMgr.Instance.Get(id));
                    actor.AddStageCard(card);
                    actor.DealFieldChange();
                    return card;
                }
                var sub = Add(main.DefineId);
                var conversion = Add("card_ling_lun_zhuan_wan_yong");
                var action = Add(practice.DefineId);
                stage.Tick();
                Check(main.IsMainCard() && !sub.IsMainCard(), "同名功法只将丹田中的实例视为主功法");
                using (stage.BeginActivation(conversion))
                {
                    conversion.CallLua("Apply");
                    conversion.CallLua("Apply");
                }
                Check(actor.Flags.GetLong(StageNpc.GeneratedManaCountFlag) == 2 && actor.DirectPracticePoints == 4,
                    "同一发动链的两次万用转化分别触发一次主功法，同名副功法不计分");

                foreach (var cell in actor.Backpack.EmptyCells().Skip(3))
                    actor.Backpack.PlaceMana(cell, ElementType.Jin);
                main.CallLua("Apply");
                conversion.CallLua("Apply");
                action.CallLua("Apply");
                actor.GainCultivation(0, main);
                var gains = stage.DrainPresentationEvents().Where(e => e.Kind == StagePresentationKind.CultivationGained).ToArray();
                Check(gains.Select(e => (e.Card!.Id, e.CultivationGain)).SequenceEqual(
                    [(main.Id, 2), (main.Id, 2), (main.Id, 6), (action.Id, 3)]) &&
                    gains.All(e => e.Tick == 1 && e.NpcId == actor.Id && e.Card!.Cells.Count > 0),
                    "飘字跟随发放修为的卡。请求五枚只落三枚给六点，空位不足和零点不飘字");
                stage.Tick();
                Check(actor.Flags.GetLong(StageNpc.GeneratedManaCountFlag) == 5 && actor.DirectPracticePoints == 13 &&
                    stage.OperationPoints == 26 && stage.BasePoints == 5,
                    "主功法十点和修炼卡三点只在周末合计翻倍，生成数不再重复计分");
            }
            finally { stage.Cleanup(); }
        }

        // 同构筑、同种子，切换录制开关不能改变运转结果。玩家跳过回放由客户端用例覆盖。
        private static void PracticeSpLimit()
        {
            var player = PlaneMgr.Instance.MainPlane.SpawnPlayer();
            var train = TrainMgr.Instance.Create(player)!;
            var stage = new PracticeStage();
            try
            {
                var action = BehaviorMgr.Instance.GetCards(player.Id).Single(c => c.DefineId == "Behavior_practice");
                Check(player.SelectMainGongFa(player.GetAllSlots().Single().Id).Success, "装配闭关主功法");
                var old = player.GainCard("card_wound_slash");
                var cell = player.GetBackpackSnapshot().ValidCells.First(c => !c.IsMainCard);
                Check(player.PlaceBackpackCardInternal(old.Id, cell.X, cell.Y).Success &&
                    stage.Init(729, player, 480).Success, "带一格旧伤准备 24 周闭关，每 20 Tick 结算一周");
                stage.BindAction(action, train, 24, 5, 1m);
                var actor = stage.GetParticipants()[player.Id];
                actor.Stats.AddModifier("SpMax", StatModifier.Override(10, "闭关上限"));
                actor.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "暂停补灵"));
                stage.PreStart();
                stage.Start();
                int free = 10 - actor.GetSp();
                actor.AddWound("card_wound_severe");
                for (int i = 2; i < free; i++) actor.AddWound(StageNpc.ManaExhaustionWoundId);
                actor.GainCultivation(2);
                for (int i = 0; i < 200; i++) stage.Tick();
                Check(!stage.IsFinished && actor.GetSp() == actor.GetSpMax() && stage.CompletedWeeks == 10,
                    "SP 正好达到上限仍能完成第十周");

                // 一次充能足够扫多轮。首轮补灵不足产生第十一格，后面的批次必须停止。
                actor.GainCultivation(9);
                actor.ReduceMP(actor.GetMp());
                actor.Stats.RemoveModifiersBySource("暂停补灵");
                int round = actor.Backpack.Round;
                // 临时的耗尽伤口会在 OnStageEnd 离场，超限的实际占格须在入场时核对。
                var entries = new List<(int Tick, int Sp)>();
                var listener = new DelegateEventListener((_, _, args) =>
                {
                    if (args is APIContext ctx && ctx.Caster == actor && ctx.SourceCard?.DefineId == StageNpc.ManaExhaustionWoundId)
                        entries.Add((stage.CurrentTick, actor.GetSp()));
                });
                EventMgr.Instance.RegisterEvent("practice-overflow", "OnCardEnter", ScopeKey.Global, listener);
                try
                {
                    actor.Backpack.Charge(200);
                    stage.Tick();
                    stage.Tick();
                }
                finally { EventMgr.Instance.RemoveEvent("OnCardEnter", ScopeKey.Global, listener); }
                Check(stage.IsFinished && stage.StoppedBySp && stage.CurrentTick == 201 &&
                    entries.SequenceEqual([(201, 11)]) && actor.GetSp() == 4 &&
                    actor.Backpack.Round == round + 1 && actor.Backpack.ScanProgress >= stage.TicksPerRow,
                    "第十一格入场立即收功，清理临时伤势后仅留主功法和一轻一重两张伤势，不再消耗多余充能");
                var result = CheckPracticeWoundTiming(stage, train, player);
                Check(stage.CompletedWeeks == 10 && result.BasePoints == 50 && result.OperationPoints == 2 &&
                    result.DurationWeeks == 24 && train.ElapsedWeeks == 24 && action.UsageCount == 1,
                    "第十一周中途超限仍耗时 24 周，未完成周的基础和额外收益均不计入");
                train.AdvanceTo(train.CurrentDate.AfterWeeks(1));
                Check(player.HealthData.WoundLossWeeks == 27, "收功后第一周，一格旧伤和两格新伤合计折寿三点");
            }
            finally
            {
                stage.Cleanup();
                TrainMgr.Instance.Finish(train.Id);
                NpcMgr.Instance.Remove(player.Id);
            }
        }

        private static PracticeResult CheckPracticeWoundTiming(PracticeStage stage, Train train, Npc player)
        {
            // 同一条隐藏故事分别在最后一周和收功时读取世界持卡，区分过周与发放伤势的顺序。
            const string key = "test.practice.wounds";
            var notice = new StoryApiCall();
            notice.Fields["Action"] = JsonSerializer.SerializeToElement("TriggerEvent");
            notice.Fields["EventName"] = JsonSerializer.SerializeToElement(key);
            var story = new StoryDefine { ID = key, IsHide = true, Actions = [notice] };
            StoryEffectFunc.Validate(story);
            StoryDefineMgr.Instance.AddDefine(story, nameof(TemplateBackpackTests));
            var definition = BehaviorCardDataMgr.Instance.Get(stage.ActionCard!.DefineId);
            var original = (definition.OnTimer, definition.OnEnd);
            var observations = new List<(long Week, int Wounds)>();
            int receivedId = 0;
            var observer = new DelegateEventListener((_, _, _) =>
            {
                observations.Add((train.ElapsedWeeks, player.GetAllCards().Count(card => card.IsWound)));
                if (observations.Count == 1) receivedId = player.GainCard("card_huo_spear").Id;
            });
            var scope = new ScopeKey(Scope.Npc, player.Id.ToString());
            EventMgr.Instance.RegisterEvent(key, key, scope, observer);
            try
            {
                definition.OnEnd = new StoryTriggerRule { StoryIds = [key] };
                definition.OnTimer = new StoryTimerRule { Delay = stage.DurationWeeks, Trigger = definition.OnEnd };
                var result = CultivationMgr.Instance.SettlePractice(stage).Result!;
                Check(observations.SequenceEqual([(24L, 1), (24L, 2)]) && player.GetAllCardIds().Contains(receivedId) &&
                    player.GetAllCards().Count(card => card.DefineId == "card_wound_severe") == 1 &&
                    player.HealthData.WoundLossWeeks == 24 && player.GetWeeklyWoundLoss() == 3,
                    "闭关只结算一格旧伤，保留过周所得，收功仅新增重伤");
                Check(ReferenceEquals(CultivationMgr.Instance.SettlePractice(stage).Result, result) &&
                    observations.Count == 2 && player.HealthData.WoundLossWeeks == 24, "重读结果不重扣");
                return result;
            }
            finally
            {
                EventMgr.Instance.RemoveEvent(key, scope, observer);
                (definition.OnTimer, definition.OnEnd) = original;
            }
        }

        private static void PracticeSettlement(Npc player, BehaviorCard selected, BehaviorCard other)
        {
            var cultivation = CultivationMgr.Instance;
            var book = player.GetAllSlots().Single();
            var method = CultivationDefineMgr.Instance.Get(book.DefineId);
            var realm = player.PracticeData.CurrentRealm!;
            player.PracticeData.RealmProgress = realm.ProgressRequired;
            // 本例比较开关录制的完整收功结果，SP 超限提前结束另有独立用例。
            player.Stats.AddModifier("SpMax", StatModifier.Override(19, "完整闭关验收"));
            int before = book.CurrentPoint;
            var date = WorldTime.CurrentDate;
            var prepared = cultivation.PreparePractice(player, selected.Id);
            var stage = prepared.Stage ?? throw new InvalidOperationException(prepared.Issue);
            try
            {
                var watch = new PracticeStage();
                Check(watch.Init(stage.Soul.Guid, player, stage.MaxTicks).Success, "同种子闭关副本初始化");
                watch.EnablePresentationRecording(true);
                var expected = watch.Run().Single();
                var unbound = cultivation.SettlePractice(watch);
                Check(unbound.Result == null && unbound.Issue.Contains("独立试运行") && watch.Settlement == null,
                    "独立副本不得提交世界结果");

                stage.EnablePresentationRecording(true);
                stage.PreStart();
                stage.Start();
                var early = cultivation.SettlePractice(stage);
                Check(early.Result == null && early.Issue.Contains("尚未完成") && stage.Settlement == null,
                    "闭关未完成不能提前收功");
                stage.Tick();
                stage.DrainPresentationEvents();
                stage.EnablePresentationRecording(false);
                while (!stage.IsFinished) stage.Tick();
                var actual = stage.GetSettlements().Single();
                Check(stage.CurrentTick == stage.MaxTicks && stage.CompletedWeeks == stage.DurationWeeks &&
                    expected.GeneratedManaCount == actual.GeneratedManaCount &&
                    expected.DirectPracticePoints == actual.DirectPracticePoints &&
                    expected.Consumption.SequenceEqual(actual.Consumption) &&
                    expected.GainedWounds.Select(w => (w.DefineId, w.RelativeAnchor))
                        .SequenceEqual(actual.GainedWounds.Select(w => (w.DefineId, w.RelativeAnchor))),
                    "中途关闭录制仍保留完整 Tick、灵元、消耗与伤口");
                Check(book.CurrentPoint == before && selected.UsageCount == 0 && WorldTime.CurrentDate == date,
                    "副本完成尚未提交时不触碰世界");

                var (result, issue) = cultivation.SettlePractice(stage);
                Check(result != null && issue.Length == 0, "完成闭关后可正常收功");
                int after = book.CurrentPoint;
                var rewards = book.GetRewards()!;
                Check(result.BasePoints == CultivationMgr.PracticePerWeek(player.GetWuXing()) * stage.DurationWeeks &&
                    actual.DirectPracticePoints == actual.GeneratedManaCount * 2 &&
                    result.OperationPoints == actual.DirectPracticePoints * 2 &&
                    result.MethodGain == Math.Min(method.MaxPoint - before, result.BasePoints + result.OperationPoints),
                    "地灵根只翻倍实际运转，基础与运转只写入一次");
                Check(after > before && after - before == result.MethodGain && after <= method.MaxPoint &&
                    player.PracticeData.RealmProgress == realm.ProgressRequired && result.RealmGain == 0 &&
                    rewards.Nodes.All(node => rewards.GetSelected(node) == null),
                    "境界已满仍然修炼主功法，节点留给玩家领取");
                Check(ReferenceEquals(cultivation.SettlePractice(stage).Result, result) && book.CurrentPoint == after &&
                    selected.UsageCount == 1 && other.UsageCount == 0 && WorldTime.CurrentDate == date,
                    "重复收功只记录一次选中的行为，未触发世界过周");
            }
            finally
            {
                stage.Cleanup();
                player.Stats.RemoveModifiersBySource("完整闭关验收");
            }
        }

        private static void PracticeSelection()
        {
            var manager = NpcMgr.Instance;
            var template = Basic();
            template.InitCardPlacements.Insert(0, new() { Key = "Ling_XuanSheng", Value = new(2, 1) });
            template.InitGongFa[0] = new() { DefineId = "Ling_XuanRui", CurrentPoint = 100, PlacementIndex = 2 };
            var npc = manager.Assemble(template);
            try
            {
                Check(npc.GetMainGongFa()?.DefineId == "Ling_XuanRui" && npc.GetAllCards().Count ==
                    template.InitCardPlacements.Count + GlobalSettingMgr.Instance!.GetList("InitialCardIds").GetArrayLength(),
                    "模板按显式主功法练功，与功法列表顺序无关，初始卡不重复发放");
                var gold = npc.GetMainGongFa()!;
                var wood = npc.GetAllSlots().Single(method => method.DefineId == "Ling_XuanSheng");
                Check(npc.TrySetPracticeGongFa(null), "清空修炼选择");
                ExpectRejected(npc.SelectMainGongFa(int.MaxValue), "无效主功法无法设置");
                Check(npc.GetNowGongFaData() == null, "正式换装失败保留空选择");
                npc.SelectMainGongFa(gold.Id);
                Check(npc.GetMainGongFa() == gold && npc.GetNowGongFaData() == null, "设置主功法不改独立选择");
                Check(npc.TrySetPracticeGongFa(wood.Id), "单独记录另一册功法");
                npc.SelectMainGongFa(gold.Id);
                Check(npc.GetNowGongFaData() == wood && npc.GetMainGongFa() == gold, "保留记录，修炼仍读已装主功法");
            }
            finally { manager.Remove(npc.Id); }
        }

        private static void ConfiguredShapes()
        {
            var method = BackpackModelTests.RegisterGongFa(PracticePath.Ling,
                new BackpackLevelDefine { Width = 5, Height = 5, MainCardCells = [new(2, 2)] },
                new() { Level = 2, Width = 6, Height = 4, MainCardCells = [new(1, 1)] });
            Check(method.GetBackpackDefinition(1).GetValidCells().Count == 25, "显式方盘");
            var second = ShapeDefineMgr.Instance.Get(method.BackpackLevels.Single().BackpackShape);
            second.Cells.Remove(new(-1, -1));
            var layout = method.GetBackpackDefinition(2);
            Check(layout.GetValidCells().Count == 23 && !layout.ValidCells.Contains(new(0, 0)) &&
                layout.MainCardCells.SequenceEqual([new(1, 1)]), "二级缺角保持原点对齐");
            var wrong = JsonSerializer.Deserialize<CultivationDefine>("""{"ID":"bad","BackpackShape":"Rect5","ScanMode":"TopDown","ScanCenter":{"X":0,"Y":0}}""", JsonOptions)!;
            ExpectInvalid(() => wrong.GetBackpackDefinition(1), "禁止另填圆心", "ScanCenter");

            foreach (var (id, size) in new[] { ("L3", 3), ("Square4", 4), ("L5", 5) })
            {
                var card = JsonSerializer.Deserialize<CardDefine>($$"""
                    { "ID": "shape-{{id}}", "SizeShape": "{{id}}", "keywords": ["Passive"] }
                    """, JsonOptions)!;
                var instance = CardMgr.Instance.InstantiateFromDefine(card);
                Check(instance.GetSize() == size && instance.BaseData.Shape.SequenceEqual(ShapeDefineMgr.Instance.Get(id).Cells),
                    $"正式 {id} 配置解析为独立占格并计入 Size");
                Check(NpcSystemCard.ValidateCard(instance).Success, $"合法卡 {instance.DefineId} 通过校验");
                if (id == "L3")
                {
                    var copy = instance.CreateDataSnapshot();
                    copy.BaseData.ExpansionCells.Add(new(0, 0));
                    ExpectRejected(NpcSystemCard.ValidateCard(copy), "快照中扩展不得覆盖本体", "L3", "扩展格");
                    copy.BaseData.Shape.Clear();
                    Check(instance.BaseData.ExpansionCells.Count == 3 && instance.BaseData.ExpansionCells.Contains(new(0, -2))
                        && instance.GetSize() == 3, "负偏移保留，快照的本体和扩展均与实例隔离");
                }
                instance.BaseData.Shape.Clear();
                instance.BaseData.ExpansionCells.Clear();
                Check(instance.GetSize() == 0 && card.GetShape(out var extra).Count == size &&
                    extra.Count == (id == "L3" ? 3 : 0), "实例占格独立派生，修改实例不污染定义");
                CardMgr.Instance.UnregisterCard(instance.Id);
            }

            var invalid = JsonSerializer.Deserialize<CardDefine>("""{"ID":"invalid-shape"}""", JsonOptions)!;
            ExpectInvalid(() => invalid.GetShape(), "没有配置形状引用被拒绝", "invalid-shape", "SizeShape");
            invalid.SizeShape = "missing-shape";
            ExpectInvalid(() => invalid.GetShape(), "未知形状被拒绝", "invalid-shape", "missing-shape");
            ExpectInvalid(() => invalid.GetShape(id => new ShapeDefine { ID = id, Type = ShapeType.Card, Cells = [] }),
                "空形状被拒绝", "missing-shape", "本体格");
            ExpectInvalid(() => invalid.GetShape(id => new ShapeDefine { ID = id, Type = ShapeType.Card, Cells = [new(0, 0), new(0, 0), new(1, 0)] }),
                "重复格子被拒绝", "missing-shape");
            Check(invalid.GetShape(id => new ShapeDefine { ID = id, Type = ShapeType.Card, Cells = [new(-2, 0)] })
                .Single() == new BackpackCell(-2, 0), "全在一侧且中心为空合法");
            ExpectInvalid(() => invalid.GetShape(id => new ShapeDefine { ID = id, Type = ShapeType.Backpack, Cells = [new(0, 0)] }),
                "背包不能作为卡形", "SizeShape");
            ExpectInvalid(() => invalid.GetShape(id => new ShapeDefine
                { ID = id, Type = ShapeType.Card, Cells = [new(0, 0)], ExpansionCells = [new(0, -1), new(0, -1)] }),
                "重复扩展格被拒绝", "missing-shape", "扩展格");

            var file = Path.GetTempFileName();
            try
            {
                File.WriteAllText(file, """[{"ID":"duplicate"},{"ID":"duplicate"}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "重复形状 ID 被拒绝", "duplicate");
                File.WriteAllText(file, """[{"ID":"untyped","Cells":[{"X":0,"Y":0}]}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "缺少用途", "untyped", "Type");
                File.WriteAllText(file, """[{"ID":"bad","Type":"Backpack","Cells":[{"X":0,"Y":0}],"CellOverrides":[{"X":1,"Y":0,"IsEquipCell":true}]}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "标记落在缺格", "bad", "CellOverrides");
                File.WriteAllText(file, """[{"ID":"empty","Type":"Card","Cells":[]}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "加载拒绝空本体", "empty", "本体格");
                File.WriteAllText(file, """[{"ID":"repeat","Type":"Card","Cells":[{"X":0,"Y":0},{"X":0,"Y":0}]}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "加载拒绝重复本体", "repeat", "重复");
                File.WriteAllText(file, """[{"ID":"overlap","Type":"Card","Cells":[{"X":0,"Y":0}],"ExpansionCells":[{"X":0,"Y":0}]}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "加载拒绝本体与扩展重叠", "overlap", "扩展格");
                File.WriteAllText(file, """[{"ID":"corner","Type":"Card","Cells":[{"X":1,"Y":0},{"X":0,"Y":1}],"ExpansionCells":[{"X":0,"Y":-1}]}]""");
                ShapeDefineMgr.Instance.Load(file);
                var corner = new CardDefine { ID = "corner-test", SizeShape = "corner" };
                Check(corner.GetShape(out var expansion).SequenceEqual([new(1, 0), new(0, 1)]) &&
                    expansion.Single() == new BackpackCell(0, -1), "本体允许空角，扩展不单独归零");
            }
            finally
            {
                File.Delete(file);
                ShapeDefineMgr.Instance.Load();
            }
        }

        private static void ConfiguredShapeBattle()
        {
            var card = CardDefineMgr.Instance.Get("card_jin_slash");
            var old = (card.SizeShape, card.ManaCost);
            var template = Basic();
            template.InitCardPlacements = [new() { Key = "Ling_XuanRui", Value = new(3, 3) }, new() { Key = card.ID, Value = new(2, 1) }];
            try
            {
                card.ManaCost = new() { ["Jin"] = 3 };
                card.SizeShape = "bad-reference";
                ExpectInvalid(() => NpcMgr.Instance.Assemble(template), "卡形引用无效时停止装配", card.ID, "bad-reference");
                card.SizeShape = "L3";
                template.InitCardPlacements[1].Value = new(5, 1);
                Check(NpcMgr.Instance.Assemble(template) == null, "模板装配拒绝异形越界");
                template.InitCardPlacements[1].Value = new(3, 3);
                Check(NpcMgr.Instance.Assemble(template) == null, "模板装配拒绝异形覆盖主功法");
                template.InitCardPlacements[1].Value = new(2, 2);
                var npc = NpcMgr.Instance.Assemble(template);
                var opponent = BackpackModelTests.CreateNpc();
                var scene = new CombatStage();
                scene.Init(7481, [(npc, CombatTeam.TeamA), (opponent, CombatTeam.TeamB)], 100);
                try
                {
                    scene.PreStart();
                    scene.Start();
                    var owner = scene.GetCombatants()[npc.Id];
                    var attack = owner.GetField().Single(c => c.DefineId == card.ID);
                    Check(npc.GetFieldSize() == 4 && owner.Backpack.GetCardCells(attack.Id).SequenceEqual([new(1, 0), new(1, 1), new(2, 1)]),
                        "模板真实装配与战斗使用相同异形占格");
                    owner.Backpack.RemoveMana(int.MaxValue, null, scene.Soul);
                    var notch = new BackpackCell(2, 0);
                    owner.Backpack.PlaceMana(notch, ElementType.Jin);
                    Check(owner.Backpack.TryAssign(notch, attack), "异形缺角可容纳灵元");
                    for (int i = 0; i < 2; i++)
                    {
                        var cell = owner.Backpack.EmptyCells()[^1];
                        owner.Backpack.PlaceMana(cell, ElementType.Jin);
                        Check(owner.Backpack.TryAssign(cell, attack), "3格卡蓄满三枚灵元");
                    }
                    Check(owner.SlideStageCard(attack, StageCardSlideType.Right)
                        && owner.Backpack.GetCardCells(attack.Id).SequenceEqual([new(3, 0), new(3, 1), new(4, 1)]),
                        "整张 L 形按实际占格滑到矩形边缘");
                    for (int i = 0; i < 10; i++) scene.Tick();
                    Check(owner.PendingSlot == null, "跨行卡第一行不会发动");
                    for (int i = 0; i < 10; i++) scene.Tick();
                    Check(owner.PendingSlot?.SourceCard == attack, "跨行卡扫到第二行最后一格才发动");
                }
                finally { scene.Cleanup(); }
            }
            finally { (card.SizeShape, card.ManaCost) = old; }
        }

        private static void CoordinatesAndShapes()
        {
            var position = new BackpackCell(3, 0);
            var equipmentCell = position with { IsEquipCell = true };
            Check(position == equipmentCell && new HashSet<BackpackCell> { equipmentCell }.Contains(position),
                "卡形用同一坐标命中带装备标记的背包格");
            var layout = new NpcBackpackData { Cells = { [(equipmentCell.X, equipmentCell.Y)] = equipmentCell } };
            var snapshot = layout.Clone();
            snapshot.Cells[(3, 0)] = position;
            Check(layout.Cells[(3, 0)].IsEquipCell && !snapshot.Cells[(3, 0)].IsEquipCell,
                "编辑副本改格子标记时原背包保留其标记");
            Check(BackpackCoordinates.ToCell(new(1, 1)) == new BackpackCell(0, 0), "公开(1,1)转换");
            Check(BackpackCoordinates.ToPosition(new(4, 4)) == new BackpackPosition(5, 5), "公开(5,5)转换");
            var npc = NpcMgr.Instance.Assemble(Basic());
            var horizontal = CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "size-three-geometry", SizeShape = "3", Keywords = ["Passive"] });
            npc.GainCard(horizontal);
            npc.PlaceBackpackCard(horizontal.Id, 3, 4);
            Check(npc.GetBackpackCardPosition(horizontal.Id) == new BackpackPosition(3, 4), "装配保存公开坐标");
            Check(horizontal.BaseData.Shape.SequenceEqual(new[] { new BackpackCell(-1, 0), new(0, 0), new(1, 0) }), "三格横条定义");
            Check(npc.GetBackpackPlacements()[horizontal.Id].SequenceEqual(new[] { new BackpackCell(1, 3), new(2, 3), new(3, 3) }), "横条派生占格");
            var before = npc.GetBackpackPlacements()[horizontal.Id].ToList();
            ExpectRejected(npc.PlaceBackpackCard(horizontal.Id, 5, 2), "越界");
            Check(npc.GetBackpackCardPosition(horizontal.Id) == new BackpackPosition(3, 4) && npc.GetBackpackPlacements()[horizontal.Id].SequenceEqual(before), "失败不修改装配与派生索引");
            ExpectRejected(npc.PlaceBackpackCard(horizontal.Id, 0, 4), "公开零坐标");
            ExpectRejected(npc.PlaceBackpackCard(horizontal.Id, 2, 3), "覆盖主功法");
            var one = npc.GainCard("card_jin_slash");
            npc.PlaceBackpackCard(one.Id, 5, 5);
            Check(npc.GetBackpackCardPosition(one.Id) == new BackpackPosition(5, 5), "右下角摆放");
            var corrupt = npc.GetBackpackSnapshot();
            corrupt.PlacedCards.Single(entry => entry.CardId == horizontal.Id).Position = new(4, 4);
            Check(!ValidationMgr.Instance!.Backpack.ValidatePlacements(corrupt, npc.GetStageCardSnapshot()).Success, "非法候选位置");
            Check(npc.GetBackpackCardPosition(horizontal.Id) == new BackpackPosition(3, 4), "布局候选位置独立");
            int registered = CardMgr.Instance.Count;
            ExpectInvalid(() => CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "no-shape", Keywords = ["Passive"] }),
                "无形状引用的卡不能登记", "no-shape", "SizeShape");
            Check(CardMgr.Instance.Count == registered, "形状校验发生在实例登记之前");
            ExpectInvalid(() => CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = "missing-main", SizeShape = "1", Keywords = ["Fixed"]
            }), "登记前拒绝零 Main", "missing-main", "缺少 Main");
            int cardCount = CardMgr.Instance.Count;
            int itemCount = ItemMgr.Instance.Count;
            ExpectInvalid(() => CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = "missing-item-define", SizeShape = "1", DisplayName = "缺定义的物品", Keywords = ["Passive", "Item"]
            }), "创建物品前必须有同 ID 的定义", "缺定义的物品", "missing-item-define", "ItemDefine");
            Check(CardMgr.Instance.Count == cardCount && ItemMgr.Instance.Count == itemCount, "缺定义时不会登记卡或物品");
            ExpectInvalid(() => CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = "two-main", SizeShape = "1", Keywords = ["Active", "FaBao"]
            }), "登记前拒绝多 Main", "two-main", "Active", "FaBao");
            Check(CardMgr.Instance.Count == registered, "主词缺失或冲突的卡不会登记");
            var passive = CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "passive-size-three", SizeShape = "3", Keywords = ["Passive"] });
            Check(NpcSystemCard.ValidateCard(passive).Success, $"合法卡 {passive.DefineId} 通过校验");
            Check(!passive.HasActiveAbility && passive.GetManaCost().Count == 0, "纯被动不强制主动费用");
            var eventOnly = CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "event-fee", SizeShape = "2", Keywords = ["FaBao"], ManaCost = new() { ["Jin"] = 1 } });
            Check(NpcSystemCard.ValidateCard(eventOnly).Success, $"合法卡 {eventOnly.DefineId} 通过校验");
            eventOnly.GetManaCost().Clear();
            ExpectRejected(NpcSystemCard.ValidateCard(eventOnly), "主动卡费用不能为空");
            var badCost = CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = "bad-key", SizeShape = "1", Keywords = ["FaBao"], ManaCost = new() { ["None"] = 1, ["Hou"] = 1 }
            });
            npc.GainCard(badCost);
            ExpectRejected(npc.PlaceBackpackCardInternal(badCost.Id, 0, 1), "摆卡时报告未知费用键", "bad-key", "Hou");
            npc.RemoveCard(badCost);
        }

        private static void InstanceAndSnapshotIsolation()
        {
            var definition = Basic();
            var roundtrip = Copy(definition);
            Check(roundtrip.InitCardPlacements.Count == 3 && roundtrip.InitCardPlacements[1].Key == roundtrip.InitCardPlacements[2].Key, "JSON列表保留重复key");
            var a = NpcMgr.Instance.Assemble(roundtrip);
            var b = NpcMgr.Instance.Assemble(roundtrip);
            var duplicates = a.GetAllCards().Where(c => c.DefineId == "card_jin_slash").ToArray();
            Check(duplicates.Length == 2 && duplicates[0].Id != duplicates[1].Id, "同定义独立实例");
            Check(a.GetBackpackCardPosition(duplicates[0].Id) == new BackpackPosition(1, 1) && a.GetBackpackCardPosition(duplicates[1].Id) == new BackpackPosition(1, 2), "重复key独立位置");
            var sa = StageNpc.CreateStageNpc(a); sa.InitDeck();
            var sb = StageNpc.CreateStageNpc(a); sb.InitDeck();
            var ca = sa.GetField().Single(c => c.Id == duplicates[0].Id);
            var cb = sb.GetField().Single(c => c.Id == duplicates[0].Id);
            var privateLayout = sa.Backpack.GetLayoutSnapshot();
            privateLayout.PlacedCards.Single(entry => entry.CardId == ca.Id).Position = new(5, 5);
            Check(sb.Backpack.GetCardPosition(cb.Id) == new BackpackPosition(1, 1) && a.GetBackpackCardPosition(duplicates[0].Id) == new BackpackPosition(1, 1), "同源战斗布局快照独立");
            a.PlaceBackpackCard(duplicates[0].Id, 5, 1);
            Check(b.GetBackpackCardPosition(b.GetAllCards()[1].Id) == new BackpackPosition(1, 1) && definition.InitCardPlacements[1].Value == new BackpackPosition(1, 1), "装配不改其他NPC或模板");
            var manaCell = sa.Backpack.EmptyCells()[0];
            sa.Backpack.PlaceMana(manaCell, ElementType.Jin); sa.Backpack.TryAssign(manaCell, ca);
            Check(ca.LitCount == 1 && cb.LitCount == 0 && sa.GetField().Single(c => c.Id == duplicates[1].Id).LitCount == 0, "重复实例及同源战斗点亮隔离");
        }

        private static void GeneratedAndPlayerCardSources()
        {
            var generated = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "generated-no-template", InitGongFa = [new() { DefineId = "Ling_XuanRui", CurrentPoint = 100 }] });
            Check(generated.GetAllCards().Count(c => c.DefineId == "Ling_XuanRui") == 1 && generated.GetAllCards().Any(c => c.DefineId == "card_basic_buff_jin"), "非模板功法解锁发牌保留");
            var player = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "player-no-template" }, NpcAssemblySource.Player);
            CultivationMgr.Instance.AddCultivation(player, "Ling_XuanRui", 100);
            var book = player.GetAllSlots().Single(s => s.DefineId == "Ling_XuanRui");
            var rewards = book.GetRewards()!;
            Check(rewards.GetCandidates(0).SequenceEqual(["card_basic_buff_jin"]) && rewards.IsPending(0) && rewards.IsPending(1) &&
                !player.GetAllCards().Any(c => c.DefineId == "card_basic_buff_jin"), "玄锐诀入门时固定卡和亲和均待领");
            Check(book.TryClaimReward(player, 0, "card_basic_buff_jin") && book.TryClaimModifier(player, 1) &&
                player.GetAllCards().Count(c => c.DefineId == "card_basic_buff_jin") == 1, "领取入门奖励后只得到一张锐意术");
            var equipped = generated.GainEquip("card_fabao_jian", "long_sword"); generated.EquipFaBao(equipped.Id); generated.AssignAllToField();
            generated.EquipFaBao(equipped.Id);
            Check(generated.GetAllCards().Count(c => c.Id != equipped.Id && c.ParentCardId == equipped.Id) == equipped.GetEquip().FormList.Count,
                "非模板装备重复装配只复用本件装备的自带招式");
        }

        private static void RejectAndRollback()
        {
            foreach (var scenario in new (string Name, Action<NpcDefine> Change)[]
            {
                ("缺主功法", d => d.MainGongFaId = ""),
                ("主功法无实例", d => d.MainGongFaId = "Ling_XuanYan"),
                ("主功法多实例", d => d.InitCardPlacements.Add(new() { Key = "Ling_XuanRui", Value = new(5, 5) })),
                ("主功法错位", d => d.InitCardPlacements[0].Value = new(1, 5)),
                ("缺坐标", d => d.InitCardPlacements[1].Value = null),
                ("缺定义", d => d.InitCardPlacements[1].Key = "does-not-exist"),
                ("重叠", d => d.InitCardPlacements[1].Value = new(3, 3)),
                ("越界", d => d.InitCardPlacements[1].Value = new(6, 2)),
                ("SP不足", d => d.InitStat["ShenShi"] = 2),
                ("SP超空间", d => d.InitStat["ShenShi"] = 26),
                ("绑定歧义", d => d.InitEquip.Add(new() { CardID = "card_jin_slash", EquipID = "long_sword" })),
                ("绑定序号错误", d => d.InitEquip.Add(new() { CardID = "card_jin_slash", EquipID = "long_sword", PlacementIndex = 1 })),
                ("绑定成功后布局失败", d => { d.InitEquip.Add(new() { CardID = "card_jin_slash", EquipID = "long_sword", PlacementIndex = 2 }); d.InitCardPlacements[2].Value = new(1, 1); })
            })
            {
                var bad = Basic(); scenario.Change(bad);
                var cardIds = CardMgr.Instance.GetAll().Select(c => c.Id).ToHashSet();
                var gongIds = GongFaMgr.Instance.GetAll().Select(c => c.Id).ToHashSet();
                var equipIds = EquipMgr.Instance.GetAll().Select(c => c.Id).ToHashSet();
                var npcIds = NpcMgr.Instance.GetAll().Select(c => c.Id).ToHashSet();
                var registrations = RegistrationCounts();
                Npc result = null;
                try { result = NpcMgr.Instance.Assemble(bad); }
                // 缺定义和无效绑定直接传播原异常，这里只核对装配结果和注册清理。
                catch (InvalidOperationException) { }
                catch (NullReferenceException) when (bad.MainGongFaId.Length == 0 ||
                    bad.InitCardPlacements.Any(entry => !CardDefineMgr.Instance.Contains(entry.Key))) { }
                Check(result == null, "应拒绝 " + scenario.Name);
                Check(cardIds.SetEquals(CardMgr.Instance.GetAll().Select(c => c.Id)) && gongIds.SetEquals(GongFaMgr.Instance.GetAll().Select(c => c.Id)) && equipIds.SetEquals(EquipMgr.Instance.GetAll().Select(c => c.Id)) && npcIds.SetEquals(NpcMgr.Instance.GetAll().Select(c => c.Id)), scenario.Name + "撤销全部全局注册");
                Check(registrations.SequenceEqual(RegistrationCounts()), scenario.Name + "撤销全部NPC和Card子系统注册");
            }
        }

        private static int[] RegistrationCounts() => [NpcMgr.Instance.BioSystem.RegisteredCount, NpcMgr.Instance.HealthSystem.RegisteredCount,
            NpcMgr.Instance.CardSystem.RegisteredCount,
            NpcMgr.Instance.CultivationSystem.RegisteredCount, NpcMgr.Instance.PositionSystem.RegisteredCount,
            NpcMgr.Instance.TraitSystem.RegisteredCount, NpcMgr.Instance.PersonalitySystem.RegisteredCount,
            NpcMgr.Instance.BehaviorSystem.RegisteredCount, BehaviorCardMgr.Instance.Count, CardMgr.Instance.DataSystem.RegisteredCount,
            CardMgr.Instance.GongFaSystem.RegisteredCount, CardMgr.Instance.EquipSystem.RegisteredCount,
            CardMgr.Instance.ItemSystem.RegisteredCount, CardMgr.Instance.WoundSystem.RegisteredCount];

        private static void FormalTemplates()
        {
            Check(CardDefineMgr.Instance.GetAll().All(c => c.GetShape().Count > 0), "所有正式卡引用有效的非空本体形状");
            var initial = GlobalSettingMgr.Instance!.GetList("InitialCardIds").EnumerateArray().Select(item => item.GetString()!).ToArray();
            foreach (var definition in NpcDefineMgr.Instance.GetAll())
            {
                if (definition.IsEmptyLoadout)
                {
                    Check(NpcMgr.Instance.Assemble(definition) == null, definition.ID + "空构筑不能作为试战对手");
                    var actor = NpcMgr.Instance.BirthFixed(definition);
                    var granted = definition.InitialTraits.SelectMany(id => TraitDefineMgr.Instance.Get(id).Cards);
                    Check(actor != null && NpcMgr.Instance.GetById(actor.Id) == actor && actor.GetMainGongFa() == null &&
                        actor.GetFieldIds().Count == 0 && actor.GetReserveIds().Count == 0 && !actor.ValidateBackpackLayout().Success &&
                        actor.GetAllCards().Select(card => card.DefineId).Order().SequenceEqual(initial.Concat(granted).Order()),
                        definition.ID + "空构筑按指定身份入世，只领基础卡和特质授卡，不能直接进战");
                    NpcMgr.Instance.Remove(actor.Id);
                    continue;
                }
                var npc = NpcMgr.Instance.Assemble(definition);
                var layout = npc.GetBackpackSnapshot().ToLevelDefinition();
                var expectedLayout = CultivationDefineMgr.Instance.Get(definition.MainGongFaId).GetBackpackDefinition(1);
                Check(layout.Width == expectedLayout.Width && layout.Height == expectedLayout.Height &&
                    layout.GetValidCells().ToHashSet().SetEquals(expectedLayout.GetValidCells()), definition.ID + "装配空间符合主功法配置");
                var placed = definition.InitCardPlacements.Select(entry => entry.Key).ToArray();
                Check(npc.GetAllCards().Select(card => card.DefineId).Order().SequenceEqual(placed.Concat(initial).Order())
                    && npc.GetStageCardSnapshot().AllCards.Select(card => card.DefineId).SequenceEqual(placed)
                    && npc.GetReserveIds().Count == 0, definition.ID + "初始卡进入持有栏，只有模板显式卡进入本场");
                var combat = StageNpc.CreateStageNpc(npc); combat.InitDeck();
                Check(combat.Backpack.Width == expectedLayout.Width && combat.Backpack.Height == expectedLayout.Height &&
                    combat.Backpack.GetCardCells(combat.Backpack.MainCardId).ToHashSet().SetEquals(expectedLayout.MainCardCells),
                    definition.ID + "战斗空间和主功法占格符合配置");
                Check(combat.GetField().Count == definition.InitCardPlacements.Count, definition.ID + "无需辅助布置的真实战斗快照");
                if (definition.ID == "test_npc_a")
                {
                    var sword = combat.GetField().Single(c => c.DefineId == "card_fabao_jian");
                    var forms = combat.GetField().Where(c => c.Id != sword.Id && c.ParentCardId == sword.Id).ToArray();
                    var requiredForms = EquipDefineMgr.Instance.Get("long_sword").FormListBase;
                    Check(forms.Select(c => c.DefineId).OrderBy(id => id, StringComparer.Ordinal)
                        .SequenceEqual(requiredForms.OrderBy(id => id, StringComparer.Ordinal)), "示例武修的长剑招式全部绑定到同一装备实例");
                }
                Check(combat.Backpack.FindPlacements(BackpackCoordinates.HorizontalShape(2)).Any(),
                    definition.ID + "保留完整两格伤口位置");
                Console.WriteLine($"TEMPLATE_LAYOUT_OK id={definition.ID} cards={combat.GetField().Count} sp={npc.GetFieldSize()}/{npc.GetSpMax()} cells={layout.GetValidCells().Count}");
            }
        }

        private static void PathModifiers()
        {
            var manager = NpcMgr.Instance;
            var warrior = manager.Assemble(NpcDefineMgr.Instance.Get("test_npc_a"));
            var spiritualTemplate = Basic();
            spiritualTemplate.InitRealmId = "ling_qi_refining";
            var spirit = manager.Assemble(spiritualTemplate);
            spirit.PracticeData.RealmProgress = 600;
            var wolf = manager.Assemble(NpcDefineMgr.Instance.Get("monster_wolf_0"));
            Check(wolf.PracticeData.CurrentRealm == null && warrior.PracticeData.CurrentRealmId == "wu_copper_skin",
                "未入境模板不借主功法定境界，武修按模板出生");
            Check(warrior.GetPath() == PracticePath.Wu && spirit.GetPath() == PracticePath.Ling &&
                wolf.GetPath() == PracticePath.None, "修炼侧读取背包道途，灰狼走公共规则");
            Check(warrior.HasTrait("PracticePath_Wu") && spirit.HasTrait("PracticePath_Ling") &&
                !wolf.HasTrait("PracticePath_Wu") && !wolf.HasTrait("PracticePath_Ling") && !wolf.HasTrait("PracticePath_Hun"),
                "模板装配按背包道途授予对应 Trait");
            Check(StageNpc.CreateStageNpc(warrior).GetStat("ManaDrawCost") == 3 &&
                StageNpc.CreateStageNpc(wolf).GetStat("ManaDrawCost") == 3 &&
                StageNpc.CreateStageNpc(spirit).GetStat("ManaDrawCost") == 6, "灵修常驻 Trait 随角色属性进入战斗");
            var method = spirit.GainCard("wu_stone_body");
            GongFaMgr.Instance.InstantiateFromDefine(method.Id, CultivationDefineMgr.Instance.Get(method.DefineId));
            CultivationMgr.Instance.AddCultivation(spirit, method.DefineId, 1);
            Check(CultivationMgr.Instance.SwitchCultivation(spirit, method.DefineId) &&
                spirit.GetPath() == PracticePath.Ling, "切换正在修炼的功法不改道途");
            var martialTrait = TraitDefineMgr.Instance.Get("PracticePath_Wu");
            int duration = martialTrait.DurationWeeks;
            try
            {
                martialTrait.DurationWeeks = 0;
                int count = CardMgr.Instance.Count;
                Check(manager.Assemble(NpcDefineMgr.Instance.Get("test_npc_a")) == null && CardMgr.Instance.Count == count,
                    "无效道途拒绝装配且不留下新卡牌");
                var previous = spirit.GetStageCardSnapshot().MainGongFaCardId;
                ExpectRejected(spirit.SelectMainGongFa(method.Id), "切换主功法时保留失败原因", "PracticePath_Wu");
                Check(spirit.GetStageCardSnapshot().MainGongFaCardId == previous && spirit.GetPath() == PracticePath.Ling &&
                    spirit.HasTrait("PracticePath_Ling") && !spirit.HasTrait("PracticePath_Wu") && spirit.GetBaseManaDraw() == 6 &&
                    CardMgr.Instance.Count == count, "切换道途失败保留旧背包、灵修特质和属性，不残留新卡牌");
            }
            finally
            {
                martialTrait.DurationWeeks = duration;
            }

            Check(manager.TraitSystem.AddTrait(spirit, "PracticePath_Hun") && manager.TraitSystem.AddTrait(spirit, "brave"),
                "准备多个道途 Trait 和一条普通 Trait");
            spirit.SelectMainGongFa(method.Id);
            Check(spirit.GetPath() == PracticePath.Wu && spirit.GetBackpackSnapshot().EquipmentCells.Any(),
                "切换出战主功法更新同一份角色道途");
            Check(spirit.PracticeData.CurrentRealmId == "ling_qi_refining" && spirit.PracticeData.RealmProgress == 600 &&
                spirit.PracticeData.CurrentRealm!.ProgressRequired == 1000, "更换武修主功法保留练气期修为与上限");
            Check(spirit.HasTrait("PracticePath_Wu") && !spirit.HasTrait("PracticePath_Ling") &&
                !spirit.HasTrait("PracticePath_Hun") && spirit.HasTrait("brave") && spirit.GetBaseManaDraw() == 3,
                "切换武修后清除其他道途 Trait，保留普通 Trait");

            var emptyDraft = manager.CardSystem.GetData(spirit.Id).CloneSelection();
            emptyDraft.MainGongFaCardId = null;
            emptyDraft.Field.Clear();
            emptyDraft.Reserve.Clear();
            emptyDraft.EquippedFaBao.Clear();
            Check(manager.BackpackSystem.SaveDraft(spirit, emptyDraft, new NpcBackpackData(), []).Success &&
                spirit.GetPath() == PracticePath.None && !spirit.HasTrait("PracticePath_Wu") &&
                spirit.PracticeData.CurrentRealmId == "ling_qi_refining" && spirit.PracticeData.RealmProgress == 600,
                "清空主功法撤销道途 Trait，保留修士境界和修为");
        }

        private static void ExpectRejected((bool Success, List<string> Issues) result, string detail, params string[] diagnostic)
        {
            var message = string.Join("、", result.Issues);
            Check(!result.Success && result.Issues.Count > 0 && diagnostic.All(message.Contains), detail + "，实际提示：" + message);
        }

        private static void ExpectInvalid(Action action, string detail, params string[] diagnostic)
        {
            try { action(); }
            catch (InvalidOperationException ex) { Check(diagnostic.All(ex.Message.Contains), detail + "，实际错误：" + ex.Message); return; }
            throw new InvalidOperationException("应拒绝：" + detail);
        }
    }
}
