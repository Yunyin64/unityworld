namespace UnityWorld.Game.Data
{
    /// <summary>运行时形状目录，重复 ID 会阻止加载。</summary>
    public sealed class ShapeDefineMgr : DefineMgrBase<ShapeDefine>
    {
        /// <summary>当前玩法数据使用的形状目录。</summary>
        public static ShapeDefineMgr Instance { get; private set; }

        /// <summary>创建指定数据目录的索引。</summary>
        public ShapeDefineMgr(string path) : base(path)
        {
            Instance = this;
        }

        protected override bool RejectInvalidDefinitions => true;

        // 形状库可直接供制卡器选取，尚未被任何卡引用的形状也要检查。
        protected override void OnLoaded()
        {
            foreach (var shape in GetAll())
            {
                if (!ShapeDefine.HasValidBody(shape.Cells))
                    throw new InvalidOperationException($"形状 {shape.ID} 的本体格必须非空、两轴各自归零且无重复。");
                if (!ShapeDefine.HasValidExpansion(shape.Cells, shape.ExpansionCells))
                    throw new InvalidOperationException($"形状 {shape.ID} 的扩展格缺失、重复或与本体重叠。");
            }
        }
    }
}
