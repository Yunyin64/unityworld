using System.Collections.ObjectModel;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain.Combat
{
    /// <summary>单场战斗独有的空间、灵元和扫描状态。没有世界数据引用。</summary>
    public sealed partial class CombatBackpack
    {
        // 进战前已经校验配装，构造阶段只复制本场需要的数据。
        internal CombatBackpack(NpcBackpackData layout, NpcCardData cards)
        {
            // 空间和卡牌选择分别复制；构造期间也不依赖世界功法管理器。
            _layout = layout.Clone();
            _cardData = cards.CloneSelectedCards();
            // 候补只复制卡实例，包外的位置和朝向留在战前配装。
            _layout.PlacedCards.RemoveAll(entry => !_cardData.Field.Contains(entry.CardId));
            _validCells = _layout.ValidCells.ToHashSet();
            foreach (var (id, cells) in NpcSystemBackpack.GetPlacements(_layout, _cardData))
            {
                var ordered = cells.OrderBy(c => c.Y).ThenBy(c => c.X).ToArray();
                _placements.Add(id, Array.AsReadOnly(ordered));
                foreach (var cell in ordered) _cardCells.Add(cell, id);
            }
            Mana = new ReadOnlyDictionary<BackpackCell, ElementType>(_mana);
            Placements = new ReadOnlyDictionary<int, IReadOnlyList<BackpackCell>>(_placements);
        }
    }
}
