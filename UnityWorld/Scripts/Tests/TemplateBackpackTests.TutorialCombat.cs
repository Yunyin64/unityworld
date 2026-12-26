using UnityWorld.Core;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class TemplateBackpackTests
{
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
                explore.UsageCount == 1 && train.ElapsedWeeks == 4, "销毁准备页释放临时持卡，保留已提交探索");

            var wolf = Encounter(2);
            train.CloseCombat(first);
            int frames = 0;
            var invalid = train.StartCombat(wolf, _ => frames++);
            Check(invalid.Result == null && invalid.Issue.Length > 0 && frames == 0 && explore.UsageCount == 2 &&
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
                explore.UsageCount == 2 && before.SetEquals(player.GetAllCardIds()), "录制中断立即清理，没有提交半场战斗");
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
                gained.All(card => card.IsWound && !card.IsTemp) &&
                gained.Select(card => card.DefineId).Order().SequenceEqual(self.GainedWounds.Select(w => w.DefineId).Order()),
                "常驻新伤如实带回，没有临时伤势、额外战利品或重复入库");
            Check(train.StartCombat(wolf).Result == null &&
                explore.UsageCount == 3 && duplicate.UsageCount == 0 && practice.UsageCount == 0 &&
                train.ElapsedWeeks == 4 && WorldTime.CurrentDate == today &&
                book.CurrentPoint == level && player.PracticeData.RealmProgress == realm,
                "重复开战不再写入，战斗不消耗周数、不产生修炼奖励");
        }
        finally
        {
            trains.Finish(train.Id);
            manager.Remove(player.Id);
        }
    }
}
