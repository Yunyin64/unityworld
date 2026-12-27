using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public sealed partial class StageBackpack
    {
        // 背包状态及只读查询；所有 partial 文件共享这一份状态。
        /// <summary>背包所属的局内角色，供玩法通知和回放记录使用</summary>
        internal StageNpc Owner { get; set; }
        /// <summary>本场备战布局副本</summary>
        private readonly NpcBackpackData localLayout;
        /// <summary>本场选牌数据副本</summary>
        private readonly NpcCardData selectedCards;
        // 仅供所属 StageNpc 的继承查询使用；不会返回世界数据。
        /// <summary>本场背包布局</summary>
        internal NpcBackpackData LayoutData => localLayout;
        /// <summary>本场卡牌与装配选择</summary>
        internal NpcCardData CardData => selectedCards;
        /// <summary>按占格索引的卡牌编号</summary>
        private readonly Dictionary<BackpackCell, int> cardByCell = new();
        /// <summary>按卡牌编号索引的占格</summary>
        private readonly Dictionary<int, IReadOnlyList<BackpackCell>> placementsByCard = new();
        /// <summary>按所在格索引的盘面灵元</summary>
        private readonly Dictionary<BackpackCell, ElementType> manaByCell = new();
        /// <summary>原主包在合成盘的起点，供显示端对齐六边格。</summary>
        public BackpackCell MainOrigin => localLayout.MainOrigin;
        /// <summary>背包矩形边界宽度</summary>
        public int Width => localLayout.Width;
        /// <summary>背包矩形边界高度</summary>
        public int Height => localLayout.Height;
        /// <summary>背包有效格总数</summary>
        public int Capacity => ScanOrder.Count;
        /// <summary>本场装配使用的主功法布局等级。</summary>
        public int MainGongFaLevel => selectedCards.MainGongFaLevel;
        /// <summary>主功法固定卡编号</summary>
        public int MainCardId => selectedCards.MainGongFaCardId!.Value;
        /// <summary>查询卡牌的实际占格是否属于主功法固定格。</summary>
        public bool IsMainCard(int cardId)
        {
            var cells = GetCardCells(cardId);
            return cells.Count > 0 && cells.All(cell => localLayout.Cells[(cell.X, cell.Y)].IsMainCard);
        }
        /// <summary>查询卡牌的实际占格是否属于本命物本体。</summary>
        public bool IsVitalCard(int cardId) => NpcSystemBackpack.IsVitalCard(localLayout, GetCardCells(cardId));
        /// <summary>当前扫描轮次</summary>
        public int Round { get; private set; } = 1;
        /// <summary>本轮按执行顺序排列的批次。下标从 0 起，跳过空圈后与圈号可以不同。</summary>
        public IReadOnlyList<BackpackScanBatch> ScanBatches { get; }
        /// <summary>有效格到全轮访问序号的反查，首格为 0。</summary>
        public IReadOnlyDictionary<BackpackCell, int> ScanOrder { get; }
        /// <summary>当前待扫或正在处理的批次下标，从 0 起。</summary>
        public int BatchIndex { get; private set; }
        /// <summary>一轮实际执行的非空批次数。</summary>
        public int BatchCount => ScanBatches.Count;
        /// <summary>保留原行号查询入口，返回从 0 起的执行批号。</summary>
        public int Row => BatchIndex;
        /// <summary>精确累计的批内扫描进度</summary>
        private decimal scanProgress;
        /// <summary>以正常速度 Tick 为单位的批次进度，跨批保留余量。</summary>
        public decimal ScanProgress => scanProgress;
        /// <summary>旧查询适配；完整精度请读取 ScanProgress。</summary>
        public int TicksInRow => (int)scanProgress;
        /// <summary>加速剩余真实局内 Tick，同类只累加持续时间。</summary>
        public int HasteTicks { get; private set; }
        /// <summary>减速剩余真实局内 Tick，与加速独立计时。</summary>
        public int SlowTicks { get; private set; }
        /// <summary>眩晕剩余真实局内 Tick，期间背包不自然推进。</summary>
        public int StunTicks { get; private set; }
        /// <summary>盘面各格灵元的只读视图</summary>
        public IReadOnlyDictionary<BackpackCell, ElementType> Mana { get; }
        /// <summary>各卡牌占格的只读视图</summary>
        public IReadOnlyDictionary<int, IReadOnlyList<BackpackCell>> Placements { get; }

        /// <summary>判断格子是否属于背包有效范围</summary>
        public bool IsValid(BackpackCell cell) => ScanOrder.ContainsKey(cell);
        /// <summary>读取入场前确定的格子属性。</summary>
        public bool TryGetCell(BackpackCell cell, out BackpackCell tile) => localLayout.Cells.TryGetValue((cell.X, cell.Y), out tile);
        /// <summary>查询法宝是否在运转开始时生效。</summary>
        public bool IsEquipped(int cardId) => selectedCards.EquippedFaBao.Contains(cardId);
        /// <summary>查找占据该格的卡牌编号</summary>
        public int? CardAt(BackpackCell cell) => cardByCell.TryGetValue(cell, out var id) ? id : null;
        /// <summary>判断当前格是否到达本轮可结算的卡牌末格</summary>
        public bool IsCardCompleteAt(int cardId, BackpackCell cell) =>
            scanEnds.TryGetValue(cardId, out var end) && end.Last == cell && Round >= end.FirstRound;

        /// <summary>本轮最后访问的序位，尚未扫格为 -1。批末事件仍能看到本批末格。</summary>
        internal int ScannedIndex { get; set; } = -1;
        // 随摆放一起替换。越线只影响这次摆放，换轮时无需重算。
        private readonly Dictionary<int, (BackpackCell Last, int FirstRound)> scanEnds = new();

        /// <summary>取得本场布局的独立值副本，不暴露世界配置或内部可修改集合。</summary>
        public NpcBackpackData GetLayoutSnapshot() => localLayout.Clone();
        /// <summary>位置归本场布局，卡自身没有位置字段。</summary>
        public BackpackPosition? GetCardPosition(int cardId) => placementsByCard.ContainsKey(cardId) ? localLayout.GetPosition(cardId) : null;
        /// <summary>取得本场上场卡的朝向。</summary>
        public BackpackRotation? GetCardRotation(int cardId) => localLayout.GetRotation(cardId);
        /// <summary>取得本场卡的只读占格；历史/已移除卡返回空集合。</summary>
        public IReadOnlyList<BackpackCell> GetCardCells(int cardId) => placementsByCard.TryGetValue(cardId, out var cells)
            ? cells : Array.Empty<BackpackCell>();

        /// <summary>当前格是否留有本方扫描产生的软尘。</summary>
        public bool HasManaDust(BackpackCell cell) => manaByCell.TryGetValue(cell, out var element) && element.Equals(ElementType.Dust);

        private bool CanPlaceMana(BackpackCell cell) => IsValid(cell) && !cardByCell.ContainsKey(cell)
            && !manaByCell.ContainsKey(cell);

        private static readonly BackpackCell[] ManaShape = [new(0, 0)];

        /// <summary>一枚灵元占一个原点格。整批只查一次，保留行列顺序和原格属性。</summary>
        public List<BackpackCell> EmptyCells() => FindPlacements(ManaShape, BackpackPlacementRule.EmptyOnly)
            .Select(p => localLayout.Cells[(p.X - 1, p.Y - 1)]).ToList();
    }
}
