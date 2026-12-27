using UnityWorld.Core;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>登记个人叙事数据。显示故事逐个处理，每名修士独立排队。</summary>
    public sealed class NpcSystemStory : NpcSystemBase<NpcStoryData>
    {
        protected override Dictionary<int, NpcStoryData> _dataTable { get; set; } = [];
        private Dictionary<int, SaveModel.NpcStoryRecord> pending = [];

        internal void Save(int[] ids)
        {
            var rows = ids.ToDictionary(id => id, id => GetData(id).Capture());
            SaveMgr.ValidateStoryPools(rows);
            SaveMgr.ValidateStoryQueues(rows, StoryMgr.Instance!.LastEncounter);
            SaveMgr.Write(nameof(NpcMgr), nameof(NpcMgr.StorySystem), rows);
        }

        internal void Load(IReadOnlySet<int> ids)
        {
            pending = SaveMgr.ReadTable<SaveModel.NpcStoryRecord>(nameof(NpcMgr), nameof(NpcMgr.StorySystem), ids);
            SaveMgr.ValidateStoryPools(pending);
        }

        internal void RestorePools(Npc npc) => Register(npc, NpcStoryData.RestorePools(pending[npc.Id]));

        internal void RestoreQueues(long lastEncounter, Rng random)
        {
            SaveMgr.ValidateStoryQueues(pending, lastEncounter);
            foreach (var (id, row) in pending)
            {
                var npc = NpcMgr.Instance.GetById(id);
                var data = GetData(id);
                if (row.Current is { } current)
                {
                    data.CurrentStory = Story.Restore(npc, current, random);
                    StoryMgr.RestoreChoice(data.CurrentStory, current.VisibleOptions!);
                }
                foreach (var queued in row.Waiting)
                    data.Waiting.Enqueue(Story.Restore(npc, queued, random));
            }
            pending.Clear();
        }

        /// <summary>新修士的两个故事池均为空。</summary>
        public override void OnEntityBorn(BirthContext context) => Register(context.MainNpc, new NpcStoryData());

        /// <summary>调度由 StoryMgr 驱动，培养中的修士也能收到到期的宿命。</summary>
        public override void OnTick(Npc npc, float deltaTime) { }

        /// <summary>注销时一并释放当前及排队故事持有的脚本。</summary>
        public override void Unregister(int npcId)
        {
            if (!_dataTable.Remove(npcId, out var data)) return;
            data.CurrentStory?.Release();
            data.CurrentStory = null;
            while (data.Waiting.TryDequeue(out var story)) story.Release();
            data.FatePool.Clear();
            data.KarmaPool.Clear();
        }

        internal void Clear()
        {
            pending.Clear();
            foreach (var id in _dataTable.Keys.ToArray()) Unregister(id);
        }

        internal List<(Npc Npc, string StoryId)> TakeDue(float currentTime)
        {
            var due = new List<(Npc, string)>();
            foreach (var npc in NpcMgr.Instance.GetAll())
            {
                var pool = GetData(npc.Id).FatePool;
                if (!pool.HasDue(currentTime)) continue;
                foreach (var id in pool.TakeDue(currentTime)) due.Add((npc, id));
            }
            return due;
        }

        internal void EndTraining(int npcId)
        {
            var data = GetData(npcId);
            data.KarmaPool.EndTraining();
            // 只撤销本轮探索带来的遭遇。其他途径到来的故事仍属于该修士。
            if (data.CurrentStory?.CardId != null)
            {
                data.CurrentStory.Release();
                data.CurrentStory = null;
            }
            if (!data.Waiting.Any(story => story.CardId != null)) return;
            var queued = data.Waiting.ToArray();
            data.Waiting.Clear();
            foreach (var story in queued)
            {
                if (story.CardId == null) data.Waiting.Enqueue(story);
                else story.Release();
            }
        }

        internal void Enqueue(int npcId, Story story) => GetData(npcId).Waiting.Enqueue(story);

        internal Story? StartNext(int npcId)
        {
            var data = GetData(npcId);
            if (data.CurrentStory != null || !data.Waiting.TryDequeue(out var story)) return null;
            data.CurrentStory = story;
            story.Listen();
            return story;
        }

        internal void FinishStory(Story story)
        {
            var data = GetData(story.Context.Subject.Id);
            if (data.CurrentStory != story) return;
            data.CurrentStory = null;
            story.Release();
        }

        // 处理期间仍占着当前故事，但暂时收起答复入口。同步触发只入队，旧按钮无法重入。
        internal sealed class StoryStep : IDisposable
        {
            private readonly NpcStoryData data;
            private readonly Story story;
            internal StoryPrompt Prompt { get; }

            internal StoryStep(NpcStoryData data)
            {
                this.data = data;
                story = data.CurrentStory!;
                Prompt = story.Prompt ?? new StoryPrompt(story.Define, story.Context);
                story.Prompt = null;
            }

            internal bool WaitForChoice()
            {
                if (data.CurrentStory != story) return false;
                story.Prompt = Prompt;
                return true;
            }

            internal void WaitForBattle(Npc opponent)
            {
                if (data.CurrentStory == story) story.BattleOpponent = opponent;
            }

            /// <summary>迎战后释放按钮和选项脚本，原故事留在当前位置等本场结果。</summary>
            public void Dispose()
            {
                if (story.Prompt == Prompt) return;
                Prompt.Release();
                if (data.CurrentStory != story || story.BattleOpponent != null) return;
                data.CurrentStory = null;
                story.Release();
            }
        }
    }
}
