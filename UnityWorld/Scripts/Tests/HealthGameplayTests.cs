using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

/// <summary>在已启动的测试世界验证修士的年龄、余寿和伤势。</summary>
internal static class HealthGameplayTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("健康玩法：" + message);
    }

    internal static void CheckManager()
    {
        Check(WorldMgr._gameplays.OfType<HealthMgr>().Single() == HealthMgr.Instance, "当前世界只有一个健康管理器");
    }

    internal static void Run()
    {
        CheckManager();
        var manager = NpcMgr.Instance;
        int count = manager.HealthSystem.RegisteredCount;
        var player = PlaneMgr.Instance.MainPlane.SpawnPlayer();
        try
        {
            Check(player.IsAlive && player.AgeWeeks == 800 && player.GetHealth() == 14200, "首徒出生即为 16 岁");
            for (int i = 0; i < 3; i++)
            {
                HealthMgr.Instance.Tick(1);
                manager.HealthSystem.OnTick(player, 1);
                var wolf = manager.Assemble(NpcDefineMgr.Instance.Get("monster_wolf_0"));
                Check(wolf.AgeWeeks == 250, "灰狼按自己的模板赋龄");
                manager.Remove(wolf.Id);
            }
            Check(player.AgeWeeks == 800 && player.GetHealth() == 14200 &&
                manager.HealthSystem.RegisteredCount == count + 1, "空跑帧不推进健康，临时对手已注销");
            var train = TrainMgr.Instance.Create(player, new WorldDate(0))!;
            train.AdvanceTo(new WorldDate(50));
            Check(player.AgeWeeks == 850 && player.GetHealth() == 14150, "无伤经过五十周，首徒年满十七岁");
            var first = player.GainCard("card_wound_stab");
            var twin = player.GainCard("card_wound_stab");
            var heavy = player.GainCard("card_wound_severe");
            var layout = manager.BackpackSystem.GetData(player.Id);
            foreach (var injury in new[] { first, twin, heavy }) layout.PendingWounds.Add(injury.Id, null);
            Check(player.GetWeeklyWoundLoss() == 4 && player.GetHealth() == 14150, "两个同名伤与重伤计四格，查数不扣点");
            player.RemoveCard(twin);
            Check(CardMgr.Instance.WoundSystem.GetData(twin.Id) == null && first.WoundData.CardId == first.Id &&
                player.GetWeeklyWoundLoss() == 3, "按卡号清理，其他待腾位伤势仍然计入");
            train.AdvanceTo(new WorldDate(51));
            Check(player.HealthData.WoundLossWeeks == 3 && player.AgeWeeks == 851 && player.GetHealth() == 14146,
                "实际年龄增加一周，另扣三格伤损");
            CheckSupplyDuringPractice(player);
        }
        finally { manager.Remove(player.Id); }
        Check(manager.HealthSystem.RegisteredCount == count, "角色注销不残留健康记录");
    }

    private static void CheckSupplyDuringPractice(Npc player)
    {
        var pill = player.GainCard("card_item_jie_gu_dan", 2);
        var spent = new StageConsumptionResult(pill.Id, 2, 0, 0) { RemoveFromInventory = true };
        var (commit, issue) = StageSettlement.PrepareBackpacks([(player, new[] { spent }, [])], _ => 0);
        Check(commit != null, "耗周前核对份数。" + issue);
        player.GainCard(pill.DefineId, 3);
        Check(pill.GetStack() == 5, "过周时向原堆补入三份");
        commit();
        Check(player.GetAllCardIds().Contains(pill.Id) && pill.GetStack() == 3,
            "收功只扣本场消耗的两份，保留原卡号与新增三份");
        var invalid = StageSettlement.PrepareBackpacks([(player, new[] { spent }, [])], _ => 0);
        Check(invalid.Commit == null && pill.GetStack() == 3, "旧消耗记录失效，耗周前拒绝");
    }

    // 限制在第一帧，指定一次穿刺致伤。伤势仍通过正式战果交付。
    private static int TakeWound(Npc actor)
    {
        var wolf = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get("monster_wolf_0"));
        var participants = new[] { (actor, CombatTeam.TeamA), (wolf, CombatTeam.TeamB) };
        var stage = new CombatStage();
        try
        {
            Check(stage.Init(4711, participants, 1).Success, "首徒与灰狼入场");
            stage.PreStart();
            stage.Start();
            var owner = stage.GetCombatants()[actor.Id];
            owner.Stats.SetBase("TiPo", 8);
            owner.HandleHpZero(new DamageInfo(stage.GetCombatants()[wolf.Id], null, owner, 1, DamageType.Ci));
            owner.DealFieldChange();
            stage.Tick();
            Check(stage.GetResult().CommitToWorld(participants, stage.RandomIndex) == "", "战果交付世界");
        }
        finally
        {
            stage.Cleanup();
            NpcMgr.Instance.Remove(wolf.Id);
        }
        return actor.GetAllCards().Single(c => c.DefineId == "card_wound_stab").Id;
    }

    internal static void RoundTrip(string directory)
    {
        // 只写入存档测试的临时数据目录。读档也从该目录加载同一份药效。
        File.WriteAllText(Path.Combine(directory, "Data", "Item", "test_longevity.json"), """
            [{"ID":"test_longevity","DisplayName":"试验延寿丹","ExtensionWeeks":50}]
            """);
        File.WriteAllText(Path.Combine(directory, "Data", "Card", "test_longevity.json"), """
            [{"ID":"test_longevity","DisplayName":"试验延寿丹","SizeShape":"1","StackMax":3,
              "Keywords":["Active","Item","Pill","Consume"],"ManaCost":{"None":1}}]
            """);
        WorldMgr.Initialize(12345, directory);
        WorldMgr.Start();
        var sect = SectMgr.Instance.Create("opening");
        var actor = PlaneMgr.Instance.MainPlane.SpawnPlayer();
        Check(sect.TryAddMember(actor), "首位修士进入玩家组织");
        var train = sect.StartTraining(actor.Id, "opening")!;
        Check(actor.SelectMainGongFa(actor.GetAllSlots().Single().Id).Success && actor.AgeWeeks == 800 &&
            actor.GetHealth() == 14200, "首徒十六岁开局并装上主功法");
        int wound = TakeWound(actor);
        var at = actor.GetBackpackCardPosition(wound);
        Check(at.HasValue && actor.GetHealth() == 14200 && actor.GetWeeklyWoundLoss() == 1, "战后落位，未耗周不扣点");
        var practice = BehaviorMgr.Instance.GetCards(actor.Id).Single(c => c.DefineId == "Behavior_practice");
        var (result, issue) = BehaviorMgr.Instance.RunPractice(actor, practice.Id);
        Check(result != null && train.ElapsedWeeks == 24 && actor.AgeWeeks == 824 && actor.GetHealth() == 14152 &&
            actor.HealthData.WoundLossWeeks == 24, "带伤闭关二十四周，年龄和伤势各耗二十四点。" + issue);

        int twin = actor.GainCard("card_wound_stab").Id;
        NpcMgr.Instance.BackpackSystem.GetData(actor.Id).PendingWounds.Add(twin, null);
        int pill = actor.GainCard("test_longevity", 2).Id;
        Check(!HealthMgr.Instance.TryUseLongevityPill(actor, -1) && actor.GetHealth() == 14152, "无药不延寿");
        Check(HealthMgr.Instance.TryUseLongevityPill(actor, pill) && actor.GetHealth() == 14202 &&
            actor.GetWeeklyWoundLoss() == 2 && CardMgr.Instance.GetById(pill).GetStack() == 1, "延寿一份，两张伤均保留");
        WorldMgr.Save(directory, "健康", sect.Id, actor.Id, train.Id);
        WorldMgr.End();
        var header = WorldMgr.Load(directory, "健康", directory);
        Check(header.PlayerSectId == sect.Id && header.ActiveNpcId == actor.Id && header.TrainId == train.Id,
            "恢复原组织、受伤成员和培养轮次");
        actor = NpcMgr.Instance.GetById(header.ActiveNpcId.Value);
        train = TrainMgr.Instance.GetById(header.TrainId.Value);
        Check(actor.GetBackpackCardPosition(wound) == at && actor.GetBackpackSnapshot().PendingWounds.ContainsKey(twin) &&
            actor.GetWeeklyWoundLoss() == 2 && actor.AgeWeeks == 824 && actor.GetHealth() == 14202 &&
            actor.InventoryData.GetAllItems().Single(c => c.Id == pill).GetStack() == 1,
            "两张同名伤保留编号和各自位置，读档不重新赋龄、扣点或用药");
        var heal = BehaviorMgr.Instance.GetCards(actor.Id).Single(c => c.DefineId == "Behavior_heal");
        int[] ids = [wound, twin];
        var treated = train.Heal(heal.Id, train.CurrentDate).WoundId;
        Check(treated.HasValue && ids.Contains(treated.Value) && !actor.GetAllCardIds().Contains(treated.Value) &&
            ids.Count(actor.GetAllCardIds().Contains) == 1 && actor.GetWeeklyWoundLoss() == 1 &&
            train.ElapsedWeeks == 28 && actor.AgeWeeks == 828 && actor.HealthData.WoundLossWeeks == 32 &&
            actor.GetHealth() == 14190, "读档后四周仍按两伤计八点伤损，只移除抽中的卡号");
        int progress = actor.PracticeData.RealmProgress;
        Check(HealthMgr.Instance.TryUseLongevityPill(actor, pill) && !actor.GetAllCardIds().Contains(pill) &&
            ItemMgr.Instance.GetById(pill) == null && CardMgr.Instance.GetById(pill) == null &&
            !HealthMgr.Instance.TryUseLongevityPill(actor, pill) && actor.GetHealth() == 14240 &&
            actor.AgeWeeks == 828 && actor.HealthData.WoundLossWeeks == 32 && actor.GetWeeklyWoundLoss() == 1 &&
            actor.PracticeData.RealmProgress == progress, "末份移除且不能重用，年龄、伤损和境界进度不变");
        WorldMgr.End();
    }
}
