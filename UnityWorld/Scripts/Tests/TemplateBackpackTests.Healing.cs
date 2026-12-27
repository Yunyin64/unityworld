using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

public static partial class TemplateBackpackTests
{
    private static void TrainingHeal()
    {
        var player = PlaneMgr.Instance.MainPlane.SpawnPlayer();
        var world = WorldTime.CurrentDate;
        var train = TrainMgr.Instance.Create(player, new WorldDate(0), "opening")!;
        var start = train.CurrentDate;
        var actions = BehaviorMgr.Instance.GetCards(player.Id);
        var heal = actions.Single(c => c.DefineId == "Behavior_heal");
        try
        {
            Check(train.Heal(heal.Id, start).WoundId == null && train.CurrentDate == start && heal.UsageCount == 0,
                "无伤不耗时，不消耗使用次数");
            var layout = NpcMgr.Instance.BackpackSystem.GetData(player.Id);
            var severe = player.GainCard("card_wound_severe");
            layout.PendingWounds.Add(severe.Id, null);
            long health = player.GetHealth();
            Check(HealthMgr.Instance.GetHealWeeks(player) == (0, 12) &&
                train.Heal(heal.Id, start, 1).WoundId == null && train.CurrentDate == start && heal.UsageCount == 0,
                "只有两格伤时拒绝过期的一格疗程，不自动改耗十二周");
            var waiting = player.GainCard("card_wound_stab");
            layout.PendingWounds.Add(waiting.Id, null);
            Check(HealthMgr.Instance.GetHealWeeks(player) == (4, 12) && train.Heal(heal.Id, start).WoundId == null &&
                train.CurrentDate == start && player.GetHealth() == health, "两种伤并存先选疗程，预览不耗周");
            Check(train.Heal(actions.Single(c => c.DefineId == "Behavior_explore").Id, start).WoundId == null,
                "其他行为不能代替闭关疗伤");
            Check(train.Heal(heal.Id, start, 1).WoundId == waiting.Id && train.ElapsedWeeks == 4 && heal.UsageCount == 1 &&
                player.GetHealth() == health - 16 && player.HealthData.WoundLossWeeks == 12 && player.GetWeeklyWoundLoss() == 2 &&
                player.GetMainGongFa() == null && player.GetBackpackSnapshot().PendingWounds.Keys.SequenceEqual([severe.Id]) &&
                CardMgr.Instance.GetById(waiting.Id) == null && player.GetAllCardIds().Contains(severe.Id),
                "空丹田可治待腾位单格伤，重伤原样保留");

            Check(train.Heal(heal.Id, train.CurrentDate).WoundId == severe.Id && train.ElapsedWeeks == 16 &&
                heal.UsageCount == 2 && player.GetHealth() == health - 52 && player.HealthData.WoundLossWeeks == 36 &&
                player.GetWeeklyWoundLoss() == 0 && !player.GetBackpackSnapshot().PendingWounds.ContainsKey(severe.Id),
                "单独两格重伤疗伤十二周，额外折寿二十四周，待腾位记录清除");
            var book = player.GetAllSlots().Single();
            Check(player.SelectMainGongFa(book.Id).Success, "疗伤前保存主功法");
            var wound = player.GainCard("card_wound_stab");
            var free = player.GetBackpackSnapshot().ValidCells.First(cell => !cell.IsMainCard);
            Check(player.PlaceBackpackCardInternal(wound.Id, free.X, free.Y).Success, "单格旧伤占用背包");
            var other = player.GainCard("card_wound_stab");
            NpcMgr.Instance.BackpackSystem.GetData(player.Id).PendingWounds.Add(other.Id, null);
            int progress = book.CurrentPoint, realm = player.PracticeData.RealmProgress;
            Check(train.Heal(heal.Id, start).WoundId == null && train.ElapsedWeeks == 16 && heal.UsageCount == 2,
                "旧日期的重复请求不能再治疗一次");
            var result = train.Heal(heal.Id, train.CurrentDate);
            var candidates = new[] { wound.Id, other.Id };
            Check(result.WoundId is int removed && candidates.Contains(removed) && CardMgr.Instance.GetById(removed) == null &&
                candidates.Count(player.GetAllCardIds().Contains) == 1 && player.GetMainGongFa()?.Id == book.Id &&
                player.ValidateBackpackLayout().Success, "同名的场上和待腾位伤势只移除抽中的实例，自动补位");
            int gain = 4 * CultivationMgr.PracticePerWeek(player.GetWuXing());
            Check(train.ElapsedWeeks == 20 && heal.UsageCount == 3 && WorldTime.CurrentDate == world &&
                book.CurrentPoint == progress + gain && player.PracticeData.RealmProgress == realm + gain,
                "每次仅计四个培养周，正常日常练功，不推进世界");
            int sp = player.GetFieldSize();
            player.Stats.AddModifier("SpMax", StatModifier.Override(sp - 1, "带伤超限"));
            Check(sp > player.GetSpMax(), "末张伤势使当前构筑超过 SP 上限");
            long previousLoss = player.HealthData.WoundLossWeeks;
            Check(train.Heal(heal.Id, train.CurrentDate).WoundId.HasValue && player.GetFieldSize() == sp - 1 &&
                player.HealthData.WoundLossWeeks == previousLoss + 4 && train.ElapsedWeeks == 24 &&
                !player.GetAllCards().Any(c => c.IsWound) && player.GetMainGongFa()?.Id == book.Id,
                "SP 超限仍能疗伤，最后一张场上伤势永久移除，释放 SP，主功法保留");
        }
        finally
        {
            TrainMgr.Instance.Finish(train.Id);
            NpcMgr.Instance.Remove(player.Id);
        }
    }

