using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class TemplateBackpackTests
{
    private static void TutorialDrops()
    {
        var manager = NpcMgr.Instance;
        var player = PlaneMgr.Instance.MainPlane.SpawnPlayer();
        var train = TrainMgr.Instance.Create(player)!;
        var source = manager.Assemble(Basic())!;
        try
        {
            var items = ItemMgr.Instance;
            Check(items.Drop(source, player).Count == 0, "无物品时功法、行为和法术都不进入掉落池");
            const string fang = "card_monster_langya";
            var stack = source.GainCard(fang, 5);
            var existing = player.GainCard(fang, 2);
            Check(items.Drop(source, player).SequenceEqual([fang]) && stack.GetStack() == 5 && existing.GetStack() == 3,
                "未上场的物品也能掉落，整堆只复制一份，接收方按库存规则补堆");
            const string hide = "card_monster_shoupi";
            var original = source.GainCard(hide);
            var all = items.Drop(source, player, 10);
            Check(all.Order().SequenceEqual(new[] { fang, hide }.Order()) && stack.GetStack() == 5 && existing.GetStack() == 4 &&
                source.GetAllCards().Contains(original) && player.GetAllCards().Single(c => c.DefineId == hide).Id != original.Id,
                "超量请求按持卡数截止，同一张卡只抽一次，原实例不转移");

            Check(player.SelectMainGongFa(player.GetAllSlots().Single().Id).Success, "掉落夹具保存主功法");
            int Units() => player.InventoryData.GetAllItems().Sum(c => c.IsConsume ? c.GetStack() : 1);
            foreach (var winner in new[] { CombatTeam.TeamB, CombatTeam.None, CombatTeam.TeamA })
            {
                var wolf = train.PrepareCombat("monster_wolf_0").Opponent!;
                var pool = wolf.InventoryData.GetAllItems().Select(c => c.DefineId).Order().ToArray();
                Check(pool.SequenceEqual(new[] { fang, hide, "card_monster_shouxue", "card_monster_meat" }.Order()),
                    "狼妖物品只有四种材料，利爪和招式不掉落");
                int before = Units();
                // 固定首帧双方状态，只检验培养按实际胜负发奖，保留下方完整实战用例。
                var run = train.StartCombat(wolf, stage =>
                {
                    if (stage.CurrentTick != 0) return;
                    foreach (var npc in stage.GetCombatants().Values)
                        if (npc.Team != winner) npc.Status = CombatantStatus.Defeated;
                });
                int expected = winner == CombatTeam.TeamA ? 1 : 0;
                Check(run.Result?.GetValue<CombatTeam>("WinnerTeam") == winner && run.Drops.Count == expected &&
                    run.Drops.All(id => pool.Contains(id)) && Units() == before + expected &&
                    train.Opponent == null && !manager.CardSystem.Contains(wolf.Id),
                    "仅获胜复制一件，失败或平局无掉落，返回前已清理对手");
                Check(train.StartCombat(wolf).Result == null && Units() == before + expected, "重复提交不增加物品份数");
            }
        }
        finally
        {
            manager.Remove(source.Id);
            TrainMgr.Instance.Finish(train.Id);
            manager.Remove(player.Id);
        }
    }

    private static void TutorialCombat()
    {
        var manager = NpcMgr.Instance;
        var trains = TrainMgr.Instance;
        var player = PlaneMgr.Instance.MainPlane.SpawnPlayer();
        var today = WorldTime.CurrentDate;
        var start = new WorldDate(0);
        var train = trains.Create(player, start, "opening");
        try
        {
            var actions = BehaviorMgr.Instance;
            var explore = actions.GetCards(player.Id).Single(card => card.DefineId == "Behavior_explore");
            var duplicate = actions.GiveCard(player.Id, "Behavior_explore");
            var practice = actions.GetCards(player.Id).Single(card => card.DefineId == "Behavior_practice");
            var stories = StoryMgr.Instance;
            Check(train.Explore(practice.Id, start).StoryId == null, "修炼牌不能替代本次探索");
            Npc Encounter(int number)
            {
                // 三种战斗清理路径各用独立的培养轮次。持卡保留，次数累计。
                if (number > 1)
                {
                    trains.Finish(train.Id);
                    train = trains.Create(player, start, "opening");
                }
                Check(train.Explore(explore.Id, start).StoryId == "tutorial_wolf" &&
                    explore.UsageCount == number && train.ElapsedWeeks == 4, "触发事件时已记四周和一次探索");
                var prompt = stories.GetPending(player);
                var answer = stories.TryChooseOption(player, prompt, prompt.Options.Single().Id);
                Check(answer.Accepted && !stories.TryChooseOption(player, prompt, "tutorial_wolf_fight").Accepted &&
                    stories.GetPending(player) == null && explore.UsageCount == number, "只有一次有效迎战，不重复记账");
                return answer.Opponent ?? throw new InvalidOperationException(answer.Issue);
            }
            var first = Encounter(1);
            Check(ReferenceEquals(train.Opponent, first) && manager.GetById(first.Id) == null && manager.CardSystem.Contains(first.Id) &&
                !CombatMgr.Instance.combatScenes.Any(), "只组装临时灰狼，不加入世界或提前开战");
            var firstCards = first.GetAllCardIds().ToArray();
            train.CloseCombat(first);
            Check(train.Opponent == null && !manager.CardSystem.Contains(first.Id) && firstCards.All(id => CardMgr.Instance.GetById(id) == null) &&
                explore.UsageCount == 1 && train.ElapsedWeeks == 4 && stories.KarmaCount(player.Id) == 0,
                "销毁准备页释放临时持卡，保留已提交探索，未战斗不追加简章");

            var wolf = Encounter(2);
            train.CloseCombat(first);
            int frames = 0;
            var invalid = train.StartCombat(wolf, _ => frames++);
            Check(invalid.Result == null && invalid.Drops.Count == 0 && invalid.Issue.Length > 0 && frames == 0 && explore.UsageCount == 2 &&
                manager.CardSystem.Contains(wolf.Id) && train.Explore(duplicate.Id, train.CurrentDate).StoryId == null,
                "空丹田不能进战，整备和过期关闭通知不更换本次对手");
            Check(train.StartCombat(first).Result == null && ReferenceEquals(train.Opponent, wolf) &&
                train.PrepareCombat("monster_wolf_0").Opponent == null && ReferenceEquals(train.Opponent, wolf),
                "旧准备页不能开战，新请求不能覆盖当前对手");
            var book = player.GetAllSlots().Single();
            Check(player.SelectMainGongFa(book.Id).Success, "准备期间保存主功法");
            Check(CultivationMgr.Instance.PreparePractice(player, practice.Id).Stage == null,
                "战前整备期间不能另开闭关");
            var before = player.GetAllCardIds().ToHashSet();
            var interrupted = wolf;
            ExpectInvalid(() => train.StartCombat(interrupted,
                _ => throw new InvalidOperationException("中断录制")), "录制失败应向调用方报告", "中断录制");
            Check(train.Opponent == null && !manager.CardSystem.Contains(interrupted.Id) && !CombatMgr.Instance.combatScenes.Any() &&
                explore.UsageCount == 2 && before.SetEquals(player.GetAllCardIds()) && stories.KarmaCount(player.Id) == 0,
                "录制中断立即清理，没有提交半场战斗或追加简章");
            wolf = Encounter(3);
            Check(wolf.Id != interrupted.Id, "独立轮次重新探索使用新的临时对手");
            Check(actions.RemoveCard(player.Id, explore.Id) && actions.GetCard(player.Id, explore.Id) == null &&
                ReferenceEquals(train.Opponent, wolf), "探索已完成，移除原卡不会改变待战对手");
            before = player.GetAllCardIds().ToHashSet();
            var wolfCards = wolf.GetAllCardIds().ToArray();
            int level = book.CurrentPoint, realm = player.PracticeData.RealmProgress;
            int limit = (int)GlobalSettingMgr.Instance.GetNumber("CombatMaxTicks");
            bool finalFrame = false;

            // 在独立夹具里固定一处新伤。正式玩法从战斗自然产生，不在结果页补发。
            bool inflicted = false;
            var listener = new DelegateEventListener((_, _, value) =>
            {
                if (inflicted || value is not APIContext context || context.Caster?.Id != player.Id) return;
                inflicted = true;
                context.Caster.AddWound("card_wound_stab");
            });
            CombatResult result;
            IReadOnlyList<string> drops;
            EventMgr.Instance.RegisterEvent("tutorial-combat-test", "OnRoundStart", ScopeKey.Global, listener);
            try
            {
                var run = train.StartCombat(wolf, stage =>
                {
                    if (stage.CurrentTick == 0)
                        Check(train.StartCombat(wolf).Result == null && ReferenceEquals(train.Opponent, wolf),
                            "录制期间再次开战不创建副本，也不释放正在使用的对手");
                    Check(stage.CurrentTick == frames++ && stage.MaxTicks == limit &&
                        stage.GetCombatants()[player.Id].Backpack.MainCardId == book.Id &&
                        stage.GetCombatants().ContainsKey(wolf.Id), "从实际双方录制开场和每个完整 Tick");
                    Check(manager.CardSystem.Contains(wolf.Id) && explore.UsageCount == 3 &&
                        CombatMgr.Instance.combatScenes[player.Id] == stage, "录完之前仍在同一场，未提前提交");
                    stage.DrainPresentationEvents();
                    finalFrame = stage.IsFinished;
                });
                result = run.Result ?? throw new InvalidOperationException(run.Issue);
                drops = run.Drops;
            }
            finally { EventMgr.Instance.RemoveEvent("OnRoundStart", ScopeKey.Global, listener); }

            var self = result.Get<List<CombatantResult>>("Combatants").Single(side => side.NpcId == player.Id);
            Check(finalFrame && frames == result.GetValue<int>("TotalTicks") + 1 && !CombatMgr.Instance.combatScenes.Any(),
                "返回前已取得末帧并注销本场");
            Check(train.Opponent == null && !manager.CardSystem.Contains(wolf.Id) && !manager.BioSystem.Contains(wolf.Id) &&
                wolfCards.All(id => CardMgr.Instance.GetById(id) == null && BehaviorCardMgr.Instance.GetById(id) == null) &&
                actions.GetCards(wolf.Id).Count == 0, "未播放时已立即清理敌人的系统、卡牌和行为");
            var gained = player.GetAllCards().Where(card => !before.Contains(card.Id)).ToArray();
            Check(inflicted && gained.Any(card => card.DefineId == "card_wound_stab") &&
                gained.All(card => (card.IsWound || card.IsItem) && !card.IsTemp) &&
                gained.Where(c => c.IsWound).Select(c => c.DefineId).Order().SequenceEqual(self.GainedWounds.Select(w => w.DefineId).Order()),
                "常驻新伤如实带回，没有临时伤势或重复入库");
            Check(drops.Count == (result.GetValue<CombatTeam>("WinnerTeam") == CombatTeam.TeamA ? 1 : 0) &&
                gained.Where(c => c.IsItem).Select(c => c.DefineId).SequenceEqual(drops), "实际新增物品与战后记录一致");
            Check(train.StartCombat(wolf).Result == null &&
                explore.UsageCount == 3 && duplicate.UsageCount == 0 && practice.UsageCount == 0 &&
                train.ElapsedWeeks == 4 && WorldTime.CurrentDate == today &&
                book.CurrentPoint == level && player.PracticeData.RealmProgress == realm,
                "重复开战不再写入，战斗不消耗周数、不产生修炼奖励");

            Check(stories.KarmaCount(player.Id) == 1 && stories.GetPending(player) == null && player.GetAllSlots().Count == 1,
                "战后只将简章加入本人劫缘池，尚未阅读或授书");
            Check(train.Explore(duplicate.Id, train.CurrentDate).StoryId == "tutorial_ling_admission" &&
                train.ElapsedWeeks == 8 && duplicate.UsageCount == 1 && player.GetAllSlots().Count == 1,
                "无需先治疗，下一次探索按原规则计时，弹出简章时尚未授书");
            var admission = stories.GetPending(player);
            var choice = admission.Options.Single();
            var original = player.GetAllCardIds().ToHashSet();
            var field = player.GetFieldIds();
            int progress = book.CurrentPoint;
            Check(choice.Text == "收下功法" && stories.TryChooseOption(player, admission, choice.Id).Accepted &&
                !stories.TryChooseOption(player, admission, choice.Id).Accepted && stories.GetPending(player) == null,
                "收下后旧答复失效");
            var books = player.GetAllSlots().Where(b => b.Id != book.Id).ToArray();
            Check(books.Select(b => b.DefineId).SequenceEqual(["Ling_XuanRui", "Ling_XuanSheng", "Ling_XuanHai", "Ling_XuanYan", "Ling_XuanDe"]) &&
                books.All(b => b.CurrentPoint == 0 && CardMgr.Instance.GetById(b.Id).DefineId == b.DefineId) &&
                player.GetAllCardIds().Except(original).ToHashSet().SetEquals(books.Select(b => b.Id)) &&
                player.GetMainGongFa()?.Id == book.Id && book.CurrentPoint == progress && field.SequenceEqual(player.GetFieldIds()),
                "五本零进度功法与卡实例同号，不附送节点奖励，原书和构筑不变");
            Check(stories.KarmaCount(player.Id) == 1 && train.ElapsedWeeks == 8 && duplicate.UsageCount == 1,
                "收书只追加强盗，不自动探索或开战");

            foreach (var wound in player.GetAllCards().Where(card => card.IsWound).ToArray())
                player.RemoveCard(wound);
            var elements = new[] { ElementType.Jin, ElementType.Mu, ElementType.Shui, ElementType.Huo, ElementType.Tu };
            foreach (var (method, element) in books.Zip(elements))
                XuanPractice(player, practice, method, element);
            TutorialBandit(player, train, duplicate);
            Check(train.Explore(duplicate.Id, train.CurrentDate).StoryId == null && train.ElapsedWeeks == 12 &&
                duplicate.UsageCount == 2 && WorldTime.CurrentDate == today, "三次遭遇耗尽后不重抽、不再扣周");
        }
        finally
        {
            trains.Finish(train.Id);
            manager.Remove(player.Id);
        }
    }

    private static void TutorialBandit(Npc player, Train train, BehaviorCard explore)
    {
        var stories = StoryMgr.Instance;
        var main = player.GetMainGongFa()!;
        var field = player.GetFieldIds();
        var books = player.GetAllSlots().Select(b => b.Id).ToHashSet();
        Check(train.Explore(explore.Id, train.CurrentDate).StoryId == "tutorial_bandit" &&
            train.ElapsedWeeks == 12 && explore.UsageCount == 2, "收书后再次探索遇到强盗，仍只计四周");
        var prompt = stories.GetPending(player)!;
        var answer = stories.TryChooseOption(player, prompt, "tutorial_bandit_fight");
        var enemy = answer.Opponent ?? throw new InvalidOperationException(answer.Issue);
        var sword = enemy.GetAllCards().Single(c => c.IsEquipCard);
        Check(enemy.GetMainGongFa()?.DefineId == "wu_stone_body" && sword.GetEquip().DefineId == "long_sword" &&
            enemy.GetAllCards().Count(c => c.IsZhaoShi && c.ParentCardId == sword.Id) == 3 &&
            player.GetAllCards().All(c => !c.IsEquipCard), "迎战时长剑和三招只在强盗身上");

        // 固定胜方以验证正式战果交接，不依赖开局修士的随机配卡或战力。
        var battle = train.StartCombat(enemy, stage =>
        {
            if (stage.CurrentTick == 0) stage.GetCombatants()[enemy.Id].Status = CombatantStatus.Defeated;
        });
        var surrender = stories.GetPending(player)!;
        Check(battle.Result?.GetValue<CombatTeam>("WinnerTeam") == CombatTeam.TeamA && battle.Drops.Count == 0 &&
            surrender.StoryId == "tutorial_bandit_surrender" && player.GetAllSlots().Count == books.Count,
            "战胜时进入求饶故事，长剑不走普通物品掉落，尚未收书");
        var reward = player.GetAllCards().Single(c => c.IsEquipCard);
        Check(reward.Id != sword.Id && reward.DefineId == "card_fabao_jian" && reward.GetEquip().DefineId == "long_sword" &&
            player.GetAllCards().All(c => !c.IsZhaoShi) && player.GetBackpackCardPosition(reward.Id) == null,
            "长剑有独立装备实例，交剑时不抢占原有格子或提前授招");
        var option = surrender.Options.Single().Id;
        Check(stories.TryChooseOption(player, surrender, option).Accepted &&
            !stories.TryChooseOption(player, surrender, option).Accepted && stories.GetPending(player) == null,
            "求饶只可答复一次");
        var martial = player.GetAllSlots().Where(b => !books.Contains(b.Id)).ToArray();
        Check(martial.Select(b => b.DefineId).SequenceEqual(
                ["wu_stone_body", "Wu_SuiYuQiangZhan", "Wu_SuiYuQiangCi", "Wu_PingFenQiuSe"]) &&
            martial.All(b => b.CurrentPoint == 0) && player.GetMainGongFa()?.Id == main.Id && field.SequenceEqual(player.GetFieldIds()),
            "获得四本零进度武修功法，原主功法和上场卡不变");
        Check(player.SelectMainGongFa(martial[0].Id).Success && player.PlaceBackpackCard(reward.Id, 3, 1).Success &&
            player.GetAllCards().Where(c => c.IsZhaoShi && c.ParentCardId == reward.Id && player.GetBackpackCardPosition(c.Id).HasValue)
                .Select(c => c.DefineId).SequenceEqual(["card_form_zhan", "card_form_ci", "card_form_ge"]),
            "换上临阵磨枪后，缴来的长剑在装备格中带出斩、刺、格");
    }

    // 使用刚收到的书，试验法术只放进局内副本，不依赖任何节点奖励。
    private static void XuanPractice(Npc player, BehaviorCard practice, GongFa book, ElementType element)
    {
        Check(player.SelectMainGongFa(book.Id).Success, $"{book.DisplayName}可直接装成主功法");
        var stage = new PracticeStage();
        try
        {
            Check(stage.Init(728, player, 1).Success, $"{book.DisplayName}可以闭关");
            stage.BindAction(practice, null, 1, 5, 2m);
            stage.PreStart();
            stage.Start();
            var actor = stage.GetParticipants()[player.Id];
            Check(actor.GetAllModifiers().Any(m => m.DefineId == $"Element_Buff_{element}") &&
                actor.DirectPracticePoints == 0, $"{book.DisplayName}保留轮首增益，增益本身不计分");
            StageCard Add(string id)
            {
                var card = StageCard.CreateFromDefine(CardDefineMgr.Instance.Get(id));
                actor.AddStageCard(card);
                actor.DealFieldChange();
                return card;
            }
            void Cast(string id, int gain, params ElementType[] cost)
            {
                var spell = Add(id);
                long before = actor.DirectPracticePoints;
                bool contest = false;
                spell.ResolveScanEnd(ref contest);
                Check(spell.UseCount == 0 && actor.DirectPracticePoints == before, "缺灵扫描不计分");
                foreach (var mana in cost) Check(spell.TryChargeMana(mana), $"{id}按费用蓄灵");
                spell.ResolveScanEnd(ref contest);
                Check(spell.UseCount == 1 && actor.DirectPracticePoints == before + gain,
                    $"{book.DisplayName}下使用一次{id}应获得{gain}点修为");
            }
            Cast($"card_basic_buff_{element.ToString().ToLowerInvariant()}", 1, element);
            if (book.DefineId == "Ling_XuanYan")
            {
                Add("Ling_XuanSheng");
                Cast("card_ling_lun_zhuan_ling_qi_she_ji", 0, ElementType.Huo);
                Cast("card_ling_lun_zhuan_mu_sheng_huo", 0, ElementType.Mu);
                Cast("card_ling_lun_zhuan_huo_sheng_tu", 1, ElementType.Huo);
                Cast("card_basic_lei_ji", 1, ElementType.Mu, ElementType.Huo);
                stage.TriggerEvent("OnUse", new APIContext { Caster = actor, SourceCard = Add("card_item_yinhuosha") });
                Check(actor.DirectPracticePoints == 3, "火费材料不算法术，副功法也不计分");
            }
            stage.Tick();
            Check(stage.OperationPoints == actor.DirectPracticePoints * 2 && book.CurrentPoint == 0,
                "运转收益统一乘一次速度倍率，局内试运行不写回功法");
        }
        finally { stage.Cleanup(); }
    }
}
