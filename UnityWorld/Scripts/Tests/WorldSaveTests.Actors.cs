using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests;

public static partial class WorldSaveTests
{
    private static Npc PrepareExpandedLayout()
    {
        // 与本命物装配用例共用现行 L3 形状。只在本次模板装配时替换，卡实例保存自己的形状。
        var needle = CardDefineMgr.Instance.Get("card_jin_needle");
        string original = needle.SizeShape;
        try
        {
            needle.SizeShape = "L3";
            var actor = NpcMgr.Instance.Assemble(new NpcDefine
            {
                ID = "save_vital", MainGongFaId = "hun_frost_mind",
                InitStat = new() { ["ShenShi"] = 12, ["QiXue"] = 10, ["QiGan"] = 20, ["TiPo"] = 10 },
                InitCardPlacements =
                [
                    new() { Key = "hun_frost_mind", Value = new(3, 3) },
                    new() { Key = needle.ID, Value = new(7, 3) },
                    new() { Key = "card_jin_slash", Value = new(9, 3) }
                ],
                VitalItemLayout = new() { PlacementIndices = [2] }
            });
            Check(actor != null && NpcMgr.Instance.Add(actor.Id, actor), "准备拼接本命物的独立修士");
            return actor;
        }
        finally { needle.SizeShape = original; }
    }

