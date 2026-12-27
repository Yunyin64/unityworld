using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>统一处理行为卡的绑定、获取、查询和使用，以及实际行动的创建。</summary>
    public class BehaviorMgr : IGameplayMgrBase
    {
        /// <summary>当前行为管理器。</summary>
        public static BehaviorMgr Instance { get; private set; }

        /// <summary>管理器名称。</summary>
        public string Name => "BehaviorMgr";

        /// <summary>行为管理器职责说明。</summary>
        public string Desc => "管理持有卡的行为能力与行动创建";

        /// <summary>登记当前行为管理器实例。</summary>
        public BehaviorMgr()
        {
            Instance = this;
        }

        /// <summary>在世界卡创建时，按同一份配置 ID 和同一个实例编号绑定行为。</summary>
        internal void BindCard(Card card)
        {
            var define = BehaviorCardDataMgr.Instance.Get(card.DefineId)
                ?? throw new InvalidDataException($"行为卡 {card.DefineId} 缺少同 ID 的 BehaviorCardDefine。");
            BehaviorCardMgr.Instance!.Add(card.Id, new BehaviorCard(card.Id, define));
        }

        /// <summary>依照本人的实际持卡顺序返回全部行为卡，闲置、上场和候补都保留。</summary>
        public IReadOnlyList<BehaviorCard> GetCards(int npcId)
        {
            var cards = NpcMgr.Instance?.CardSystem;
            if (cards == null || !cards.Contains(npcId)) return Array.Empty<BehaviorCard>();
            return cards.GetData(npcId).AllCards.Select(card => card.GetBehaviorCard()).OfType<BehaviorCard>().ToArray();
        }

        /// <summary>按角色和卡实例核对持有关系，避免同名牌或旧界面选择另一张牌。</summary>
        public BehaviorCard? GetCard(int npcId, int cardId)
        {
            var cards = NpcMgr.Instance?.CardSystem;
            if (cards == null || !cards.Contains(npcId) || !cards.GetData(npcId).AllCardIds.Contains(cardId)) return null;
            return BehaviorCardMgr.Instance?.GetById(cardId);
        }

        /// <summary>向指定修士发放行为卡，探索奖励也走同一套持卡登记。</summary>
        public BehaviorCard? GiveCard(int npcId, string defineId)
        {
            var cards = NpcMgr.Instance?.CardSystem;
            if (cards == null || !cards.Contains(npcId) ||
                CardDefineMgr.Instance.Get(defineId)?.Keywords?.Contains("Behavior") != true)
                return null;

            var card = cards.GainCard(cards.GetData(npcId), defineId);
            return card.GetBehaviorCard();
        }

        /// <summary>按实例从角色持有列表移除指定行为卡，并注销其全部关联数据。</summary>
        public bool RemoveCard(int npcId, int cardId)
        {
            if (GetCard(npcId, cardId) == null || NpcMgr.Instance.GetById(npcId) is not { } npc) return false;
            NpcMgr.Instance.CardSystem.RemoveCard(npc, cardId);
            return true;
        }

        /// <summary>按实例启动秒制行动。基础行为由专用入口处理，选择和整备时不直接执行。</summary>
        public bool UseCard(int npcId, int cardId, Rng? rng = null)
        {
            var card = GetCard(npcId, cardId);
            if (card == null || NpcMgr.Instance.GetById(npcId) is not { } npc) return false;
            var define = BehaviorCardDataMgr.Instance.Get(card.DefineId);
            if (define == null || define.IsBasicAction) return false;

            var system = NpcMgr.Instance.BehaviorSystem;
            if (!system.Contains(npcId) || (define.BehaviorIsPrimary && !system.IsIdle(npcId))) return false;
            var behaviorId = string.IsNullOrEmpty(define.BehaviorId) ? "None" : define.BehaviorId;
            var behavior = Create(behaviorId, define.BehaviorDuration,
                rng: rng ?? new Rng(WorldTime.FutureSeed(npcId + card.UsageCount)));
            SetStoryEntries(behavior, define);
            if (define.BehaviorIsPrimary)
            {
                if (!system.AddPrimary(npcId, behavior)) return false;
            }
            // 次要槽拒绝行动时不能扣次数或消耗行为卡。
            else if (!system.AddSecondary(npcId, behavior)) return false;

            // 特质或主槽冲突可能拒绝行动，只有成功后才消耗被选中的实例。
            card.UsageCount++;
            if (define.IsConsumable) NpcMgr.Instance.CardSystem.RemoveCard(npc, cardId);
            return true;
        }

        /// <summary>
        /// 根据 BehaviorId 创建对应的 BehaviorBase 子类实例
        /// </summary>
        /// <param name="behaviorId">行为 ID</param>
        /// <param name="duration">持续时间</param>
        /// <param name="storyEntries">Story 触发规则列表</param>
        /// <param name="rng">随机数生成器</param>
        /// <returns>行为实例</returns>
        public BehaviorBase Create(
            string behaviorId,
            float duration,
            List<BehaviorStoryEntry>? storyEntries = null,
            Rng? rng = null)
        {
            return behaviorId switch
            {
                MoveBehavior.BehaviorIdConstant => new MoveBehavior(duration, storyEntries, rng),
                PracticeBehavior.BehaviorIdConstant => new PracticeBehavior(duration, storyEntries, rng),
                ExploreBehavior.BehaviorIdConstant => new ExploreBehavior(duration, storyEntries, rng),
                WorkBehavior.BehaviorIdConstant => new WorkBehavior(duration, storyEntries, rng),
                SocialBehavior.BehaviorIdConstant => new SocialBehavior(duration, storyEntries, rng),
                _ => new ExtraBehavior(behaviorId, duration, storyEntries, rng)
            };
        }

        /// <summary>
        /// 将 BehaviorCardDefine 的生命周期规则转换为 BehaviorStoryEntry
        /// </summary>
        private static void SetStoryEntries(BehaviorBase behavior, BehaviorCardDefine define)
        {
            // OnStart
            if (define.OnStart != null)
            {
                var entries = ConvertToStoryEntries(define.OnStart, BehaviorStoryTrigger.OnStart);
                behavior.StoryEntries.AddRange(entries);
            }

            // OnEnd
            if (define.OnEnd != null)
            {
                var entries = ConvertToStoryEntries(define.OnEnd, BehaviorStoryTrigger.OnEnd);
                behavior.StoryEntries.AddRange(entries);
            }

            // OnInterrupt
            if (define.OnInterrupt != null)
            {
                var entries = ConvertToStoryEntries(define.OnInterrupt, BehaviorStoryTrigger.OnInterrupt);
                behavior.StoryEntries.AddRange(entries);
            }

            // OnTick
            if (define.OnTick != null && define.OnTick.Trigger != null)
            {
                var entry = new BehaviorStoryEntry
                {
                    Trigger = BehaviorStoryTrigger.OnTick,
                    Chance = define.OnTick.Chance,
                    StoryId = define.OnTick.Trigger.StoryIds?.Count > 0 ? define.OnTick.Trigger.StoryIds[0] : "",
                    StoryTags = define.OnTick.Trigger.StoryTags ?? new List<string>(),
                };
                behavior.StoryEntries.Add(entry);
            }

            // OnTimer
            if (define.OnTimer != null && define.OnTimer.Trigger != null)
            {
                var entry = new BehaviorStoryEntry
                {
                    Trigger = BehaviorStoryTrigger.OnTimer,
                    Delay = define.OnTimer.Delay,
                    StoryId = define.OnTimer.Trigger.StoryIds?.Count > 0 ? define.OnTimer.Trigger.StoryIds[0] : "",
                    StoryTags = define.OnTimer.Trigger.StoryTags ?? new List<string>(),
                };
                behavior.StoryEntries.Add(entry);
            }
        }

        /// <summary>
        /// 将 StoryTriggerRule 转换为 BehaviorStoryEntry 列表
        /// </summary>
        private static List<BehaviorStoryEntry> ConvertToStoryEntries(StoryTriggerRule rule, BehaviorStoryTrigger trigger)
        {
            var entries = new List<BehaviorStoryEntry>();

            // StoryIds 转换为独立 entry（每个 ID 一条）
            if (rule.StoryIds != null)
            {
                foreach (var storyId in rule.StoryIds)
                {
                    entries.Add(new BehaviorStoryEntry
                    {
                        Trigger = trigger,
                        StoryId = storyId,
                        StoryTags = new List<string>(),
                    });
                }
            }

            // StoryTags 转换为独立 entry
            if (rule.StoryTags != null && rule.StoryTags.Count > 0)
            {
                entries.Add(new BehaviorStoryEntry
                {
                    Trigger = trigger,
                    StoryId = "",
                    StoryTags = new List<string>(rule.StoryTags),
                });
            }

            return entries;
        }

        /// <summary>保留初始化入口。</summary>
        public void Init() { }

        /// <summary>保留世界启动回调。</summary>
        public void Begin() { }

        /// <summary>行为由角色行为槽推进。</summary>
        public void Tick(float deltaTime) { }

        /// <summary>保留帧更新回调。</summary>
        public void Update() { }

        /// <summary>保留渲染回调。</summary>
        public void Render(float dt) { }

        /// <summary>释放行为管理器实例。</summary>
        public void End() => Instance = null;

        /// <summary>输出行为卡实例统计。</summary>
        public void Log() => BehaviorCardMgr.Instance?.Log();
    }
}
