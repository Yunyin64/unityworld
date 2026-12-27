using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    public partial class StoryMgr
    {
        internal Func<Train, string, (Npc? Opponent, string Issue)>? BattleReceiver { get; set; } =
            (train, template) => train.PrepareCombat(template);

        /// <summary>只读当前能答复的故事。排队中、执行中和已离开的修士都没有可用按钮。</summary>
        public StoryPrompt? GetPending(Npc npc) =>
            NpcMgr.Instance.GetById(npc.Id) == npc ? npc.CurrentStory?.Prompt : null;

        /// <summary>宿命、行为和脚本触发事件。返回成功表示已执行或已进入本人的处理队列。</summary>
        public bool TriggerStory(string storyId, Npc subject, StoryPoolSource source = StoryPoolSource.Fate, Rng? rng = null)
        {
            if (subject == null || NpcMgr.Instance.GetById(subject.Id) != subject) return false;
            if (!StoryDefineMgr.Instance.Contains(storyId))
            {
                LogMgr.Instance.Warn("[StoryMgr] 找不到故事 {0}", storyId);
                return false;
            }

            var story = CreateStory(storyId, subject, source, rng ?? random);
            return story != null && Dispatch(story).Length == 0;
        }

        private Story? CreateStory(string storyId, Npc subject, StoryPoolSource source, Rng rng)
        {
            var origin = new StoryContext(subject, source, schedule.CurrentTime, rng, storyId, ++schedule.LastEncounter);
            using var candidates = new StoryCandidates(origin);
            return candidates.CanTrigger(storyId) ? candidates.Take(storyId) : null;
        }

        // 后续故事有独立编号，沿用原主体、来源和随机序列，不再消费探索卡。
        // 即便目标是隐形故事，也须等排在前面的来访处理完再执行动作。
        private void EnqueueFollowUp(Story story)
        {
            if (story.NextStoryId is not { } target) return;
            var npc = story.Context.Subject;
            var next = CreateStory(target, npc, story.SourcePool, story.Context.Rng!);
            if (next != null) NpcMgr.Instance.StorySystem.Enqueue(npc.Id, next);
        }

        internal void CompleteTriggeredStory(Story story)
        {
            var npc = story.Context.Subject;
            if (NpcMgr.Instance.GetById(npc.Id) != npc || npc.CurrentStory != story) return;
            var previous = story.Prompt;
            NpcMgr.Instance.StorySystem.FinishStory(story);
            EnqueueFollowUp(story);
            // 外部通知可结束尚在显示的故事。即使后续没有弹窗，也要撤下原来的按钮。
            if (previous != null) EventMgr.Instance.TriggerEvent("story.closed", previous);
            ProcessNext(npc);
        }

        private string Dispatch(Story story)
        {
            if (story.Define.IsHide)
            {
                story.Apply();
                return "";
            }

            var npc = story.Context.Subject;
            NpcMgr.Instance.StorySystem.Enqueue(npc.Id, story);
            return ProcessNext(npc);
        }

        // 已发生的故事不重判触发条件。轮到它才执行动作，随后用最新的角色状态筛选选项。
        internal string ProcessNext(Npc npc)
        {
            if (TrainMgr.Instance.GetByNpcId(npc.Id)?.Opponent != null) return "";
            var system = NpcMgr.Instance.StorySystem;
            string issue = "";
            while (system.StartNext(npc.Id) is { } story)
            {
                using var step = new NpcSystemStory.StoryStep(npc.StoryData);
                story.Apply();
                if (NpcMgr.Instance.GetById(npc.Id) != npc || npc.CurrentStory != story) break;
                if (story.NextStoryId != null || story.Define.IsHide)
                {
                    EnqueueFollowUp(story);
                    continue;
                }
                var prompt = step.Prompt;
                BindOptions(story, prompt);
                prompt.Refresh();
                if (prompt.Options.Count == 0)
                {
                    issue = prompt.EmptyReason;
                    LogMgr.Instance.Warn("[Story] {0}", issue);
                    continue;
                }
                if (step.WaitForChoice()) EventMgr.Instance.TriggerEvent("story.show", prompt);
                break;
            }
            return issue;
        }

        private static void BindOptions(Story story, StoryPrompt prompt)
        {
            foreach (var id in story.Define.MergedOptionIds)
                prompt.Scripts.Add(id, new StoryEffectEntry(StoryDefineMgr.Instance.GetOption(id)!));
        }

        // 不调用 Dispatch、ProcessNext 或 Refresh。原动作、触发条件和战果均不能重放。
        internal static void RestoreChoice(Story story, string[] visible)
        {
            var prompt = new StoryPrompt(story.Define, story.Context);
            story.Prompt = prompt;
            BindOptions(story, prompt);
            prompt.RestoreOptions(visible);
            story.Listen();
        }

        /// <summary>只接受本人的当前选择。处理完本次答复后才允许下一条故事执行。</summary>
        public (bool Accepted, Npc? Opponent, string Issue) TryChooseOption(Npc npc, StoryPrompt prompt, string optionId)
        {
            if (WorldMgr.IsSavingOrLoading) return (false, null, WorldMgr.SaveBusyMessage);
            if (prompt == null || GetPending(npc) != prompt)
                return (false, null, "这次遭遇已失效。");
            if (!prompt.Options.Any(option => option.Id == optionId))
                return (false, null, "这次遭遇没有此选项。");

            var result = ApplyOption(npc, prompt, optionId);
            if (NpcMgr.Instance.GetById(npc.Id) == npc && npc.CurrentStory == null)
            {
                var issue = ProcessNext(npc);
                if (result.Issue.Length == 0) result.Issue = issue;
            }
            return result;
        }

        private (bool Accepted, Npc? Opponent, string Issue) ApplyOption(Npc npc, StoryPrompt prompt, string optionId)
        {
            var data = npc.StoryData;
            using var step = new NpcSystemStory.StoryStep(data);
            var script = prompt.Scripts[optionId];
            var context = prompt.Context.ForOption(optionId);
            if (!script.CanRun(context))
            {
                prompt.Refresh();
                if (prompt.Options.Count == 0) return (false, null, prompt.EmptyReason);
                if (step.WaitForChoice()) EventMgr.Instance.TriggerEvent("story.show", prompt);
                return (false, null, "该选项的条件已改变，请重新选择。");
            }

            script.Apply(context);
            if (context.Battle is { Opponent: null } refused)
            {
                // 只有唯一的交接动作被明确拒绝时才能原样重试。
                if (context.ActionCount == 1) step.WaitForChoice();
                return (false, null, refused.Issue);
            }
            if (data.CurrentStory is { NextStoryId: not null } story) EnqueueFollowUp(story);
            else if (context.Battle?.Opponent is { } opponent) step.WaitForBattle(opponent);
            return (true, context.Battle?.Opponent, "");
        }
    }
}