    private static (int NpcId, Action Verify, Action<PlaneId> Continue) PrepareActors()
    {
        var npcs = NpcMgr.Instance;
        var npc = npcs.Assemble(NpcDefineMgr.Instance.Get("test_npc_a"));
        Check(npc != null && npcs.Add(npc.Id, npc), "准备正式修士及其功法、法宝和招式");
        npc.Stats.SetBase("JiYuan", 10);
        Check(npcs.TraitSystem.AddTrait(npc, "origin_farm_son") && npc.GetJiYuan() == 11, "准备机缘 10 加农户之子 1");
        var gift = TraitDefineMgr.Instance.Get("gift_embroider");
        int originalDuration = gift.DurationWeeks;
        try
        {
            gift.DurationWeeks = 4;
            Check(npcs.TraitSystem.AddTrait(npc, gift.ID), "准备限时授卡特质");
        }
        finally { gift.DurationWeeks = originalDuration; }
        var timed = npcs.TraitSystem.GetTrait(npc.Id, gift.ID);
        TraitMgr.Instance.AdvanceWeek([timed]);
        int giftId = npcs.TraitSystem.GetGrantedCardIds(npc.Id, gift.ID).Single();
        var owned = npcs.CardSystem.GetData(npc.Id);
        // 正式保存前会带着一张待腾位伤经过四个培养周。
        npc.HealthData.AgeWeeks = 1371;
        npc.HealthData.WoundLossWeeks = 6;
        npc.HealthData.ExtensionWeeks = 75;
        var initialHealth = npc.GetHealth();
        npcs.AppearanceSystem.GetData(npc.Id).Height = 172.25f;
        npcs.PersonalitySystem.GetData(npc.Id).Boldness = .625f;
        var cultivation = npcs.CultivationSystem.GetData(npc.Id);
        cultivation.Affinity = new ElementalAffinity { Jin = 9, Huo = 32 };
        cultivation.PracticeData.RealmProgress = 37;
        var soul = npc.Soul;
        soul.NI = 87;
        npc.Soul = soul;
        var sword = owned.AllCards.Single(card => card.DefineId == "card_fabao_jian");
        var form = owned.AllCards.Single(card => card.DefineId == "card_form_zhan");
        var pill = CardDefineMgr.Instance.Get("card_item_jie_gu_dan");
        var first = CardMgr.Instance.InstantiateFromDefine(pill, 3);
        var second = CardMgr.Instance.InstantiateFromDefine(pill, 7);
        first.BaseData.Tags.Add("单独改变");
        first.Stats.AddModifier("AmountMaxAdd", StatModifier.Flat(2, "单卡永久属性"));
        npc.GainCard(first);
        npc.GainCard(second);
        int bookId = owned.MainGongFaCardId.Value;
        GongFaMgr.Instance.GetById(bookId).CurrentPoint = 17;
        var explore = owned.AllCards.First(card => card.DefineId == "Behavior_explore").GetBehaviorCard();
        explore.UsageCount = 4;
        var equipment = EquipMgr.Instance.GetById(sword.Id);
        equipment.Attack += 5;
        npcs.CultivationSystem.GetData(npc.Id).ChoosesCultivationRewards = true;
        float drawCost = npc.Stats.GetReadOnly("ManaDrawCost");
        CultivationMgr.Instance.AddCultivation(npc, "Ling_WuXinLunZhuan", 600);
        var extra = GongFaMgr.Instance.GetAll().Last(book => book.DefineId == "Ling_WuXinLunZhuan");
        var nodes = extra.GetRewards();
        Check(extra.TryClaimReward(npc, 0, nodes.GetCandidates(0).Single()) && extra.TryClaimModifier(npc, 1) &&
            extra.TryClaimReward(npc, 2, nodes.GetCandidates(2).Single()), "准备已领卡、属性与同门槛的一项奖励");
        int lost = extra.GetRewards().GetGrantedCardId(0).Value;
        npc.RemoveCard(CardMgr.Instance.GetById(lost));
        int granted = extra.GetRewards().GetGrantedCardId(2).Value;
        string[] drawn = nodes.GetCandidates(4).ToArray();
        CultivationMgr.Instance.AddCultivation(npc, "Ling_WuXinLunZhuan", 200);
        var removedBook = GongFaMgr.Instance.GetAll().Single(book =>
            book.DefineId == "Ling_WuXinLunZhuan" && book.Id != extra.Id);
        // 原盘已满 SP，腾出一格给两册功法先后使用。
        int spellId = npc.GetAllCards().Single(card => card.DefineId == "card_tu_slow").Id;
        var slot = npc.GetBackpackCardPosition(spellId).Value;
        Check(npc.UnassignCard(spellId).Success && removedBook.TryClaimModifier(npc, 1) &&
            npc.PlaceBackpackCard(removedBook.Id, slot.X, slot.Y).Success &&
            npc.Stats.GetReadOnly("ManaDrawCost") == drawCost + 1, "两册均已领取，仅装备的副功法生效");
        npc.RemoveCard(CardMgr.Instance.GetById(removedBook.Id));
        Check(npc.Stats.GetReadOnly("ManaDrawCost") == drawCost && npc.PlaceBackpackCard(extra.Id, slot.X, slot.Y).Success &&
            npc.Stats.GetReadOnly("ManaDrawCost") == drawCost + 1, "失去一册后换上另一册，保存前仅计一次加成");
        Check(npc.AssignToReserve(first.Id).Success, "接骨丹放入候补");
        var wound = npc.GainCard("card_wound_stab");
        var layout = npcs.BackpackSystem.GetData(npc.Id);
        layout.PendingWounds.Add(wound.Id, new BackpackCell(1, 2));
        var rotated = npc.GetAllCards().First(card => card.DefineId == "card_jin_slash" && layout.GetPosition(card.Id).HasValue);
        NpcSystemBackpack.SetPosition(layout, rotated, layout.GetPosition(rotated.Id).Value, BackpackRotation.Clockwise60);
        var npcCells = npc.GetBackpackPlacements()[rotated.Id];
        int[] order = npc.GetAllCards().Select(card => card.Id).ToArray();
        var extended = PrepareExpandedLayout();
        var expanded = extended.GetBackpackSnapshot();
        var main = PlaneMgr.Instance.MainPlane;
        var from = main.Tiles.Keys.First(tile => main.CanWalk(tile) && tile.Neighbors().Any(main.CanWalk));
        var to = from.Neighbors().First(main.CanWalk);
        npc.Stats.AddModifier("ExploreActionSpeed", StatModifier.Override(50, "存档行程"));
        Check(npcs.PositionSystem.TryPlace(npc.Id, main.Id, from) && npcs.BehaviorSystem.TryStartMove(npc.Id, to),
            "准备相邻两格的行程");
        Check(npcs.BehaviorSystem.AdvanceAction(main, npc.Id, worldWeek: null), "保存前推进半程");
        long birthOrder = npcs.PositionSystem.GetPosition(npc.Id).BirthOrder;
        var timer = new BehaviorStoryEntry { Trigger = BehaviorStoryTrigger.OnTimer, Delay = 1 };
        Check(npcs.BehaviorSystem.AddSecondary(npc.Id, new BehaviorData
        {
            BehaviorId = BehaviorMgr.WorkId, Duration = 8, StoryEntries = [timer]
        }), "准备秒制次要行为");
        npcs.BehaviorSystem.OnTick(npc, 2.5f);
        Check(timer.HasTriggered, "秒制计时器已触发，周行程不随秒推进");

        void Verify()
        {
            var manager = NpcMgr.Instance;
            var actor = manager.GetById(npc.Id);
            var plane = PlaneMgr.Instance.MainPlane;
            var position = manager.PositionSystem.GetPosition(npc.Id);
            Check(plane.ContainsNpc(npc.Id) && position.TileId == from && position.BirthOrder == birthOrder &&
                manager.BehaviorSystem.GetPrimary(npc.Id) is { BehaviorId: BehaviorMgr.MoveId, IsWeeklyManaged: true } route &&
                route.FromTile == from && route.PlaneId == position.PlaneId && position.TargetTile == to &&
                position is { Progress: 50, ProcessedWeeks: 1, MoveState: NpcTypes.MoveState.Walking },
                "行程 50/100、出发格、目标与原入场序号保留");
            Check(manager.PositionSystem.GetPosition(extended.Id) == null &&
                PlaneMgr.Instance.FindPlaneOfNpc(extended.Id) == null &&
                manager.BehaviorSystem.GetSecondaries(npc.Id).Single() is { BehaviorId: BehaviorMgr.WorkId, ElapsedTime: 2.5f } work &&
                work.StoryEntries.Single().HasTriggered, "未落地者不入位面，秒制计时和已经触发的标记保留");
            Check(actor != null && actor != npc && actor.Soul.NI == 87 &&
                actor.AgeWeeks == 1375 && actor.HealthData.ExtensionWeeks == 75 &&
                actor.HealthData.WoundLossWeeks == 10 && actor.GetHealth() == initialHealth - 8 &&
                manager.AppearanceSystem.GetData(npc.Id).Height == 172.25f &&
                manager.PersonalitySystem.GetData(npc.Id).Boldness == .625f &&
                manager.CultivationSystem.GetData(npc.Id).Affinity.Huo == 32 &&
                manager.CultivationSystem.GetData(npc.Id).PracticeData.RealmProgress == 37,
                "按旧号恢复新修士，生理、外观、性格、先天亲和与进度不回到出生值");
            var cards = CardMgr.Instance;
            Check(cards.GetById(wound.Id).WoundData.CardId == wound.Id && actor.GetWeeklyWoundLoss() == 1,
                "读档从实际伤势卡重建附属数据，待腾位的伤只算一次");
            var a = cards.GetById(first.Id);
            var b = cards.GetById(second.Id);
            Check(actor.Stats == StatMgr.Instance.GetBlock(actor, actor.Id) &&
                a.Stats == StatMgr.Instance.GetBlock(a, a.Id) && a.Stats.GetReadOnly("AmountMaxAdd") == 2 &&
                actor.Stats.GetEntry("JiYuan").AddValue == 10 && actor.GetJiYuan() == 11,
                "每个对象只有一个属性块，特质贡献不重复叠加");
            var restoredGift = manager.TraitSystem.GetTrait(actor.Id, gift.ID);
            Check(restoredGift.RemainingWeeks == 3 &&
                ReferenceEquals(restoredGift, manager.TraitSystem.GetData(actor.Id).Traits[gift.ID]) &&
                manager.TraitSystem.GetGrantedCardIds(actor.Id, gift.ID).Single() == giftId &&
                actor.GetAllCards().Count(card => card.Id == giftId) == 1, "限时特质与原授卡共享本局持有表");
            var modifiers = actor.Stats.GetEntry("ManaDrawCost").GetModifiers();
            Check(GongFaMgr.Instance.GetById(removedBook.Id) == null && actor.GetFieldIds().Contains(extra.Id) &&
                actor.Stats.GetReadOnly("ManaDrawCost") == drawCost + 1 &&
                !modifiers.Any(mod => mod.SourceId == $"gongfa:{removedBook.Id}:1") &&
                modifiers.Count(mod => mod.SourceId == $"gongfa:{extra.Id}:1") == 1,
                "读档仅恢复在场副功法的一份加成，已失去的功法不留来源");
            Check(a != b && a != first && a.DefineId == b.DefineId && a.GetStack() == 3 && b.GetStack() == 7 &&
                a.GetTags().Contains("单独改变") && !b.GetTags().Contains("单独改变"), "独立堆数和变化不按定义合并");
            var restoredForm = cards.GetById(form.Id);
            Check(restoredForm.ParentCardId == sword.Id && cards.GetById(sword.Id).ParentCardId == sword.Id &&
                restoredForm.MainKeyword == "Active", "法宝和招式按原卡号关联并通过主词检查");
            Check(GongFaMgr.Instance.GetById(bookId).CurrentPoint == 17 &&
                BehaviorCardMgr.Instance.GetById(explore.Id).UsageCount == 4, "按卡号恢复每册进度与行为次数");
            Check(EquipMgr.Instance.GetById(sword.Id).Attack == equipment.Attack &&
                ItemMgr.Instance.GetById(a.Id).DefineId == a.DefineId &&
                ItemMgr.Instance.GetById(b.Id).Id == b.Id, "装备变化和两个物品实例保留，不重复生成或扣减");
            var saved = GongFaMgr.Instance.GetById(extra.Id).GetRewards();
            Check(saved.GetGrantedCardId(0) == lost && !saved.IsPending(0) && cards.GetById(lost) == null &&
                saved.GetGrantedCardId(2) == granted && cards.GetById(granted).DefineId == saved.GetSelected(2) &&
                saved.IsPending(3) && saved.IsPending(4) && drawn.Length > 0 && saved.GetCandidates(4).SequenceEqual(drawn),
                "失去奖励卡不补发，同门槛另一项仍待领，多选候选顺序不变");
            Check(saved.Modifiers[1].SequenceEqual(nodes.Modifiers[1]) && saved.GetSelected(1) == $"gongfa:{extra.Id}:1" &&
                GongFaMgr.Instance.GetById(extra.Id).GetStatModifiers().SequenceEqual(nodes.Modifiers[1]),
                "属性奖励的原始条目与领取来源均保留");
            var pack = actor.GetBackpackSnapshot();
            Check(actor.GetAllCards().Select(card => card.Id).SequenceEqual(order) &&
                actor.GetAllCards().All(card => ReferenceEquals(card, cards.GetById(card.Id))) &&
                actor.GetMainGongFa().Id == bookId && actor.GetReserveIds().Contains(first.Id) &&
                manager.InventorySystem.GetData(actor.Id).GetAllItems().Contains(a) &&
                BehaviorCardMgr.Instance.GetById(explore.Id).OwnerId == actor.Id,
                "持卡顺序、对象引用、主功法、候补、库存和行为卡持有者一致");
            Check(pack.Center == layout.Center && pack.GetRotation(rotated.Id) == BackpackRotation.Clockwise60 &&
                actor.GetBackpackPlacements()[rotated.Id].SequenceEqual(npcCells) &&
                pack.PendingWounds[wound.Id] == new BackpackCell(1, 2), "恢复占格与朝向，不重新安置待腾位伤势");
            var restoredSpace = manager.GetById(extended.Id).GetBackpackSnapshot();
            Check(restoredSpace.Center == expanded.Center && restoredSpace.MainOrigin == expanded.MainOrigin &&
                restoredSpace.ExpansionCells.Count() == 3 && restoredSpace.ExpansionCells.SequenceEqual(expanded.ExpansionCells),
                "恢复本命物扩展格与原主包中心");
        }
        void Continue(PlaneId subId)
        {
            var manager = NpcMgr.Instance;
            var plane = PlaneMgr.Instance.MainPlane;
            var steps = new List<(int Id, TileId Target, double Progress)>();
            void OnMove(int id, TileId target, double progress, float speed) => steps.Add((id, target, progress));
            manager.BehaviorSystem.MoveProcessed += OnMove;
            try { Check(manager.BehaviorSystem.AdvanceAction(plane, npc.Id, worldWeek: null), "读档后继续原行程"); }
            finally { manager.BehaviorSystem.MoveProcessed -= OnMove; }
            var position = manager.PositionSystem.GetPosition(npc.Id);
            Check(steps.Single() == (npc.Id, to, NpcSystemPosition.AdjacentDistance) &&
                position.TileId == to && position.BirthOrder == birthOrder &&
                manager.BehaviorSystem.GetPrimary(npc.Id) == null &&
                position is { TargetTile: null, Progress: 0, ProcessedWeeks: 0 },
                "读档后只再走 50 即可到达，位面内移动不重新分配序号");
            var sub = PlaneMgr.Instance.GetPlaneById(subId);
            sub.Unseal();
            Check(manager.PositionSystem.TryPlace(extended.Id, subId, sub.Tiles.Keys.First(sub.CanWalk)) &&
                manager.PositionSystem.GetPosition(extended.Id).BirthOrder == 3, "最高序号 2 离场后下一人仍取得 3");
        }
        return (npc.Id, Verify, Continue);
    }
}
