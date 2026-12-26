using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Core;

namespace UnityWorld.Game.World
{
    /// <summary>
    /// World管理器：统一Tick入口，持有所有顶层子系统
    /// </summary>
    public static class WorldMgr
    {
        public static List<IDomainMgrBase> _domains = new();  // 统一管理列表，方便统一Tick
        public static List<IGameplayMgrBase> _gameplays = new();  // 统一gameplay列表，方便统一Tick

        private static bool _weeklyReady;

        /// <summary>最近一次完整结算的世界周。</summary>
        public static WorldWeekResult LastWeekResult { get; private set; }

        /// <summary>本周角色行动和限时特质全部结算后同步通知。</summary>
        public static event Action<WorldWeekResult> WeekCompleted;

        /// <summary>同步推进一周。角色的行动结果逐人记录，结算异常直接交给调用方。</summary>
        public static WorldWeekResult AdvanceWeek()
        {
            if (!_weeklyReady) throw new InvalidOperationException("世界尚未初始化。");
            NpcSystemPosition.ValidateExplorationDefinitions();

            // 周初确定参与者。结算中出生的角色和新获得的限时特质从下一周开始计算。
            var planeMgr = PlaneMgr.Instance;
            var trains = TrainMgr.Instance;
            var planes = planeMgr.GetAll().OrderBy(plane => plane.Id.Value)
                .Select(plane => (Plane: plane, Npcs: planeMgr.NpcSystem.GetWeeklyNpcIds(plane.Id)
                    .Where(id => trains.GetByNpcId(id) == null).ToArray())).ToArray();
            var npcs = NpcMgr.Instance;
            var traits = TraitMgr.Instance!;
            var tickingTraits = traits.TimedTraits().Where(trait => trait.OwnerType != nameof(Npc) ||
                trains.GetByNpcId(trait.OwnerId) == null && npcs.GetById(trait.OwnerId) != null &&
                npcs.BioSystem.GetData(trait.OwnerId).IsAlive).ToArray();

            WorldWeekResult result = null;
            WorldTime.Calendar.AdvanceWeek(transition =>
            {
                var actions = new List<NpcWeekResult>();
                foreach (var item in planes)
                    planeMgr.NpcSystem.AdvanceWeek(item.Plane, transition.After.ElapsedWeeks, item.Npcs, actions);
                traits.AdvanceWeek(tickingTraits);

                result = new(transition.Before, transition.After, actions.AsReadOnly());
                LastWeekResult = result;
                NotifyWeekCompleted(result);
            });
            return result;
        }

        // 完成通知只发布已经结算的结果。单个订阅方报错不影响其他订阅方。
        private static void NotifyWeekCompleted(WorldWeekResult result)
        {
            var observers = WeekCompleted;
            if (observers == null) return;
            foreach (Action<WorldWeekResult> observer in observers.GetInvocationList())
            {
                try { observer(result); }
                catch (Exception ex)
                {
                    try { LogMgr.Instance?.Warn("世界周完成观察者异常，本周已完成：{0}", ex); }
                    catch { /* 日志回调不能中断后续通知。 */ }
                }
            }
        }

        // ── 元气系统 ──────────────────────────────────────

        /// <summary>元气天道管理器：持有原初快照、计算五行收支偏差、暴露失衡权重</summary>
        // 只在Initialize中创建。独立位面调用保护方法时，不能替换它已安装的天道实例。
        public static AuraDaoMgr AuraDaoMgr { get; private set; }

        /// <summary>地块元气系统：每 Tick 将 TileModifier 累积到 Tile.CurrentAura 并清理过期修正</summary>
        public static TileSystemAura TileSystemAura { get; private set; } = new();

