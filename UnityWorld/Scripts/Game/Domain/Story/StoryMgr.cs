using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>宿命按时触发，劫缘按人抽取，行为和选项也可直接触发故事。</summary>
    public partial class StoryMgr : IDomainMgrBase
    {
        /// <summary>当前世界的叙事管理器。</summary>
        public static StoryMgr? Instance { get; private set; }

        /// <summary>管理器名称。</summary>
        public string Name => "StoryMgr";

        /// <summary>管理器职责。</summary>
        public string Desc => "叙事事件管理器：天地人三池调度与统一触发入口";

        /// <summary>培养期外劫缘池的周期检查间隔。</summary>
        public float KarmaTriggerInterval
        {
            get => schedule.KarmaTriggerInterval;
            set => schedule.KarmaTriggerInterval = value;
        }

        private readonly Rng random;
        private StoryMgrData schedule = new();
        internal long LastEncounter => schedule.LastEncounter;
        private Dictionary<string, List<string>>? storyTagsCache;

        /// <summary>每个世界使用自己的叙事随机源。</summary>
        public StoryMgr(int seed = 0)
        {
            Instance = this;
            random = new Rng(seed);
        }

        /// <summary>初始化独立调度时间。</summary>
        public void Init()
        {
            schedule.KarmaTimer = 0;
            schedule.CurrentTime = 0;
        }

        /// <summary>定义已合并，Lua 和 API 均已加载。绑定 JSON 参数并检查脚本结构，不执行条件或动作。</summary>
        public void Begin()
        {
            foreach (var story in StoryDefineMgr.Instance.GetAll()) StoryEffectFunc.Validate(story);
            foreach (var option in StoryDefineMgr.Instance.GetAllOptions()) StoryEffectFunc.Validate(option);
        }

        /// <summary>到期宿命照常触发。仅培养期外的主体参与周期抽取。</summary>
        public void Tick(float deltaTime)
        {
            schedule.CurrentTime += deltaTime;
            // 分批取出到期项再执行动作，回调增删角色或追加宿命不影响本次遍历。
            var npcs = NpcMgr.Instance;
            foreach (var (npc, storyId) in npcs.StorySystem.TakeDue(schedule.CurrentTime))
                TriggerStory(storyId, npc);

            schedule.KarmaTimer += deltaTime;
            if (schedule.KarmaTimer < KarmaTriggerInterval) return;
            schedule.KarmaTimer = 0;
            foreach (var npc in npcs.GetAll().Where(n => n.StoryData.KarmaPool.Count != 0).ToArray())
                if (TrainMgr.Instance.GetByNpcId(npc.Id) == null && npcs.GetById(npc.Id) == npc)
                    TryDrawKarma(npc);
        }

        /// <summary>保留帧更新回调。</summary>
        public void Update() { }

        /// <summary>保留渲染回调。</summary>
        public void Render(float dt) { }

        /// <summary>清理全局调度。个人池和脚本在 NpcMgr 注销角色时释放。</summary>
        public void End()
        {
            storyTagsCache = null;
            Instance = null;
        }

        /// <summary>记录全局调度进度，不保存脚本表和定义缓存。</summary>
        public IEnumerator Save()
        {
            SaveMgr.ValidateSchedule(schedule);
            SaveMgr.Write(Name, "Schedule", schedule);
            yield break;
        }

        /// <summary>直接接回时钟和编号，已经到期的事件交给下一次正常时步处理。</summary>
        public IEnumerator Load()
        {
            schedule = SaveMgr.Read<StoryMgrData>(Name, "Schedule");
            SaveMgr.ValidateSchedule(schedule);
            yield break;
        }

        /// <summary>修士与持卡全部接入后恢复待答与排队故事，不派发任何事件。</summary>
        public void AfterLoad() => NpcMgr.Instance.StorySystem.RestoreQueues(LastEncounter, random);

        /// <summary>向指定修士的宿命池添加一次定时事件。</summary>
        public void AddToFatePool(int npcId, float triggerTime, string storyId) =>
            NpcMgr.Instance.StorySystem.GetData(npcId).FatePool.Add(triggerTime, storyId);

        /// <summary>向指定修士的劫缘池追加事件。</summary>
        public void AddToKarmaPool(int npcId, string storyId, float weight, List<StoryCondition>? conditions = null) =>
            NpcMgr.Instance.StorySystem.GetData(npcId).KarmaPool.Add(storyId, weight, conditions);

        internal int KarmaCount(int npcId) => NpcMgr.Instance.GetById(npcId)?.StoryData.KarmaPool.Count ?? 0;

        /// <summary>筛选、抽取、提交行动，再触发选中的故事。无候选时不提交行动。</summary>
        internal (string? StoryId, string Issue) TryDrawKarma(Npc npc, int? cardId = null, Action? commit = null)
        {
            var pool = npc.StoryData.KarmaPool;
            if (pool.Count == 0) return (null, "当前已无可探索的事件。");

            var origin = new StoryContext(npc, StoryPoolSource.Karma, schedule.CurrentTime, random, "", ++schedule.LastEncounter, cardId);
            using var candidates = new StoryCandidates(origin);
            var selected = pool.TryTrigger(random, origin, candidates.CanTrigger);
            if (selected == null) return (null, "暂时没有满足条件的事件。");

            commit?.Invoke();
            return (selected.StoryId, Dispatch(candidates.Take(selected.StoryId)));
        }

        // 同一次抽取中同名条目共用一次条件检查。只有命中的实例把脚本交给处理队列。
        private sealed class StoryCandidates(StoryContext origin) : IDisposable
        {
            private readonly Dictionary<string, Story?> candidates = [];

            internal bool CanTrigger(string id)
            {
                if (candidates.TryGetValue(id, out var existing)) return existing != null;
                var story = new Story(StoryDefineMgr.Instance.Get(id), origin.ForStory(id));
                candidates.Add(id, story);
                if (story.CanTrigger()) return true;
                story.Release();
                candidates[id] = null;
                return false;
            }

            internal Story Take(string id)
            {
                var story = candidates[id];
                candidates.Remove(id);
                return story!;
            }

            /// <summary>未选中的故事释放各自的 Lua 表。</summary>
            public void Dispose()
            {
                foreach (var story in candidates.Values) story?.Release();
            }
        }

        /// <summary>
        /// 通过 Tags 触发匹配标签数量最多的 Story
        /// </summary>
        public void TriggerStoryByTags(List<string> tags, Npc subject, StoryPoolSource source = StoryPoolSource.Karma, Rng? rng = null)
        {
            BuildStoryTagsCache();
            if (storyTagsCache == null || storyTagsCache.Count == 0) return;

            // 简单 Include 匹配：找交集最多的 Story
            string bestId   = null;
            int     bestScore = -1;
            var     querySet  = new HashSet<string>(tags, StringComparer.OrdinalIgnoreCase);

            foreach (var (storyId, storyTags) in storyTagsCache)
            {
                int score = storyTags.Count(t => querySet.Contains(t));
                if (score > bestScore)
                {
                    bestScore = score;
                    bestId    = storyId;
                }
            }

            if (bestId != null && bestScore > 0)
                TriggerStory(bestId, subject, source, rng);
            else
                LogMgr.Instance.Dbg("[StoryMgr] TriggerStoryByTag 未找到匹配的 Story，tags={0}", string.Join(",", tags));
        }

        /// <summary>首次匹配时按剧情编号建立标签缓存</summary>
        private void BuildStoryTagsCache()
        {
            if (storyTagsCache != null) return;
            storyTagsCache = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var all = StoryDefineMgr.Instance?.GetAll();
            if (all == null) return;
            foreach (var s in all)
                storyTagsCache[s.ID] = s.Tags;
        }
    }
}
