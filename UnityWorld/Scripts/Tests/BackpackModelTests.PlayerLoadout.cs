using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests
{
    public static partial class BackpackModelTests
    {
        private static void CombatLoadValidatesPlacement()
        {
            var npc = CreateNpc();
            var charge = Place(npc, "bp_charge", 2, 1);
            var attack = Place(npc, "bp_attack", 1, 1);
            var reserve = npc.GainCard("bp_attack");
            npc.AssignToReserve(reserve.Id);
            var cards = npc.GetCombatCardSnapshot();
            var layout = npc.GetBackpackSnapshot();
            var combat = new CombatBackpack(layout, cards);
            Check(combat.GetCardCells(charge.Id).SequenceEqual([new BackpackCell(2, 1), new(2, 2), new(2, 3)]) &&
                combat.GetCardCells(reserve.Id).Count == 0, "战斗按原生坐标还原场上卡，显式候补没有占格");

            // 直接送入篡改的快照，验证战斗独立拒绝编辑端没有拦下的非法摆放。
            var position = layout.PlacedCards.Single(entry => entry.CardId == attack.Id);
            position.Position = new BackpackPosition(3, 2);
            Reject(() => new CombatBackpack(layout, cards), "战斗读入碰撞布局");
            position.Position = new BackpackPosition(layout.Width + 1, 1);
            Reject(() => new CombatBackpack(layout, cards), "战斗读入越界布局");
            Check(npc.GetBackpackCardPosition(attack.Id) == new BackpackPosition(2, 2) &&
                combat.GetCardCells(attack.Id).SequenceEqual([new BackpackCell(1, 1)]),
                "外部快照篡改不影响角色或已经建立的战斗");
        }
    }
}
