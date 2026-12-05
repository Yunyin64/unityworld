using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>一张已选入装配的卡及其公开坐标；未完成编辑的条目允许暂缺位置。</summary>
    public sealed class NpcBackpackEntry
    {
        /// <summary>持有卡实例 Id，不是卡定义 Id。</summary>
        public int CardId { get; set; }
        /// <summary>左上角锚点，从 (1,1) 起；候补不进入摆放条目。</summary>
        public BackpackPosition? Position { get; set; }
        /// <summary>相对于初始形状的顺时针旋转次数。</summary>
        public BackpackRotation Rotation { get; set; }
        /// <summary>按行列排序的实际占格，使用背包内部坐标。</summary>
        public List<BackpackCell> OccupiedCells { get; set; } = [];
        /// <summary>复制条目，避免布局编辑修改原配置。</summary>
        public NpcBackpackEntry Clone() => new()
        {
            CardId = CardId, Position = Position, Rotation = Rotation, OccupiedCells = [.. OccupiedCells]
        };
    }

    /// <summary>NPC 的战前装配。只引用持有卡，不保存卡对象、灵元或扫描状态。</summary>
    public class NpcBackpackData : IDomainDataBase
    {
        /// <summary>由当前主功法配置确定的宽度。</summary>
        public int Width { get; set; }
        /// <summary>由当前主功法配置确定的高度。</summary>
        public int Height { get; set; }
        /// <summary>按内部坐标索引的有效格及其用途。</summary>
        public Dictionary<(int X, int Y), BackpackCell> Cells { get; set; } = [];
        /// <summary>由有效格索引投影的坐标。</summary>
        public List<BackpackCell> ValidCells => Cells.Values.ToList();
        /// <summary>由格子标记投影的主功法固定格。</summary>
        public List<BackpackCell> MainCardCells => Cells.Values.Where(cell => cell.IsMainCard).ToList();
        /// <summary>由出战主功法确定的角色道途。</summary>
        public PracticePath Path { get; set; }
        /// <summary>原主包在当前布局内的内部原点。</summary>
        public BackpackCell MainOrigin { get; set; }
        /// <summary>从格子标记取得装备格。</summary>
        public IEnumerable<BackpackCell> EquipmentCells => Cells.Values.Where(cell => cell.IsEquipCell);
        /// <summary>从格子标记取得本命物提供的额外空间。</summary>
        public IEnumerable<BackpackCell> ExpansionCells => Cells.Values.Where(cell => cell.IsExpansionCell);
        /// <summary>卡实例和锚点的摆放条目；Field 等选择标记仍由 NpcCardData 维护。</summary>
        public List<NpcBackpackEntry> PlacedCards { get; set; } = [];
        /// <summary>外围备战卡相对丹田的坐标。库存补量跳过这些已布置的堆。</summary>
        public Dictionary<int, PreparedCard> Preparation { get; set; } = [];

        /// <summary>外围备战卡的朝向和丹田相对坐标。</summary>
        /// <param name="Anchor">相对丹田的外接框锚点。</param>
        /// <param name="Rotation">相对于初始形状的顺时针旋转次数。</param>
        /// <param name="OccupiedCells">相对丹田的实际占格。</param>
        public sealed record PreparedCard(BackpackCell Anchor, BackpackRotation Rotation, IReadOnlyList<BackpackCell> OccupiedCells);
        /// <summary>待自动落位的伤口及其相对主包原点的战末坐标，战末无占格时坐标为空。</summary>
        public Dictionary<int, BackpackCell?> PendingWounds { get; set; } = [];
        /// <summary>查询装配中的锚点；不在场或尚未放置时返回 null。</summary>
        public BackpackPosition? GetPosition(int cardId) => PlacedCards.SingleOrDefault(entry => entry.CardId == cardId)?.Position;
        /// <summary>取得上场摆放朝向。</summary>
        public BackpackRotation? GetRotation(int cardId) => PlacedCards.SingleOrDefault(entry => entry.CardId == cardId)?.Rotation;

        /// <summary>所有集合及条目深复制；战斗和编辑候选不共享世界配置。</summary>
        public NpcBackpackData Clone() => new()
        {
            Width = Width, Height = Height,
            Cells = new(Cells),
            Path = Path, MainOrigin = MainOrigin,
            PlacedCards = PlacedCards.Select(entry => entry.Clone()).ToList(),
            Preparation = Preparation.ToDictionary(pair => pair.Key,
                pair => pair.Value with { OccupiedCells = pair.Value.OccupiedCells.ToArray() }),
            PendingWounds = new(PendingWounds)
        };
        /// <summary>通过领域数据接口复制背包布局</summary>
        IDomainDataBase IDomainDataBase.Clone() => Clone();

        /// <summary>保留背包布局日志入口</summary>
        public void Log()
        {
            
        }

    }

    public partial class Npc
    {
        /// <summary>读取独立的战前装配快照，不复制闲置持有卡。</summary>
        public NpcBackpackData GetBackpackSnapshot() => BackpackData.Clone();
        /// <summary>查询当前上下文的卡位；战斗子类使用本场布局。</summary>
        public BackpackPosition? GetBackpackCardPosition(int cardId) => BackpackData.GetPosition(cardId);
        /// <summary>取得派生的独立占格索引，不允许通过索引修改装配。</summary>
        public Dictionary<int, List<BackpackCell>> GetBackpackPlacements() => NpcSystemBackpack.GetPlacements(BackpackData, CardData);
        /// <summary>显式选择主功法和布局等级，失败保留原配置。</summary>
        public void SelectMainGongFa(int cardId, int level = 1) => NpcMgr.Instance.BackpackSystem.SelectMainGongFa(this, cardId, level);
        /// <summary>使用公开 1 起始坐标摆卡，位置归装配数据。</summary>
        public void PlaceBackpackCard(int cardId, int x, int y, BackpackRotation? rotation = null) =>
            NpcMgr.Instance.BackpackSystem.PlaceCard(this, cardId, new(x, y), rotation: rotation);
        /// <summary>专用几何回归入口，接受内部零起始坐标。</summary>
        public void PlaceBackpackCardInternal(int cardId, int x, int y)
        {
            var position = BackpackCoordinates.ToPosition(new(x, y));
            PlaceBackpackCard(cardId, position.X, position.Y);
        }
        /// <summary>校验已完成的装配，包含装备自带招式和角色 SP。</summary>
        public BackpackLevelDefine ValidateBackpackLayout()
        {
            BackpackValidation.EnsureResidents(BackpackData, CardData);
            BackpackValidation.EnsureEquipmentForms(BackpackData, CardData);
            var layout = BackpackValidation.Validate(BackpackData, CardData);
            BackpackValidation.ValidateCapacity(this, CardData, BackpackData.Cells.Count);
            return layout;
        }

    }
}
