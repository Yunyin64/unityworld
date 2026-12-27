using UnityWorld.Core;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>一名修士的个人故事池和已发生的显示事件。</summary>
    public sealed class NpcStoryData : IDomainDataBase
    {
        /// <summary>尚未到期的宿命。</summary>
        public FatePool FatePool { get; private init; } = new();

        /// <summary>仍可抽取的劫缘。</summary>
        public KarmaPool KarmaPool { get; private init; } = new();

        /// <summary>正在执行动作或等待本人答复的故事。</summary>
        public Story? CurrentStory { get; internal set; }

        /// <summary>按发生顺序等待处理的故事，不包含当前故事。</summary>
        public IReadOnlyCollection<Story> PendingStories => Waiting;

        internal Queue<Story> Waiting { get; private init; } = new();

        internal SaveModel.NpcStoryRecord Capture() => new(FatePool.Capture(), KarmaPool.Capture(),
            CurrentStory?.Capture(), Waiting.Select(story => story.Capture()).ToArray());

        internal static NpcStoryData RestorePools(SaveModel.NpcStoryRecord row) => new()
        {
            FatePool = FatePool.Restore(row.Fate),
            KarmaPool = KarmaPool.Restore(row.Karma)
        };

        /// <summary>复制池与队列容器，沿用已发生的故事实例，不创建新的答复机会。</summary>
        public NpcStoryData Clone() => new()
        {
            FatePool = FatePool.Clone(),
            KarmaPool = KarmaPool.Clone(),
            CurrentStory = CurrentStory,
            Waiting = new Queue<Story>(Waiting)
        };

        IDomainDataBase IDomainDataBase.Clone() => Clone();

        /// <summary>输出个人故事池、当前故事和排队顺序。</summary>
        public void Log() => LogMgr.Instance.Dbg("宿命 {0}，劫缘 {1}，当前 {2}，待处理 {3}",
            FatePool.Count, KarmaPool.Count, CurrentStory == null ? "无" : $"{CurrentStory.DefineId}#{CurrentStory.Id}",
            string.Join("、", Waiting.Select(story => $"{story.DefineId}#{story.Id}")));
    }

    public partial class Npc
    {
        /// <summary>本人的当前故事，执行动作期间仍然占用该位置。</summary>
        public Story? CurrentStory => StoryData.CurrentStory;

        /// <summary>本人的待处理故事，按先后顺序排列。</summary>
        public IReadOnlyCollection<Story> PendingStories => StoryData.PendingStories;
    }
}
