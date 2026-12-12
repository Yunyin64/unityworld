namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 特质定义数据管理器
    /// </summary>
    public class TraitDefineMgr : DefineMgrBase<TraitDefine>
    {
        /// <summary>当前游戏加载的特质目录。</summary>
        public static TraitDefineMgr Instance { get; private set; }

        /// <summary>从指定文件或目录读取特质配置。</summary>
        public TraitDefineMgr(string path) : base(path)
        {
            Instance = this;
        }

        // 数量误填小数、重复 ID 等错误必须阻止加载，避免整个文件的份额被静默丢弃。
        protected override bool RejectInvalidDefinitions => true;

        protected override void OnLoaded()
        {
            foreach (var trait in GetAll())
            {
                if (trait.Numbers == null || trait.Numbers.Keys.Contains(nameof(TraitDefine.WorldCount), StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException($"特质 {trait.ID} 的 Numbers 应为对象，WorldCount 只能写在特质顶层。");
                if (trait.WorldCount < 0)
                    throw new InvalidDataException($"特质 {trait.ID} 的 WorldCount 不能为负数。");
                // 入池词条需要稀有度以参与配额分配。未入池也可单独设置展示颜色。
                bool hasRarity = trait.Numbers.TryGetValue("Rarity", out float rarity);
                if ((trait.WorldCount > 0 && !hasRarity) ||
                    (hasRarity && (rarity is < 1 or > 5 || rarity != MathF.Truncate(rarity))))
                    throw new InvalidDataException($"特质 {trait.ID} 的 Numbers.Rarity 需要 1～5 的整数。");
            }
        }
    }
}
