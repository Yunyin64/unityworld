using System.Collections.ObjectModel;
using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>单次运转独有的空间、灵元和扫描状态。没有世界数据引用。</summary>
    public sealed partial class StageBackpack
    {
        // 独立构盘的调用者仍持有原始数据。各自复制，不能把原装配交给盘面直接修改。
        internal StageBackpack(NpcBackpackData layout, NpcCardData cards, CultivationDefine main)
            : this((layout.Clone(), cards.CloneSelectedCards()), main) { }

        // 正式入场只复制一次。此后只有这一份布局和选牌数据参与本场运转。
        internal static StageBackpack FromNpc(Npc npc)
        {
            var layout = npc.GetBackpackSnapshot();
            var cards = npc.GetStageCardSnapshot(StageCard.CreateFromData);
            return new StageBackpack((layout, cards), NpcSystemBackpack.GetMainDefinition(cards)!);
        }

        private StageBackpack((NpcBackpackData Layout, NpcCardData Cards) snapshot, CultivationDefine main)
        {
            localLayout = snapshot.Layout;
            selectedCards = snapshot.Cards;
            // 候补只复制卡实例，包外的位置和朝向留在入场前配装。
            localLayout.PlacedCards.RemoveAll(entry => !selectedCards.Field.Contains(entry.CardId));
            ScanBatches = BuildScanBatches(localLayout, main, selectedCards.MainGongFaLevel, out var order);
            ScanOrder = order;
            ManaTargetDistance = (source, cells) => cells.Min(c => BackpackCoordinates.Distance(source, c, localLayout.MainOrigin));
            foreach (var (id, cells) in NpcSystemBackpack.GetPlacements(localLayout, selectedCards))
                Occupy(id, cells);
            Mana = new ReadOnlyDictionary<BackpackCell, ElementType>(manaByCell);
            Placements = new ReadOnlyDictionary<int, IReadOnlyList<BackpackCell>>(placementsByCard);
        }
    }
}
