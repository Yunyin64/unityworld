using UnityWorld.Core;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.World
{
    /// <summary>
    /// 世界时间入口：保留旧物理秒时钟，另提供显式推进的游戏周历。
    /// 两者没有自动换算关系；周历不负责对象行为或结算顺序。
    /// </summary>
    public static class WorldTime
    {
        /// <summary>当前物理Tick总数</summary>
        public static int CurrentTick { get; private set; }

        /// <summary>本Tick的物理时间步长（秒）</summary>
        public static float DeltaTime { get; private set; }

        /// <summary>从游戏开始到现在的累计物理时间（秒）</summary>
        public static float TotalTime { get; private set; }

        /// <summary>随机种子（在WorldMgr初始化时设定）</summary>
        public static int RandomSeed { get; private set; }

        // 周历实例随成功初始化替换，避免旧世界的通知订阅流入新世界。
        public static WorldCalendar Calendar { get; private set; } = new();

        /// <summary>当前游戏日期的不可变快照，读取不会推进时间。</summary>
        public static WorldDate CurrentDate => Calendar.CurrentDate;

        /// <summary>仅推进游戏周历一周，不增加物理秒数，也不驱动管理器 Tick。</summary>
        public static WorldCalendarTransition AdvanceWeek() => Calendar.AdvanceWeek();

        // 直接定位到存档日期，不通过 AdvanceWeek 补算。后续装配失败时仍可交还原周历及其订阅。
        internal static Action Restore(SaveModel.WorldRecord world, Rng? future = null)
        {
            var previous = (Calendar, RandomSeed, CurrentTick, DeltaTime, TotalTime, futureRandom);
            Calendar = new WorldCalendar(world.ElapsedWeeks);
            RandomSeed = world.RandomSeed;
            CurrentTick = world.CurrentTick;
            DeltaTime = world.DeltaTime;
            TotalTime = world.TotalTime;
            futureRandom = future ?? new Rng();
            return () => (Calendar, RandomSeed, CurrentTick, DeltaTime, TotalTime, futureRandom) = previous;
        }

        // 新局保留原有各用途的种子。读档只改变未决事件的随机流，不改变 WorldTime.RandomSeed。
        private static Rng? futureRandom;
        internal static int FutureSeed(int original) => futureRandom?.Range(1, int.MaxValue) ?? original;
        internal static Rng NewRandom() => futureRandom == null ? new Rng() : new Rng(futureRandom.Range(1, int.MaxValue));
        internal static void ReleaseRandom() => futureRandom = null;

        /// <summary>
        /// 推进旧物理秒时钟（由 WorldMgr.Tick 调用），不推进游戏周历。
        /// </summary>
        public static void Advance(float deltaTime)
        {
            if (WorldMgr.IsSavingOrLoading) return;
            DeltaTime = deltaTime;
            TotalTime += deltaTime;
            CurrentTick++;
        }

        /// <summary>
        /// 初始化两种时钟。WorldMgr 只在全部世界加载成功后调用，失败时保留旧时间。
        /// </summary>
        public static void Initialize(int randomSeed = 0)
        {
            futureRandom = null;
            CurrentTick = 0;
            DeltaTime = 0f;
            TotalTime = 0f;
            RandomSeed = randomSeed;
            Calendar = new WorldCalendar();
        }
    }
}
