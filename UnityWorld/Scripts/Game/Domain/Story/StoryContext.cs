using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>一次叙事调用的事实。世界 API 的参数区独立，不会改写原故事或原角色。</summary>
    public sealed class StoryContext : ContextBase
    {
        /// <summary>实际触发主体。</summary>
        public Npc Subject { get; }

        /// <summary>主体是修士时，供世界 API 使用的实例编号。</summary>
        public string SubjectId => Subject.Id.ToString();

        /// <summary>触发来源。</summary>
        public StoryPoolSource SourcePool { get; }

        /// <summary>出发时刻，刷新选项时不变。</summary>
        public float CurrentTime { get; }

        /// <summary>同一世界中的遭遇编号。</summary>
        public long EncounterId { get; }

        /// <summary>原故事定义 ID。</summary>
        public string StoryId { get; }

        /// <summary>判断或提交选项时的定义 ID。</summary>
        public string? OptionId { get; }

        /// <summary>由行为发起时选中的卡实例。</summary>
        public int? CardId { get; }

        /// <summary>动作共享本次随机序列，条件不提供随机源。</summary>
        public Rng? Rng { get; }

        internal bool IsCondition => Rng == null;
        internal int ActionCount { get; private set; }
        internal (Npc? Opponent, string Issue)? Battle { get; set; }

        internal StoryContext(Npc subject, StoryPoolSource source, float time, Rng? rng,
            string storyId, long encounterId, int? cardId = null, string? optionId = null, int actionCount = 0)
        {
            Subject = subject;
            SourcePool = source;
            CurrentTime = time;
            Rng = rng;
            StoryId = storyId;
            EncounterId = encounterId;
            CardId = cardId;
            OptionId = optionId;
            ActionCount = actionCount;
        }

        internal StoryContext ForStory(string id) =>
            new(Subject, SourcePool, CurrentTime, Rng, id, EncounterId, CardId);

        internal StoryContext ForOption(string id) =>
            new(Subject, SourcePool, CurrentTime, Rng, StoryId, EncounterId, CardId, id);

        internal StoryContext ForCondition() =>
            new(Subject, SourcePool, CurrentTime, null, StoryId, EncounterId, CardId, OptionId);

        internal void BeginApi(APIFuncAttribute api)
        {
            if (api.ApiType == APIType.Action) ActionCount++;
            _causes.Remove("Result");
        }

        internal void EndApi()
        {
            // 包装函数在 Execute 返回后读 Result。其余临时实参不能污染同一脚本的下次调用。
            bool hasResult = _causes.TryGetValue("Result", out var result);
            _causes.Clear();
            if (hasResult) _causes["Result"] = result;
        }
    }
}
