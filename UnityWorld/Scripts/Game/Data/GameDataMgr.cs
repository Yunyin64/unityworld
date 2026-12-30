using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 游戏数据总管理器
    /// 负责在启动时统一初始化各数据子管理器，并作为全局访问入口
    ///
    /// 使用方式：
    ///   GameDataMgr.Instance.Traits.Get("brave")
    ///   GameDataMgr.Instance.Roles.Get("farmer")
    /// </summary>
    public class GameDataMgr
    {
        // ── 单例 ─────────────────────────────────────────────
        public static GameDataMgr Instance { get; private set; }

        // ── 子管理器 ──────────────────────────────────────────
        private List<IDataMgrBase> _datamgrs  = new();
        public MapCatalog MapCatalog { get; private set; }
        /// <summary>当前世界读取的关键词定义。</summary>
        public KeywordDefineMgr Keywords { get; }
        /// <summary>本世界登记的制卡费用结构，含禁用行。</summary>
        public TcaCostDefineMgr TcaCosts { get; }
        /// <summary>本世界准备好的 NPC 外观组件目录。</summary>
        public NpcAppearanceCatalog Appearance { get; private set; } = NpcAppearanceCatalog.Default;
        internal ExploreEncounterData ExploreEncounters { get; private set; }

        // ── 初始化 ────────────────────────────────────────────

        public GameDataMgr (string baseDir = null)
        {
            baseDir ??= AppContext.BaseDirectory;
            // 注册到列表，方便统一调用 Load
        var dataDir = Path.Combine(baseDir, "Data");
        // 地图使用独立严格加载器：解析、重复 ID、引用错误均抛出，不接受旧加载器的忽略行为。
        MapCatalog = MapCatalog.Load(baseDir);
        _datamgrs.Add(new TileDefineMgr(Path.Combine(dataDir, "TileDefines")));
        _datamgrs.Add(new RegionDefineMgr(Path.Combine(dataDir, "RegionDefines")));
        _datamgrs.Add(new LandMarkDefineMgr(Path.Combine(dataDir, "LandMarkDefines")));
        _datamgrs.Add(new TileModifierDefineMgr(Path.Combine(dataDir, "TileModifierDefines.json")));
        _datamgrs.Add(new SocialRoleMgr(Path.Combine(dataDir, "SocialRoles.json")));
        _datamgrs.Add(new TraitDefineMgr(Path.Combine(dataDir, "Trait")));
        _datamgrs.Add(new EraDefineMgr(Path.Combine(dataDir, "Era")));
        _datamgrs.Add(new TalentPoolDefineMgr(Path.Combine(dataDir, "TalentPool")));
        _datamgrs.Add(new NpcDefineMgr(Path.Combine(dataDir, "Npc")));
        _datamgrs.Add(new SectDefineMgr(Path.Combine(dataDir, "SectDefines.json")));
        _datamgrs.Add(new PlaneDefineMgr(Path.Combine(dataDir, "PlaneDefines.json")));
        // ── 卡牌系统 ──────────────────────────────────────────
        _datamgrs.Add(new TagDefineMgr(Path.Combine(dataDir, "TagDefines.json")));
        Keywords = new KeywordDefineMgr(Path.Combine(dataDir, "KeywordDefines.json"));
        _datamgrs.Add(Keywords);
        _datamgrs.Add(new TriggerDefineMgr(Path.Combine(dataDir, "Trigger")));
        _datamgrs.Add(new ConditionDefineMgr(Path.Combine(dataDir, "Condition")));
        _datamgrs.Add(new EffectDefineMgr(Path.Combine(dataDir, "EffectDefines.json")));
        _datamgrs.Add(new ShapeDefineMgr(Path.Combine(dataDir, "Shape")));
        TcaCosts = new TcaCostDefineMgr(Path.Combine(dataDir, "TcaCost"));
        _datamgrs.Add(TcaCosts);
        _datamgrs.Add(new CardDefineMgr(Path.Combine(dataDir, "Card")));
        _datamgrs.Add(new ExtraElementMgr(Path.Combine(dataDir, "ExtraElementDefines.json")));
        _datamgrs.Add(new EventDefineMgr(Path.Combine(dataDir, "EventDefines.json")));
        _datamgrs.Add(new CultivationDefineMgr(Path.Combine(dataDir, "Practice","GongFa")));
        _datamgrs.Add(new RealmDefineMgr(Path.Combine(dataDir, "Practice", "RealmDefines.json")));
        _datamgrs.Add(new TrainDefineMgr(Path.Combine(dataDir, "TrainDefines.json")));
        // ── 叙事系统 ──────────────────────────────────────────
        _datamgrs.Add(new StoryDefineMgr(Path.Combine(dataDir, "Story")));
        _datamgrs.Add(new BehaviorCardDataMgr(Path.Combine(dataDir, "BehaviorCardDefines.json")));
        // ── NPC 修正 ──────────────────────────────────────────
        _datamgrs.Add(new NpcModifierDefineMgr(Path.Combine(dataDir,"Modifier", "NpcModifierDefines.json")));
        _datamgrs.Add(new StageNpcModifierDefineMgr(Path.Combine(dataDir, "Modifier","CombatModifierDefines")));
        // ── Stat 定义（按 Type 分文件存放在 Data/Stat/ 文件夹下）────
        _datamgrs.Add(new StatDefineMgr(Path.Combine(dataDir, "Stat")));
        // ── 装备定义（按类别分文件存放在 Data/Equip/ 文件夹下）────
        _datamgrs.Add(new EquipDefineMgr(Path.Combine(dataDir, "Equip")));
        // ── Action定义（按分类分文件存放在 Data/Action/ 文件夹下）────
        _datamgrs.Add(new ActionDefineMgr(Path.Combine(dataDir, "Action")));
        // ── 物品定义（按分类分文件存放在 Data/Item/ 文件夹下）────
        _datamgrs.Add(new ItemDefineMgr(Path.Combine(dataDir, "Item")));

        }

        /// <summary>
        /// 统一加载所有数据文件（应在游戏启动时调用一次）
        /// baseDir 默认为程序所在目录（与 Program.cs 同级）
        /// </summary>
        public static void Initialize(string baseDir = null, NpcAppearanceCatalog? appearance = null)
        {
            baseDir ??= AppContext.BaseDirectory;
            // 每个宿主重新绑定数据目录，避免首次静态初始化锁定到引擎安装目录。
            var candidate = new GameDataMgr(baseDir);
            candidate.Appearance = appearance ?? (AssetMgr.Instance is { } assets
                ? NpcAppearanceCatalog.Load(assets, baseDir) : NpcAppearanceCatalog.Default);
            foreach (string diagnostic in candidate.Appearance.Diagnostics)
                LogMgr.Instance?.Warn("[NpcAppearance] {0}", diagnostic);

            foreach (var mgr in candidate._datamgrs)
            {
                mgr.Load();
            }
            // 此时卡表已加载，世界的 GlobalSettingMgr 尚未初始化。独立加载数据时也用当前数据目录。
            using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(baseDir, "Data", "GlobalSetting.json")));
            ConditionDefineMgr.BindParameterChoices(ConditionDefineMgr.Instance.GetAll(), settings.RootElement,
                CardDefineMgr.Instance.GetAll().Select(card => (card.ID, card.DisplayName)));
            SectDefineMgr.Instance.LoadPopulation(candidate.MapCatalog, settings.RootElement);
            // 地形和行为卡均已加载，先校验本格遭遇引用，再把新数据交给世界。
            candidate.ExploreEncounters = ExploreEncounterData.Load(
                Path.Combine(baseDir, "Data", "ExploreEncounters.json"), candidate.MapCatalog, BehaviorCardDataMgr.Instance);
            // 功法、卡牌、NPC 修正及目标属性均已加载，检查奖励引用并确定每个抽选池。
            CultivationDefineMgr.Instance.MatchCardRewards(CardDefineMgr.Instance.GetAll());
            foreach (var npc in NpcDefineMgr.Instance.GetAll())
                if (!string.IsNullOrEmpty(npc.InitRealmId) && !RealmDefineMgr.Instance.Contains(npc.InitRealmId))
                    throw new InvalidDataException($"角色 {npc.ID} 的 InitRealmId「{npc.InitRealmId}」没有对应境界。");
            Instance = candidate;
            LogMgr.Instance.Dbg("[GameDataMgr] 所有数据加载完成");
        }
    }
}
