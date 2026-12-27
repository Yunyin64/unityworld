using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>已发生的一次故事。即使来自同一份定义，每次触发也有自己的身份和上下文。</summary>
    public sealed class Story : IEventListener
    {
        /// <summary>本次故事的实例编号，与答复使用的 EncounterId 一致。</summary>
        public long Id => Context.EncounterId;

        /// <summary>故事定义编号。</summary>
        public string DefineId => Context.StoryId;

        /// <summary>本次故事的来源。</summary>
        public StoryPoolSource SourcePool => Context.SourcePool;

        /// <summary>本次探索使用的卡实例，其他来源为空。</summary>
        public int? CardId => Context.CardId;

        internal StoryContext Context { get; }
        internal StoryDefine Define { get; }
        internal StoryPrompt? Prompt { get; set; }
        internal Npc? BattleOpponent { get; set; }

        /// <summary>本次迎战正式结算的结果。准备、取消和配装失败时为空。</summary>
        public CombatResult? BattleResult { get; private set; }

        private bool listening;
        private ScopeKey ListenerScope => new(Scope.Npc, Context.SubjectId);
        internal string? NextStoryId { get; private set; }

        // 保留通过 CanTrigger 的同一份 Lua 表，排队期间不重判，也不提前运行 Apply。
        private StoryEffectEntry? script;

        internal Story(StoryDefine define, StoryContext context, bool applied = false)
        {
            Define = define;
            Context = context;
            if (!applied) script = new StoryEffectEntry(define);
        }

        internal SaveModel.StoryRecord Capture() => new(Id, DefineId, SourcePool, Context.CurrentTime,
            CardId, Context.ActionCount, Prompt?.Options.Select(option => option.Id).ToArray());

        internal static Story Restore(Npc subject, SaveModel.StoryRecord row, Rng random)
        {
            var context = new StoryContext(subject, row.Source, row.Time, random, row.DefineId, row.Id,
                row.CardId, actionCount: row.ActionCount);
            return new Story(StoryDefineMgr.Instance.Get(row.DefineId), context, applied: row.VisibleOptions != null);
        }

        internal bool CanTrigger() => script!.CanRun(Context);

        // 只有轮到当前的故事才监听。候选和队尾实例不能响应前一场的通知。
        internal void Listen()
        {
            if (Define.TriggerTargets.Count == 0) return;
            listening = true;
            foreach (var eventId in Define.TriggerTargets.Keys)
                EventMgr.Instance.RegisterEvent($"Story#{Id}", eventId, ListenerScope, this);
        }

        internal void ReceiveBattleResult(CombatResult result)
        {
            BattleResult = result;
            EventMgr.Instance.TriggerEvent(BattleEvents[result.GetValue<CombatTeam>("WinnerTeam")], result,
                (Scope.Npc, Context.SubjectId));
        }

        // 培养战斗固定本人在甲方。没有获胜队伍时不能算作乙方获胜。
        private static readonly Dictionary<CombatTeam, string> BattleEvents = new()
        {
            [CombatTeam.TeamA] = "OnBattleVictory",
            [CombatTeam.TeamB] = "OnBattleDefeat",
            [CombatTeam.None] = "OnBattleDraw"
        };

        void IEventListener.OnEvent(string eventId, ScopeKey scope, object args)
        {
            if (!listening || NextStoryId != null) return;
            // 同一修士可能多次遇到同一模板。只认本次战斗交付的结果对象和对应事件。
            if (BattleOpponent != null || BattleEvents.Values.Contains(eventId, StringComparer.OrdinalIgnoreCase))
            {
                if (BattleResult == null || !ReferenceEquals(args, BattleResult) ||
                    eventId != BattleEvents[BattleResult.GetValue<CombatTeam>("WinnerTeam")]) return;
            }
            NextStoryId = Define.TriggerTargets[eventId].ID;
            // 战果回传和动作中的通知由发起方在广播结束后处理，避免重入当前动作。
            if (Prompt != null) StoryMgr.Instance.CompleteTriggeredStory(this);
        }

        internal void Apply()
        {
            using var action = script!;
            script = null;
            action.Apply(Context);
        }

        internal void Release()
        {
            if (listening)
            {
                listening = false;
                foreach (var eventId in Define.TriggerTargets.Keys)
                    EventMgr.Instance.RemoveEvent(eventId, ListenerScope, this);
            }
            BattleOpponent = null;
            script?.Dispose();
            script = null;
            Prompt?.Release();
            Prompt = null;
        }
    }
}
