using System.Collections;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Save;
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
        private static bool ticking;
        private static int savingOrLoading;

        /// <summary>存读期间暂停世界时步，并拒绝新行动，直到两组管理器都处理完毕。</summary>
        public static bool IsSavingOrLoading => Volatile.Read(ref savingOrLoading) != 0;

        internal const string SaveBusyMessage = "正在保存或读取世界，请稍后再操作。";

        private static void BeginSaveOrLoad()
        {
            if (ticking || WorldTime.Calendar.IsAdvancing)
                throw new InvalidOperationException("本次世界更新尚未结束，不能存读档。");
            if (Interlocked.CompareExchange(ref savingOrLoading, 1, 0) != 0)
                throw new InvalidOperationException(SaveBusyMessage);
        }

        // 管理器可以分批提交；这里同步跑完，不能把下一批交给下一帧。
        private static void RunToEnd(IEnumerator steps)
        {
            using var cleanup = steps as IDisposable;
            while (steps.MoveNext()) { }
        }

        /// <summary>保存世界与玩家组织，可指定当前成员和培养。新建档时传入 overwrite: false，拒绝覆盖同名档。</summary>
        public static void Save(string directory, string slot, int playerSectId, int? activeNpcId = null,
            int? trainId = null, bool overwrite = true)
        {
            BeginSaveOrLoad();
            try
            {
                var model = new SaveModel
                {
                    World = new SaveModel.WorldRecord
                    {
                        RandomSeed = WorldTime.RandomSeed,
                        IssuedIds = Rng.IssuedIds(),
                        LastPlaneId = PlaneIdGenerator.LastIssued,
                        ElapsedWeeks = WorldTime.Calendar.ElapsedWeeks,
                        CurrentTick = WorldTime.CurrentTick,
                        DeltaTime = WorldTime.DeltaTime,
                        TotalTime = WorldTime.TotalTime,
                        PlayerSectId = playerSectId,
                        ActiveNpcId = activeNpcId,
                        TrainId = trainId
                    }
                };
                SaveMgr.WithRecords(model, true, () =>
                {
                    foreach (var mgr in _domains) RunToEnd(mgr.Save());
                    foreach (var mgr in _gameplays) RunToEnd(mgr.Save());
                });
                SaveMgr.WriteFile(directory, slot, model, overwrite);
            }
            finally { Volatile.Write(ref savingOrLoading, 0); }
        }

        /// <summary>从手动档建立世界。调用前需结束旧世界，成功后管理器已经启动。</summary>
        public static SaveModel.WorldRecord Load(string directory, string slot, string baseDir = null,
            AssetMgr? preparedAssets = null, NpcAppearanceCatalog? preparedAppearance = null)
        {
            RequireEmptyWorld();
            BeginSaveOrLoad();
            Action? restorePreviousTime = null;
            try
            {
                var model = SaveMgr.ReadFile(directory, slot);
                var future = new Rng();
                Assemble(model.World.RandomSeed, baseDir, preparedAssets, preparedAppearance, future);
                SaveMgr.WithRecords(model, false, () =>
                {
                    restorePreviousTime = WorldTime.Restore(model.World, future);
                    Rng.ResetIds(model.World.IssuedIds);
                    PlaneIdGenerator.Restore(model.World.LastPlaneId);
                    ReadManagers();
                });
                Start();
                _weeklyReady = true;
                return model.World;
            }
            catch
            {
                End();
                restorePreviousTime?.Invoke();
                throw;
            }
            finally { Volatile.Write(ref savingOrLoading, 0); }
        }

        // 隔离的管理器用例只驱动已装配的两组回调，不创建或替换正式世界。
        internal static SaveModel.WorldRecord LoadRecords(string directory, string slot)
        {
            BeginSaveOrLoad();
            try
            {
                var model = SaveMgr.ReadFile(directory, slot);
                SaveMgr.WithRecords(model, false, ReadManagers);
                return model.World;
            }
            finally { Volatile.Write(ref savingOrLoading, 0); }
        }

        private static void ReadManagers()
        {
            foreach (var mgr in _domains) RunToEnd(mgr.Load());
            foreach (var mgr in _gameplays) RunToEnd(mgr.Load());

            foreach (var mgr in _domains) mgr.AfterLoad();
            foreach (var mgr in _gameplays) mgr.AfterLoad();
        }

        /// <summary>最近一次完整结算的世界周。</summary>
        public static WorldWeekResult LastWeekResult { get; private set; }

        /// <summary>本周角色行动和限时特质全部结算后同步通知。</summary>
        public static event Action<WorldWeekResult> WeekCompleted;

        /// <summary>同步推进一周。角色逐个结算，结算异常直接交给调用方。</summary>
        public static WorldWeekResult AdvanceWeek()
        {
            if (IsSavingOrLoading) throw new InvalidOperationException(SaveBusyMessage);
            if (!_weeklyReady) throw new InvalidOperationException("世界尚未初始化。");
            NpcSystemPosition.ValidateExplorationDefinitions();

            // 周初确定参与者。结算中出生的角色和新获得的限时特质从下一周开始计算。
            var planeMgr = PlaneMgr.Instance;
            var trains = TrainMgr.Instance;
            var planes = planeMgr.GetAll().OrderBy(plane => plane.Id.Value)
                .Select(plane => (Plane: plane, NpcIds: planeMgr.NpcSystem.GetWeeklyNpcIds(plane.Id)
                    .Where(id => trains.GetByNpcId(id) == null).ToArray())).ToArray();
            var npcs = NpcMgr.Instance;
            var traits = TraitMgr.Instance!;
            var tickingTraits = traits.TimedTraits().Where(trait => trait.OwnerType != nameof(Npc) ||
                trains.GetByNpcId(trait.OwnerId) == null && npcs.GetById(trait.OwnerId) != null &&
                npcs.HealthSystem.GetData(trait.OwnerId).IsAlive).ToArray();

            WorldWeekResult result = null;
            WorldTime.Calendar.AdvanceWeek(transition =>
            {
                foreach (var item in planes)
                    planeMgr.NpcSystem.AdvanceWeek(item.Plane, transition.After.ElapsedWeeks, item.NpcIds);
                traits.AdvanceWeek(tickingTraits);

                result = new(transition.Before, transition.After);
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
            RequireEmptyWorld();
            try
            {
                Assemble(seed, baseDir, preparedAssets, preparedAppearance);
                PlaneMgr.Instance.CreateMainPlane(seed, mapProfileId);
                WorldTime.Initialize(seed);
                _weeklyReady = true;
            }
            catch
            {
                End();
                throw;
            }
        }

        private static void RequireEmptyWorld()
        {
            if (_domains.Count != 0 || _gameplays.Count != 0)
                throw new InvalidOperationException("世界已经初始化，请先调用 WorldMgr.End()。");
        }

        // 两条入口共用服务、定义和空管理器。这里不能生成地图、推进时钟或开首榜。
        private static void Assemble(int seed, string baseDir, AssetMgr? preparedAssets,
            NpcAppearanceCatalog? preparedAppearance, Rng? future = null)
        {
            baseDir ??= AppContext.BaseDirectory;
            if (!Directory.Exists(Path.Combine(baseDir, "Data")))
                throw new DirectoryNotFoundException($"找不到核心数据目录：{Path.Combine(baseDir, "Data")}");

            Rng.ResetIds([]);
            PlaneIdGenerator.Reset();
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
            _gameplays.Add(new HealthMgr());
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
            _domains.Add(new SectMgr(seed));
            _domains.Add(new TileMgr());
            _domains.Add(new RegionMgr());
            var landMarks = new LandMarkMgr();
            landMarks.SetCatalog(GameDataMgr.Instance.MapCatalog);
            landMarks.SetRng(new Rng(future?.Range(1, int.MaxValue) ?? seed));
            _domains.Add(landMarks);
            _domains.Add(new PlaneMgr());

            // ── 叙事系统 ──────────────────────────────────────
            _domains.Add(new StoryMgr(future?.Range(1, int.MaxValue) ?? seed));
            _domains.Add(new BehaviorCardMgr());
            _domains.Add(new CardMgr(seed));
            _domains.Add(new GongFaMgr(seed));
            _domains.Add(new EquipMgr());
            _domains.Add(new ItemMgr(seed));

            foreach (var mgr in _domains)
                if (!ReferenceEquals(mgr, assets)) mgr.Init(); // 资源已在定义前注册。
            foreach (var mgr in _gameplays) mgr.Init();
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
            AuraDaoMgr = null;
            WorldTime.ReleaseRandom();
            Rng.ResetIds([]);
            PlaneIdGenerator.Reset();
        }

        /// <summary>
        /// 全局Tick入口：按优先级顺序驱动所有子系统
        /// 顺序：WorldTime → PlaneMgr → NpcMgr → TileSystemAura → AuraDaoMgr → (后续系统...)
        /// </summary>
        public static void Tick(float deltaTime)
        {
            if (IsSavingOrLoading) return;
            ticking = true;
            try
            {
                WorldTime.Advance(deltaTime);

                foreach (var mgr in _domains) mgr.Tick(deltaTime);
                foreach (var mgr in _gameplays) mgr.Tick(deltaTime);

                // 先累积 Modifier 到 CurrentAura，再让天道感知最新状态。
                var planeMgr = PlaneMgr.Instance;
                if (planeMgr?.MainPlane != null)
                    TileSystemAura.Tick(planeMgr.MainPlane, deltaTime);
                AuraDaoMgr.OnTick(deltaTime);
            }
            finally { ticking = false; }
        }
    }
}
