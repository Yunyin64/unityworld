using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>统一处理行为卡的绑定、获取、查询和使用，以及实际行动的创建。</summary>
    public class BehaviorMgr : IGameplayMgrBase
    {
        /// <summary>移动行为的配置标识。</summary>
        public const string MoveId = "Move";
        /// <summary>探索行为的配置标识。</summary>
        public const string ExploreId = "Explore";
        /// <summary>工作行为的配置标识。</summary>
        public const string WorkId = "Work";
        /// <summary>修炼行为的配置标识。</summary>
        public const string PracticeId = "Practice";
        /// <summary>社交行为的配置标识。</summary>
        public const string SocialId = "Social";
        /// <summary>闭关疗伤行为的配置标识。</summary>
        public const string HealId = "Heal";

        /// <summary>当前行为管理器。</summary>
        public static BehaviorMgr Instance { get; private set; }

        /// <summary>管理器名称。</summary>
        public string Name => "BehaviorMgr";

        /// <summary>行为管理器职责说明。</summary>
        public string Desc => "管理行为卡的使用和玩法交接";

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
            var behavior = new BehaviorData
            {
                BehaviorId = string.IsNullOrEmpty(define.BehaviorId) ? "None" : define.BehaviorId,
                Duration = float.IsPositiveInfinity(define.BehaviorDuration) ? null : define.BehaviorDuration,
                Random = rng ?? new Rng(WorldTime.FutureSeed(npcId + card.UsageCount))
            };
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

        /// <summary>按实际持有的卡进入闭关玩法。准备和录制不提交，成功收功才消耗本次行为。</summary>
        public (PracticeResult? Result, string Issue) RunPractice(Npc npc, int cardId,
            Action<PracticeStage>? captureFrame = null)
        {
            var cultivation = CultivationMgr.Instance;
            var (stage, issue) = cultivation.PreparePractice(npc, cardId);
            if (stage == null) return (null, issue);
            stage.RunToEnd(captureFrame == null ? null : () => captureFrame(stage));
            return cultivation.SettlePractice(stage);
        }

        // 玩家指定的是某张卡，不能用同名卡或上一轮培养代替。检查通过也不占槽，玩法仍可拒绝。
        internal (BehaviorCard? Card, BehaviorCardDefine? Definition, string Issue) PrepareTrainingCard(
            Train train, int cardId, WorldDate expected, string behaviorId, string name)
        {
            if (WorldMgr.IsSavingOrLoading) return (null, null, WorldMgr.SaveBusyMessage);
            var manager = NpcMgr.Instance;
            int id = train.NpcId;
            if (!train.IsActive || !train.Actor.IsAlive)
                return (null, null, "当前修士不在培养中。");
            if (train.CurrentDate != expected) return (null, null, "培养日期已改变，请重新选择。");
            if (train.EncounterInProgress) return (null, null, "请先处理当前遭遇。");
            if (!manager.BehaviorSystem.IsIdle(id)) return (null, null, $"当前修士正忙，暂时无法{name}。");

            var card = GetCard(id, cardId);
            if (card == null || BehaviorCardDataMgr.Instance.Get(card.DefineId) is not { IsBasicAction: true } define ||
                define.BehaviorId != behaviorId) return (null, null, $"当前修士未持有这张{name}卡。");
            return (card, define, "");
        }

        // 基础卡在玩法确认有效后一次提交。探索未命中、没有可治伤势、闭关未完成都不进入这里。
        internal void CommitBasic(BehaviorCard card, Train? train, WorldDate? after, Action? settle = null)
        {
            int id = card.OwnerId;
            var define = BehaviorCardDataMgr.Instance.Get(card.DefineId);
            int weeks = train == null ? define.DurationWeeks : checked((int)(after!.ElapsedWeeks - train.CurrentDate.ElapsedWeeks));
            var action = new BehaviorData
            {
                BehaviorId = define.BehaviorId, IsWeeklyManaged = true, Duration = weeks,
                Random = new Rng(WorldTime.FutureSeed(id + card.UsageCount))
            };
            SetStoryEntries(action, define);
            var system = NpcMgr.Instance.BehaviorSystem;
            // 脚本中断时也不能留下一个既不会随世界过周、又不能继续的培养行为。
            using var release = new BasicSlot(system.GetData(id), action);
            system.StartPrimary(id, action);
            if (train != null)
                train.AdvanceTo(after!, practiceSettled: define.BehaviorId == PracticeId, action: action);
            else
            {
                // 独立闭关仍有完整的行动时序，不替角色推进大世界日期。
                for (int week = 0; week < weeks; week++) NpcSystemBehavior.Advance(id, action, 1);
            }

            settle?.Invoke();
            card.UsageCount++;
            system.CompletePrimary(id, action);
        }

        private readonly struct BasicSlot(NpcBehaviorData slots, BehaviorData action) : IDisposable
        {
            /// <summary>只清理本次未完成的行为，保留完成故事新启动的主行为。</summary>
            public void Dispose()
            {
                if (slots.PrimaryBehavior == action) slots.PrimaryBehavior = null;
            }
        }

        /// <summary>
        /// 将 BehaviorCardDefine 的生命周期规则转换为 BehaviorStoryEntry
        /// </summary>
        private static void SetStoryEntries(BehaviorData behavior, BehaviorCardDefine define)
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
                    StoryTags = [.. define.OnTick.Trigger.StoryTags ?? []],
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
                    StoryTags = [.. define.OnTimer.Trigger.StoryTags ?? []],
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
