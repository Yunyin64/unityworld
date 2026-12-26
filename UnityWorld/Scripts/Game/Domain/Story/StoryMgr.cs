using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;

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
        public float KarmaTriggerInterval { get; set; } = 30f;

        private readonly Dictionary<int, FatePool> fatePools = [];
        private readonly Dictionary<int, KarmaPool> karmaPools = [];
        private readonly Dictionary<int, (string OpeningId, HashSet<string> Drawn)> finitePools = [];
        private readonly Rng random;
        private float karmaTimer;
        private float currentTime;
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
            karmaTimer = 0;
            currentTime = 0;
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
            currentTime += deltaTime;
            foreach (var pool in fatePools.Values.ToArray()) pool.Tick(currentTime);

            karmaTimer += deltaTime;
            if (karmaTimer < KarmaTriggerInterval) return;
            karmaTimer = 0;
            TriggerAllKarmaPools();
        }

        /// <summary>保留帧更新回调。</summary>
        public void Update() { }

        /// <summary>保留渲染回调。</summary>
        public void Render(float dt) { }

        /// <summary>在 Lua 环境销毁前释放仍在等待的选项。</summary>
        public void End()
        {
            foreach (var prompt in pending.Values) prompt.Release();
            pending.Clear();
            presenting.Clear();
            fatePools.Clear();
            karmaPools.Clear();
            finitePools.Clear();
            storyTagsCache = null;
            Instance = null;
        }

        /// <summary>当前世界不跨进程保存叙事。</summary>
        public IEnumerator Save() { yield break; }

        /// <summary>当前世界不跨进程加载叙事。</summary>
        public IEnumerator Load() { yield break; }

        internal void RemoveSubject(int id, Npc? npc)
        {
            if (npc != null && pending.Remove(npc, out var prompt)) prompt.Release();
            fatePools.Remove(id);
            karmaPools.Remove(id);
            finitePools.Remove(id);
        }

        internal void EndTraining(Npc npc)
        {
            // 只撤下本轮开局注入的条目，保留后来加入的普通事件和独立的宿命。
            if (finitePools.Remove(npc.Id, out var finite))
                karmaPools[npc.Id].Remove(finite.OpeningId);
            if (GetPending(npc)?.CardId != null && pending.Remove(npc, out var prompt)) prompt.Release();
        }

        /// <summary>向指定修士的宿命池添加条目。</summary>
        public void AddToFatePool(int npcId, float triggerTime, string storyId)
        {
            if (!fatePools.TryGetValue(npcId, out var pool))
            {
                pool = new FatePool();
                pool.OnTrigger = (id, _) => TriggerStory(id, NpcMgr.Instance.GetById(npcId));
                fatePools.Add(npcId, pool);
            }
            pool.Add(triggerTime, storyId);
        }

        /// <summary>向指定修士的劫缘池追加事件。有限池按故事 ID 只登记一次。</summary>
        public void AddToKarmaPool(int npcId, string storyId, float weight, List<StoryCondition>? conditions = null)
        {
            if (!karmaPools.TryGetValue(npcId, out var pool))
            {
                pool = new KarmaPool();
                karmaPools.Add(npcId, pool);
            }
            if (finitePools.TryGetValue(npcId, out var finite) && (finite.Drawn.Contains(storyId) || pool.Contains(storyId))) return;
            pool.Add(storyId, weight, conditions);
        }

        internal void StartFinitePool(int npcId, string firstStoryId)
        {
            finitePools.Add(npcId, (firstStoryId, []));
            AddToKarmaPool(npcId, firstStoryId, 1);
        }

        internal int KarmaCount(int npcId) => karmaPools.GetValueOrDefault(npcId)?.Count ?? 0;

        private void TriggerAllKarmaPools()
        {
            foreach (int npcId in karmaPools.Keys.ToArray())
            {
                if (TrainMgr.Instance.GetByNpcId(npcId) != null) continue;
                if (NpcMgr.Instance.GetById(npcId) is { } npc) TryDrawKarma(npc);
            }
        }

        /// <summary>筛选、抽取、提交行动，再触发选中的故事。无候选时不提交行动。</summary>
        internal (string? StoryId, string Issue) TryDrawKarma(Npc npc, int? cardId = null, Action? commit = null)
        {
            if (pending.ContainsKey(npc) || presenting.Contains(npc)) return (null, "请先处理当前遭遇。");
            if (!karmaPools.TryGetValue(npc.Id, out var pool) || pool.Count == 0)
                return (null, "当前已无可探索的事件。");

            var origin = new StoryContext(npc, StoryPoolSource.Karma, currentTime, random, "", ++nextEncounter, cardId);
            var candidates = new Dictionary<string, (StoryEffectEntry Script, StoryContext Context)>();
            bool CanTrigger(string id)
            {
                if (candidates.ContainsKey(id)) return true;
                var story = StoryDefineMgr.Instance.Get(id);
                var script = new StoryEffectEntry(story);
                var context = new StoryContext(npc, origin.SourcePool, origin.CurrentTime, random, id, origin.EncounterId, cardId);
                candidates.Add(id, (script, context));
                if (script.CanRun(context)) return true;
                candidates.Remove(id);
                script.Dispose();
                return false;
            }

            try
            {
                var selected = pool.TryTrigger(random, origin, CanTrigger);
                if (selected == null) return (null, "暂时没有满足条件的事件。");
                var (script, context) = candidates[selected.StoryId];
                if (finitePools.TryGetValue(npc.Id, out var finite))
                {
                    finite.Drawn.Add(selected.StoryId);
                    pool.Remove(selected.StoryId);
                }
                commit?.Invoke();
                return (selected.StoryId, TriggerStory(script, context));
            }
            finally
            {
                foreach (var candidate in candidates.Values) candidate.Script.Dispose();
            }
        }

        /// <summary>
        /// 通过 Tags 触发匹配标签数量最多的 Story
        /// </summary>
        public void TriggerStoryByTags(List<string> tags, object subject, StoryPoolSource source = StoryPoolSource.Karma, Rng? rng = null)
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
