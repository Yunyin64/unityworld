using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests
{
    public static partial class BackpackModelTests
    {
        // 布局与扫描测试可以直接从数据创建背包，正式战斗通过 StageNpc 创建。
        internal static (bool Success, List<string> Issues) TryCreateBackpack(NpcBackpackData layout, NpcCardData cards,
            out StageBackpack backpack)
        {
            var result = ValidationMgr.Instance!.Backpack.ValidatePlacements(layout, cards);
            backpack = result.Success ? new StageBackpack(layout, cards, NpcSystemBackpack.GetMainDefinition(cards)) : null;
            return result;
        }

        private static void PreparationPlacement()
        {
            var shared = CreateNpc();
            var hollow = shared.GainCard("bp_soul_reserve_pair");
            hollow.BaseData.Shape = [new(-1, 0), new(1, 0)];
            var inside = shared.GainCard("bp_focus");
            Check(shared.PlaceBackpackCard(hollow.Id, 3, 2).Success && shared.PlaceBackpackCard(inside.Id, 3, 2).Success &&
                shared.GetBackpackCardPosition(hollow.Id) == shared.GetBackpackCardPosition(inside.Id) &&
                shared.GetBackpackPlacements()[hollow.Id].Count == 2, "空心不占格，同中心两实例独立");
            var composed = new NpcBackpackData();
            NpcSystemBackpack.ComposeSpace(composed, new() { Width = 1, Height = 1, ValidCells = [new(0, 0)], MainCardCells = [new(0, 0)] },
                [([new(1, 0)], [new(2, 0)])]);
            var field = composed.Cells.Values.ToHashSet();
            var validation = new NpcBackpackValidation();
            var single = new HashSet<BackpackCell> { new(2, 2) };
            Check(Enumerable.Range(0, 6).All(i => validation.ValidatePreparationPlacement(single,
                [BackpackCoordinates.Neighbor(new(2, 2), i)]).Success), "六侧均可贴边备战");
            Check(validation.ValidatePreparationPlacement(new HashSet<BackpackCell> { new(2, 3) }, [new(1, 2)], new(0, 1)).Success,
                "向上扩包后按原主包判断左上共边");
            Check(validation.ValidatePreparationPlacement(field, [new(3, 0), new(4, 0)]).Success, "两格牌可以贴着本命扩展格");
            Check(validation.ValidatePreparationPlacement(field, [new(1, 1)]).Success, "本命物本体也计入真实背包");
            Check(!validation.ValidatePreparationPlacement(field, [new(3, 1)]).Success, "与最近扩展格相隔两步不能备战");
            Check(!validation.ValidatePreparationPlacement(field, [new(4, 0), new(5, 0)]).Success, "隔一格不能备战");
            Check(!validation.ValidatePreparationPlacement(field, [new(2, 0), new(3, 0)]).Success, "压住本命扩展格不能备战");
            BackpackCell[] corner = [new(0, 0), new(1, 0), new(1, 1)];
            var unrotated = BackpackCoordinates.GetCells(new(5, 1), corner);
            var rotated = BackpackCoordinates.GetCells(new(5, 1),
                BackpackCoordinates.Rotate(corner, corner, BackpackRotation.Clockwise180));
            Check(!validation.ValidatePreparationPlacement(field, unrotated).Success &&
                validation.ValidatePreparationPlacement(field, rotated).Success,
                "异形卡在同一锚点转过 180 度后才有一格共边");

            var npc = CreateNpc();
            var reserve = npc.GainCard("bp_attack");
            var other = npc.GainCard("bp_attack");
            var layout = npc.GetBackpackSnapshot();
            var cards = NpcMgr.Instance.CardSystem.GetData(npc.Id).CloneSelection();
            var outside = new BackpackPosition(0, 1);
            cards.Reserve.Add(reserve.Id);
            NpcSystemBackpack.SetPosition(layout, reserve, outside);
            Check(NpcMgr.Instance.BackpackSystem.SaveDraft(npc, cards, layout, []).Success, "可保存完整贴边的备战卡");
            var changed = layout.Clone();
            var method = NpcSystemBackpack.GetMainDefinition(cards);
            method.ScanMode = BackpackScanMode.LeftToRight;
            Check(NpcSystemBackpack.GetMainDefinition(npc.GetStageCardSnapshot()).ScanMode == BackpackScanMode.LeftToRight,
                "扫法直接读取出战主功法定义");
            method.ScanMode = BackpackScanMode.Outward;
            Check(changed.ToLevelDefinition(main: method).ScanCenter == changed.MainCardCells.Single(), "切到扩圈时直接采用单格主功法的位置");
            method.ScanMode = BackpackScanMode.TopDown;
            changed.Cells[(0, 1)] = changed.Cells[(0, 1)] with { IsEquipCell = true };
            Check(!NpcMgr.Instance.BackpackSystem.SaveDraft(npc, cards, changed, []).Success &&
                !npc.GetBackpackSnapshot().EquipmentCells.Any(), "拒绝伪造装备格并保留原布局");
            cards.Reserve.Add(other.Id);
            NpcSystemBackpack.SetPosition(layout, other, new(-1, 1));
            Check(!NpcMgr.Instance.BackpackSystem.SaveDraft(npc, cards, layout, []).Success, "只贴另一张备战卡也不能保存");
            NpcSystemBackpack.SetPosition(layout, other, outside);
            npc.Stats.SetBase("SpMax", 100);
            var invalid = NpcMgr.Instance.BackpackSystem.SaveDraft(npc, cards, layout, []);
            Check(!invalid.Success && invalid.Issues.Any(issue => issue.Contains("重叠")) &&
                invalid.Issues.Any(issue => issue.Contains("SP")) && npc.GetReserveIds().SequenceEqual([reserve.Id]) &&
                npc.GetBackpackSnapshot().GetPosition(reserve.Id) == outside,
                "一次返回备战重叠与 SP 问题，保存失败保留原布局");
        }

        private static void LoadoutDoesNotApplyAuras()
        {
            var owner = CreateNpc();
            var opponent = CreateNpc();
            var fire = owner.Stats.GetReadOnly("AffinityHuo");
            var targetFire = opponent.Stats.GetReadOnly("AffinityHuo");
            Check(owner.PlaceBackpackCard(owner.GainCard("card_item_chu_ling_jie").Id, 2, 1).Success &&
                owner.PlaceBackpackCard(owner.GainCard("card_item_gan_qi_huan").Id, 3, 1).Success &&
                owner.PlaceBackpackCard(owner.GainCard("card_item_suo_huo_yin").Id, 4, 1).Success &&
                opponent.PlaceBackpackCard(opponent.GainCard("card_item_ling_zhu_huo").Id, 2, 1).Success,
                "双方装配自身与对手光环");
            Check(owner.Stats.GetReadOnly("MpMax") == 30 && owner.Stats.GetReadOnly("QiGan") == 10 &&
                owner.Stats.GetReadOnly("AffinityHuo") == fire && opponent.Stats.GetReadOnly("AffinityHuo") == targetFire,
                "战前装配不提前结算自身或对手光环");
        }

        private static void CombatLoadValidatesPlacement()
        {
            PreparationPlacement();
            LoadoutDoesNotApplyAuras();
            var npc = CreateNpc();
            var charge = npc.GainCard("bp_charge");
            npc.PlaceBackpackCard(charge.Id, 4, 3, BackpackRotation.Clockwise60);
            var attack = Place(npc, "bp_attack", 1, 1);
            var reserve = npc.GainCard("bp_attack");
            var other = npc.GainCard("bp_attack");
            var preparedLayout = npc.GetBackpackSnapshot();
            var preparedCards = NpcMgr.Instance.CardSystem.GetData(npc.Id).CloneSelection();
            preparedCards.Reserve.Add(reserve.Id);
            NpcSystemBackpack.SetPosition(preparedLayout, reserve, new(0, 1), BackpackRotation.Clockwise60);
            Check(NpcMgr.Instance.BackpackSystem.SaveDraft(npc, preparedCards, preparedLayout, []).Success, "可保存完整贴边的备战卡");
            var cards = npc.GetStageCardSnapshot();
            var layout = npc.GetBackpackSnapshot();
            Check(layout.GetPosition(reserve.Id) == new BackpackPosition(0, 1) &&
                layout.GetRotation(reserve.Id) == BackpackRotation.Clockwise60, "原配装保留备战卡的位置和朝向");
            Check(TryCreateBackpack(layout, cards, out var combat).Success, "有效快照能建立战斗背包");
            Check(combat.ScanOrder.Count == layout.Cells.Count && !combat.ScanOrder.ContainsKey(new(-1, 0)),
                "备战区不进入本轮扫描表");
            Check(combat.GetCardCells(charge.Id).SequenceEqual([new BackpackCell(2, 1), new(3, 2), new(3, 3)]) &&
                combat.GetCardPosition(reserve.Id) == null && combat.GetCardCells(reserve.Id).Count == 0,
                "战斗按原生坐标还原场上卡，贴边候补没有锚点或占格");
            Check(cards.Reserve.SequenceEqual([reserve.Id]) && cards.Field.Contains(attack.Id) &&
                !cards.AllCardIds.Contains(other.Id) && combat.GetCardRotation(reserve.Id) == null,
                "保存按实例带入开局候补，候补没有朝向，同名卡栏实例留在战外");

            // 直接送入篡改的快照，验证战斗独立拒绝编辑端没有拦下的非法摆放。
            var position = layout.PlacedCards.Single(entry => entry.CardId == attack.Id);
            position.Position = new BackpackPosition(3, 2);
            Check(!TryCreateBackpack(layout, cards, out _).Success, "战斗读入碰撞布局返回失败");
            position.Position = new BackpackPosition(layout.Width + 1, 1);
            Check(!TryCreateBackpack(layout, cards, out _).Success, "战斗读入越界布局返回失败");
            Check(npc.GetBackpackCardPosition(attack.Id) == new BackpackPosition(2, 2) &&
                combat.GetCardCells(attack.Id).SequenceEqual([new BackpackCell(1, 1)]),
                "外部快照篡改不影响角色或已经建立的战斗");
        }
    }
}
