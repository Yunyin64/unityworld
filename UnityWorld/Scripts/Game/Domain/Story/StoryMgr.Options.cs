using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public partial class StoryMgr
    {
        private readonly Dictionary<object, StoryPrompt> pending = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<object> presenting = new(ReferenceEqualityComparer.Instance);
        private long nextEncounter;

        internal Func<Train, string, (Npc? Opponent, string Issue)>? BattleReceiver { get; set; } =
            (train, template) => train.PrepareCombat(template);

        /// <summary>读取当前遭遇，重建窗口不会执行脚本。</summary>
        public StoryPrompt? GetPending(Npc npc) => pending.GetValueOrDefault(npc);

        /// <summary>宿命、行为或脚本直接触发，条件通过后只执行一次。</summary>
        public bool TriggerStory(string storyId, object subject, StoryPoolSource source = StoryPoolSource.Fate, Rng? rng = null)
        {
            var story = StoryDefineMgr.Instance.Get(storyId);
            if (story == null)
            {
                LogMgr.Instance.Warn("[StoryMgr] 找不到故事 {0}", storyId);
                return false;
            }
            if (subject == null || !CanPresent(story, subject)) return false;

            var context = new StoryContext(subject, source, currentTime, rng ?? random, storyId, ++nextEncounter);
            using var script = new StoryEffectEntry(story);
            if (!script.CanRun(context)) return false;
            return TriggerStory(script, context).Length == 0;
        }

        private bool CanPresent(StoryDefine story, object subject) =>
            story.IsHide || (!pending.ContainsKey(subject) && !presenting.Contains(subject));

        // 已在出发时检查过 CanTrigger。结算耗时后不能按新属性再筛一次。
        private string TriggerStory(StoryEffectEntry script, StoryContext context)
        {
            var story = (StoryDefine)script.Define;
            if (story.IsHide)
            {
                script.Apply(context);
                return "";
            }

            var prompt = new StoryPrompt(story, context);
            presenting.Add(context.Subject);
            try
            {
                script.Apply(context);
                foreach (var id in story.MergedOptionIds)
                    prompt.Scripts.Add(id, new StoryEffectEntry(StoryDefineMgr.Instance.GetOption(id)!));
                prompt.Refresh();
                if (prompt.Options.Count == 0) return prompt.EmptyReason;
                pending.Add(context.Subject, prompt);
            }
            finally
            {
                presenting.Remove(context.Subject);
                if (!ReferenceEquals(pending.GetValueOrDefault(context.Subject), prompt)) prompt.Release();
            }

            EventMgr.Instance.TriggerEvent("story.show", prompt);
            return "";
        }

        /// <summary>只接受本人仍在等待的选项。返回战前准备已接收的对手或本次拒绝原因。</summary>
        public (bool Accepted, Npc? Opponent, string Issue) TryChooseOption(Npc npc, StoryPrompt prompt, string optionId)
        {
            if (!ReferenceEquals(npc, NpcMgr.Instance.GetById(npc.Id)) ||
                !pending.TryGetValue(npc, out var current) || !ReferenceEquals(current, prompt))
                return (false, null, "这次遭遇已失效。");
            if (!prompt.Options.Any(option => option.Id == optionId))
                return (false, null, "这次遭遇没有此选项。");

            var script = prompt.Scripts[optionId];
            var context = prompt.Context.ForOption(optionId);
            if (!script.CanRun(context))
            {
                prompt.Refresh();
                if (prompt.Options.Count == 0)
                {
                    var reason = prompt.EmptyReason;
                    pending.Remove(npc);
                    prompt.Release();
                    return (false, null, reason);
                }
                EventMgr.Instance.TriggerEvent("story.show", prompt);
                return (false, null, "该选项的条件已改变，请重新选择。");
            }

            // 执行动作前摘下原记录。同步重入取不到它，链式触发却能正常发布下一条。
            pending.Remove(npc);
            try
            {
                script.Apply(context);
                if (context.Battle is { Opponent: null } refused)
                {
                    // 仅允许明确未接收且没有其他动作的单次交接重试。
                    if (context.ActionCount == 1 && ReferenceEquals(npc, NpcMgr.Instance.GetById(npc.Id)))
                        pending.Add(npc, prompt);
                    return (false, null, refused.Issue);
                }
                return (true, context.Battle?.Opponent, "");
            }
            finally
            {
                if (!ReferenceEquals(GetPending(npc), prompt)) prompt.Release();
            }
        }
    }
}