    private static void HealingCardsInStage()
    {
        foreach (bool combat in new[] { false, true })
        foreach (bool behavior in new[] { false, true })
        {
            var actor = BackpackModelTests.CreateNpc();
            var enemy = BackpackModelTests.CreateNpc();
            actor.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "healing-test"));
            var action = BackpackModelTests.Place(actor, behavior ? "Behavior_heal" : "card_mu_heal_wound", 2, 0);
            var old = BackpackModelTests.Place(actor, "card_wound_stab", 1, 2);
            var severe = BackpackModelTests.Place(actor, "card_wound_severe", 2, 3);
            Stage stage = combat ? new CombatStage() : new PracticeStage();
            try
            {
                var init = stage is CombatStage battle
                    ? battle.Init(95, [(actor, CombatTeam.TeamA), (enemy, CombatTeam.TeamB)], 1)
                    : ((PracticeStage)stage).Init(95, actor, 1);
                Check(init.Success, "疗伤装配夹具入场：" + string.Join("、", init.Issues));
                stage.PreStart();
                stage.Start();
                var owner = stage.GetParticipants()[actor.Id];
                var source = owner.GetField().Single(c => c.Id == action.Id);
                bool contest = false;
                void Charge()
                {
                    Check(source.TryChargeMana(ElementType.Mu) && source.TryChargeMana(ElementType.Mu) &&
                        (!behavior || source.TryChargeMana(ElementType.Jin)), "装配卡按实际费用蓄满");
                }
                Charge();
                source.ResolveScanEnd(ref contest);
                owner.DealFieldChange();
                Check(!contest && source.UseCount == 1 && owner.GetField().All(c => c.Id != old.Id) &&
                    owner.GetField().Any(c => c.Id == severe.Id) && owner.GetReserve().Contains(source) == behavior,
                    "闭关和战斗均治疗单格旧伤，只有闭关疗伤召回自身");
                if (behavior) Check(owner.TryDeploy(source, new BackpackPosition(3, 1)), "重新部署闭关疗伤");
                Charge();
                source.ResolveScanEnd(ref contest);
                Check(source.UseCount == 1 && source.HasActivationResources() && owner.GetField().Contains(source),
                    "只有重伤时保留满灵，不空放或召回");
                owner.AddWound("card_wound_slash");
                owner.DealFieldChange();
                Check(source.UseCount == 1, "获得伤势本身不触发响应发动");
                source.ResolveScanEnd(ref contest);
                owner.DealFieldChange();
                stage.Tick();
                var settlement = stage.GetSettlements().Single(s => s.NpcId == actor.Id);
                Check(source.UseCount == 2 && settlement.GainedWounds.Count == 0 &&
                    StageSettlement.CommitBackpacks([(actor, settlement.Consumption, settlement.GainedWounds)], _ => 0) == "" &&
                    actor.GetBackpackCardPosition(old.Id).HasValue && actor.GetBackpackCardPosition(action.Id).HasValue &&
                    actor.GetAllCards().Count(c => c.IsWound) == 2, "本场新伤已治不带回，旧伤和行为卡原位保留");
            }
            finally
            {
                stage.Cleanup();
                NpcMgr.Instance.Remove(actor.Id);
                NpcMgr.Instance.Remove(enemy.Id);
            }
        }
    }
}
