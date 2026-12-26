using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>登记和结束培养。同一修士仅有一轮正在进行的培养，各修士独立计时。</summary>
    public sealed class TrainMgr : IGameplayMgrBase, ISoulBase
    {
        private readonly Dictionary<int, Train> byId = [];
        private readonly Dictionary<int, Train> byNpcId = [];

        /// <summary>当前世界的培养管理器。</summary>
        public static TrainMgr Instance { get; private set; }

        /// <summary>管理器名称。</summary>
        public string Name => nameof(TrainMgr);

        /// <summary>管理器职责。</summary>
        public string Desc => "修士培养过程与独立日期";

        /// <summary>为每轮培养分配实例编号。</summary>
        public SoulData Soul { get; }

        internal TrainMgr(int seed)
        {
            Soul = new SoulData(seed);
            Instance = this;
        }

        /// <summary>为已入世的修士开始培养。重复请求返回原实例，不重复开池或重置日期。</summary>
        public Train? Create(Npc npc, WorldDate? start = null, string defineId = "default")
        {
            var npcs = NpcMgr.Instance;
            if (!ReferenceEquals(npcs.GetById(npc.Id), npc) || !npcs.BioSystem.GetData(npc.Id).IsAlive) return null;
            if (byNpcId.TryGetValue(npc.Id, out var existing)) return existing;

            var define = TrainDefineMgr.Instance.Get(defineId);
            start ??= define.StartWeek is long week ? new WorldDate(week) : WorldTime.CurrentDate;
            var train = new Train(Soul.NewId(), define, npc, start);
            byId.Add(train.Id, train);
            byNpcId.Add(npc.Id, train);
            if (define.OpeningStoryId is { } storyId) StoryMgr.Instance.StartFinitePool(npc.Id, storyId);
            return train;
        }

        /// <summary>按培养实例编号查询正在进行的培养。</summary>
        public Train? GetById(int trainId) => byId.GetValueOrDefault(trainId);

        /// <summary>按修士编号查询其当前培养，未参与时为空。</summary>
        public Train? GetByNpcId(int npcId) => byNpcId.GetValueOrDefault(npcId);

        /// <summary>枚举当前世界中尚未结束的培养。</summary>
        public IEnumerable<Train> GetAll() => byId.Values;

        /// <summary>只结束指定轮次，返回本轮记录。修士保留已得成长，不补跑世界周。</summary>
        public Train? Finish(int trainId)
        {
            if (!byId.Remove(trainId, out var train)) return null;
            byNpcId.Remove(train.NpcId);
            var actions = NpcMgr.Instance.BehaviorSystem;
            if (actions.GetPrimary(train.NpcId) is MoveBehavior) actions.StopWeeklyAction(train.NpcId);
            if (train.Opponent is { } opponent) train.CloseCombat(opponent);
            StoryMgr.Instance.EndTraining(train.Actor);
            return train;
        }

        /// <summary>培养实例由指令创建。</summary>
        public void Init() { }
        /// <summary>世界启动时不自动指定培养对象。</summary>
        public void Begin() { }
        /// <summary>世界秒表不推动培养。</summary>
        public void Tick(float deltaTime) { }
        /// <summary>不按帧结算培养。</summary>
        public void Update() { }
        /// <summary>不参与画面渲染。</summary>
        public void Render(float dt) { }

        /// <summary>在战斗和叙事管理器释放前结束全部培养。</summary>
        public void End()
        {
            foreach (int id in byId.Keys.ToArray()) Finish(id);
            Instance = null;
        }

        /// <summary>记录正在培养的修士和耗时。</summary>
        public void Log()
        {
            foreach (var train in byId.Values) train.LogAllInfo();
        }
    }
}
