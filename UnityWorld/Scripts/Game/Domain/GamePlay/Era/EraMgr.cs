using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>世界时代按已提交的周历轮转，其他玩法可订阅换代通知。</summary>
    public sealed class EraMgr : IGameplayMgrBase
    {
        private const int EraWeeks = 10 * WorldDate.WeeksPerYear;
        internal IReadOnlyList<EraDefine> Definitions { get; private set; } = [];

        /// <summary>当前世界的时代管理器。</summary>
        public static EraMgr Instance { get; private set; }

        internal EraMgr() => Instance = this;

        /// <inheritdoc />
        public string Name => nameof(EraMgr);
        /// <inheritdoc />
        public string Desc => "世界时代与换代通知";

        /// <summary>时代序号从 1 起算，全部时代轮替一遍后继续递增。</summary>
        public int Era => checked((int)(WorldTime.CurrentDate.ElapsedWeeks / EraWeeks) + 1);

        /// <summary>当前时代的配置。</summary>
        public EraDefine Current => Definitions[(Era - 1) % Definitions.Count];

        /// <summary>推进多少个完整世界周后进入下一代。</summary>
        public int WeeksUntilNextEra => EraWeeks - (int)(WorldTime.CurrentDate.ElapsedWeeks % EraWeeks);

        /// <summary>换代时发送新的时代序号。首代由各系统在 Begin 时读取。</summary>
        public event Action<int>? EraChanged;

        /// <summary>读取时代顺序及每代配置，具体业务引用由对应玩法校验。</summary>
        public void Init()
        {
            // 允许跨文件增补时代，轮替顺序与目录枚举、文件名和 JSON 行序无关。
            var eras = EraDefineMgr.Instance.GetAll().OrderBy(era => era.Order).ToArray();
            var errors = new List<string>();
            if (eras.Length == 0) errors.Add("至少需要一个时代定义。");
            int previous = 0;
            foreach (var era in eras)
            {
                if (string.IsNullOrWhiteSpace(era.DisplayName)) errors.Add($"时代 {era.ID} 缺少名称。");
                if (era.Order < 1 || era.Order == previous)
                    errors.Add($"时代 {era.ID} 的 Order={era.Order} 必须为不重复的正整数。");
                previous = era.Order;
            }
            if (errors.Count > 0) throw new InvalidDataException(string.Join(Environment.NewLine, errors));
            Definitions = eras;
        }

        /// <inheritdoc />
        public void Begin() => WorldMgr.WeekCompleted += OnWeekCompleted;

        private void OnWeekCompleted(WorldWeekResult result)
        {
            if (result.After.ElapsedWeeks % EraWeeks == 0) EraChanged?.Invoke(Era);
        }

        /// <inheritdoc />
        public void Tick(float deltaTime) { }
        /// <inheritdoc />
        public void Update() { }
        /// <inheritdoc />
        public void Render(float dt) { }
        /// <inheritdoc />
        public void Log() => LogMgr.Instance.Dbg("[EraMgr] 第 {0} 代 {1}，距换代 {2} 周", Era, Current.DisplayName, WeeksUntilNextEra);

        /// <inheritdoc />
        public void End()
        {
            WorldMgr.WeekCompleted -= OnWeekCompleted;
            EraChanged = null;
            Instance = null;
        }
    }
}