        /// <summary>
        /// 初始化世界（游戏启动时调用）：
        ///   1. 准备资源目录并加载外部数据定义（GameDataMgr）
        ///   2. 初始化全部地图查询、地区、地标及天道依赖
        ///   3. 候选主大陆完成校验、初值与快照后原子发布
        ///   4. 成功后初始化世界时间；任何失败不推进或重置旧时间
        /// </summary>
        public static void Initialize(int seed = 12345, string baseDir = null, string mapProfileId = "china-inspired-v1",
            AssetMgr? preparedAssets = null, NpcAppearanceCatalog? preparedAppearance = null)
        {
            if (_domains.Count != 0 || _gameplays.Count != 0)
                throw new InvalidOperationException("世界已经初始化，请先调用 WorldMgr.End()。");

            baseDir ??= AppContext.BaseDirectory;
            if (!Directory.Exists(Path.Combine(baseDir, "Data")))
                throw new DirectoryNotFoundException($"找不到核心数据目录：{Path.Combine(baseDir, "Data")}");

            try
            {
                _domains.Add(new LogMgr(seed));
                _domains.Add(new ValidationMgr());
                _domains.Add(new GlobalSettingMgr(baseDir));
                _domains.Add(new LuaMgr(baseDir));
                _domains.Add(new KeywordMgr(baseDir));
                _domains.Add(new APIMgr());
                _domains.Add(new EventMgr());

                var assets = preparedAssets == null ? new AssetMgr() : new AssetMgr(preparedAssets);
                _domains.Add(assets);
                if (preparedAssets == null)
                    assets.Preload([AssetMgr.FromDirectory("local", Path.Combine(baseDir, "src"))], [".png", ".json", ".atlas"]);
                assets.Init();
                GameDataMgr.Initialize(baseDir, preparedAppearance);
                _gameplays.Add(new GlyphMgr(seed, baseDir));
                _gameplays.Add(new EraMgr());
                _gameplays.Add(new TalentMgr(seed));
                AuraDaoMgr = new AuraDaoMgr(seed);
                _gameplays.Add(AuraDaoMgr);
                _gameplays.Add(new CombatMgr(seed));
                _gameplays.Add(new CultivationMgr(seed));
            _gameplays.Add(new TrainMgr(seed));
                // 行为卡经由此工厂创建按秒运行的实例，与世界周行为共享类型。
                _gameplays.Add(new BehaviorMgr());
                _gameplays.Add(new FateMgr());
                _gameplays.Add(new TcaEffectMgr(baseDir));
            
            
            
                _domains.Add(new StatMgr(seed));
                _domains.Add(new TraitMgr());
                _domains.Add(new NpcMgr(seed));
                _domains.Add(new TileMgr());
                _domains.Add(new RegionMgr());
                var landMarks = new LandMarkMgr();
                landMarks.SetCatalog(GameDataMgr.Instance.MapCatalog);
                landMarks.SetRng(new Rng(seed));
                _domains.Add(landMarks);
                _domains.Add(new PlaneMgr());

                // ── 叙事系统 ──────────────────────────────────────
                _domains.Add(new StoryMgr(seed));
                _domains.Add(new BehaviorCardMgr());
                _domains.Add(new CardMgr(seed));
                _domains.Add(new GongFaMgr(seed));
                _domains.Add(new EquipMgr());
                _domains.Add(new ItemMgr(seed));

                foreach (var mgr in _domains)
                    if (!ReferenceEquals(mgr, assets)) mgr.Init(); // 资源已在定义前注册。
                foreach (var mgr in _gameplays) mgr.Init();
                PlaneMgr.Instance.CreateMainPlane(seed, mapProfileId);
                // 所有可能失败的加载与地图发布成功之后才建立新世界时间。
                WorldTime.Initialize(seed);
                _weeklyReady = true;
            }
            catch
            {
                End();
                throw;
            }
        }

        public static void Start()
        {
            foreach (var mgr in _domains) mgr.Begin();  // 有耦合的初始化
            foreach (var mgr in _gameplays) mgr.Begin();
            
            LogMgr.Instance.Dbg("=== 世界初始化完成 ===\n");
        }

        /// <summary>宿主退出时结束各系统，释放 Lua、事件与日志资源。</summary>
        public static void End()
        {
            // 先让位置系统解绑位面成员，再按逆序销毁位面与管理器。
            _domains.OfType<NpcMgr>().FirstOrDefault()?.PositionSystem.Clear();
            _weeklyReady = false;
            WeekCompleted = null; LastWeekResult = null;
            for (int i = _gameplays.Count - 1; i >= 0; i--)
                _gameplays[i].End();
            for (int i = _domains.Count - 1; i >= 0; i--)
                _domains[i].End();
            _gameplays.Clear();
            _domains.Clear();
        }

        /// <summary>
        /// 全局Tick入口：按优先级顺序驱动所有子系统
        /// 顺序：WorldTime → PlaneMgr → NpcMgr → TileSystemAura → AuraDaoMgr → (后续系统...)
        /// </summary>
        public static void Tick(float deltaTime)
        {
            // ① 推进世界物理时间
            WorldTime.Advance(deltaTime);

            foreach (var mgr in _domains) mgr.Tick(deltaTime);  // 统一驱动所有注册的子系统
            foreach (var mgr in _gameplays) mgr.Tick(deltaTime);

            // ② 元气系统：先累积 Modifier 到 CurrentAura，再让天道感知最新状态
            var planeMgr = PlaneMgr.Instance;
            if (planeMgr?.MainPlane != null)
            {
                TileSystemAura.Tick(planeMgr.MainPlane, deltaTime);
            }
            AuraDaoMgr.OnTick(deltaTime);
        }
    }
}
