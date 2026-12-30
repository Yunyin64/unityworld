using UnityWorld.Core;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public abstract partial class Stage
    {
        /// <summary>同一条事件链的诊断上限。超过上限时终止本场并报告最近的事件。</summary>
        public const int EventChainBudget = 10000;

        // 事件和入队时的来源一起出队。只把玩法上下文交给 Lua 和 EventMgr。
        private readonly Queue<(APIContext Context, PresentationOrigin? Origin)> eventQueue = new();
        /// <summary>当前尚未退出的卡牌发动栈</summary>
        private readonly Stack<ActivationScope> activationFrames = new();
        /// <summary>最近派发的事件诊断记录</summary>
        private readonly Queue<string> eventHistory = new();
        /// <summary>此刻正在派发的事件</summary>
        private APIContext? currentEvent;
        /// <summary>事件编号计数器</summary>
        private long nextEventId;
        /// <summary>已提交的最后一个事件编号，包含仍在排队的通知。</summary>
        internal long LastEventId => nextEventId;
        /// <summary>事件链编号计数器</summary>
        private long nextChainId;

        /// <summary>本场事件链中止的原因和最近事件。正常运行时为空。</summary>
        public string? EventFailure { get; private set; }

        /// <summary>本场已派发过的各条事件链中，单链处理的最大事件数。</summary>
        public int LargestEventChain { get; private set; }

        /// <summary>
        /// 触发本场玩法事件。每个事件先派给对应的 Lua 回调，
        /// 再通过 EventMgr 通知 C# 监听者。回调中新触发的事件排在队尾。
        /// </summary>
        public void TriggerEvent(string eventId, APIContext ctx)
        {
            var queued = ctx.CopyForEvent();
            PrepareEvent(eventId, queued);
            eventQueue.Enqueue((queued, CapturePresentationOrigin()));

            // 一张牌发动时，先让它提交本次发动产生的全部事件，再让监听者响应。
            if (activationFrames.Count == 0) DrainEvents();
        }

        private void PrepareEvent(string eventId, APIContext ctx)
        {
            ThrowIfEventAborted();
            ctx.Scene = this;
            ctx.EventName = eventId;
            ctx.EventId = ++nextEventId;
            AssignEventChain(ctx);
        }

        /// <summary>只允许受击者的在场效果同步修改本段伤害，不提交响应卡发动或全场广播。</summary>
        internal void DispatchBeforeDamage(StageNpc target, DamageInfo hit)
        {
            const string hook = "OnBeforeDamage";
            var cards = target.GetField().Where(card => card.HasHook(hook)).ToArray();
            if (cards.Length == 0) return;

            var ctx = new APIContext { Caster = target, SourceCard = hit.SourceCard };
            ctx.Set("DamageInfo", hit);
            PrepareEvent(hook, ctx);
            // 沿用当前命中的回放来源。扣层等普通通知仍入队，等全部卡处理完本段再派发。
            var previous = currentEvent;
            using (new ScopeExit(() => currentEvent = previous))
            {
                currentEvent = ctx;
                foreach (var card in cards)
                {
                    if (hit.Damage <= 0) break;
                    if (!card.HasFieldEffect || ctx.ActivationPath.Contains(card.Id)) continue;
                    using var activation = BeginActivation(card);
                    card.InvokeOwnHook(hook, ctx);
                }
            }
            if (IsDispatchIdle) DrainEvents();
        }

        /// <summary>只接受正在派发的事件，防止后续卡牌复用已经结束的受伤上下文。</summary>
        internal bool IsCurrentEvent(APIContext ctx) => ReferenceEquals(currentEvent, ctx);

        /// <summary>实际取得场上占格后，广播入场卡及其持有者。</summary>
        internal void NotifyCardEnteredField(StageCard card)
        {
            TriggerEvent("OnCardEnter", new APIContext { Caster = card.Owner, SourceCard = card });
        }

        // 伤害和场上增删可能在原卡出栈后才结算，仍须阻止其后续事件再次发动原卡。
        private (long ChainId, List<int> Path)? deferredActivation;

        internal (long ChainId, List<int> Path)? CaptureActivation()
        {
            if (activationFrames.TryPeek(out var frame) && ReferenceEquals(frame.TriggerEvent, currentEvent))
                return (frame.ChainId, frame.Path);
            return currentEvent?.Activation ?? deferredActivation;
        }

        internal IDisposable? EnterDeferredActivation((long ChainId, List<int> Path)? origin)
        {
            if (!origin.HasValue) return null;
            var previous = deferredActivation;
            deferredActivation = origin;
            return new ScopeExit(() => deferredActivation = previous);
        }

        /// <summary>继承发动或触发事件的链路，或开启新链</summary>
        internal void AssignEventChain(APIContext ctx)
        {
            if (CaptureActivation() is { } origin)
            {
                ctx.ChainId = origin.ChainId;
                ctx.ActivationPath = [.. origin.Path];
            }
            else ctx.ChainId = ++nextChainId;
        }

        /// <summary>按队列顺序派发事件并检查每条链的上限</summary>
        private void DrainEvents()
        {
            // 外层循环会处理新入队的事件，两个通道都完成之后才轮到下一件。
            if (currentEvent != null) return;
            ThrowIfEventAborted();

            var chains = new Dictionary<long, EventChain>();
            try
            {
                while (eventQueue.TryDequeue(out var queued))
                {
                    var ctx = queued.Context;
                    currentEvent = ctx;
                    using var presentation = EnterQueuedPresentationOrigin(ctx.EventId, queued.Origin);

                    if (!chains.TryGetValue(ctx.ChainId, out var chain))
                    {
                        chain = new EventChain();
                        chains.Add(ctx.ChainId, chain);
                    }
                    RecordDispatchedEvent(ctx, ++chain.Count);
                    var (original, respondedCards) = chain.GetResponses(ctx);

                    DispatchToLua(ctx, original, respondedCards);
                    DispatchToEventMgr(ctx);
                    ThrowIfEventAborted();
                }
            }
            finally
            {
                currentEvent = null;
                if (EventFailure != null) eventQueue.Clear();
            }
        }

        // 发动中的招式需要当场拿到配对许可和直击段数。批末仍走普通派发，等后续响应全部处理完。
        internal void TriggerContestEvent(string name, APIContext ctx)
        {
            if (IsDispatchIdle) { TriggerEvent(name, ctx); return; }
            PrepareEvent(name, ctx);
            var previous = currentEvent;
            using var restore = new ScopeExit(() => currentEvent = previous);
            currentEvent = ctx;
            DispatchToLua(ctx, ctx.CopyForEvent(), []);
            DispatchToEventMgr(ctx);
            ThrowIfEventAborted();
        }

        /// <summary>按场上顺序派发事件给卡牌和角色状态的 Lua 钩子</summary>
        private void DispatchToLua(APIContext ctx, APIContext original, HashSet<int> respondedCards)
        {
            var hookName = ctx.EventName;
            bool isSceneTick = hookName == "OnTick";
            foreach (var npc in OrderedParticipants)
            {
                if (isSceneTick && !npc.IsActive) continue;
                // 一名 NPC 的场上牌按行、列、Id 响应。回调可能改变场上牌，先取本次遍历的快照。
                var cards = npc.GetField()
                    .OrderBy(card => npc.Backpack.GetCardPosition(card.Id)?.Y ?? int.MaxValue)
                    .ThenBy(card => npc.Backpack.GetCardPosition(card.Id)?.X ?? int.MaxValue)
                    .ThenBy(card => card.Id).ToArray();
                foreach (var card in cards)
                {
                    card.DispatchStageEvent(hookName, ctx, original, respondedCards);
                    ThrowIfEventAborted();
                }

                // Modifier 的同名钩子由角色的局部 Tick 调用。
                if (isSceneTick) continue;
                foreach (var mod in npc.GetAllModifiers())
                {
                    if (mod.HasHook(hookName)) mod.CallLuaHook<bool>(hookName, mod.env, ctx);
                    ThrowIfEventAborted();
                }
            }
        }

        /// <summary>按施术角色与来源卡的作用域派发给 C# 监听者</summary>
        private static void DispatchToEventMgr(APIContext ctx)
        {
            // EventMgr 自行补上 Global；本场只提供这次事件涉及的 NPC 和卡牌作用域。
            var scopes = new List<(Scope scope, string id)>();
            if (ctx.Caster != null) scopes.Add((Scope.StageNpc, ctx.Caster.Id.ToString()));
            if (ctx.SourceCard != null) scopes.Add((Scope.StageCard, ctx.SourceCard.Id.ToString()));
            EventMgr.Instance?.TriggerEvent(ctx.EventName, ctx, scopes.ToArray());
        }

        // 每次排空队列时按 ChainId 分开计数和去重。同一 Tick 的独立发动可以再次触发同一张卡。
        private sealed class EventChain
        {
            /// <summary>本次排队派发中，这条事件链已取出的事件数。</summary>
            public int Count;
            /// <summary>按事件内容记录已响应的卡</summary>
            private readonly Dictionary<(string Name, StageNpc Caster, StageCard Card, StageNpcModifier Buff),
                List<(APIContext Original, HashSet<int> Cards)>> responsesBySource = new();

            /// <summary>取得这条链中，对同一来源和原始内容已响应的卡牌 Id。</summary>
            public (APIContext Original, HashSet<int> Cards) GetResponses(APIContext ctx)
            {
                var key = (ctx.EventName, ctx.Caster, ctx.SourceCard, ctx.SourceBuff);
                if (!responsesBySource.TryGetValue(key, out var responses))
                {
                    responses = new();
                    responsesBySource.Add(key, responses);
                }
                foreach (var response in responses)
                {
                    if (ctx.HasSameEventPayload(response.Original)) return response;
                }

                // 以派发前的目标、参数和占格为准。后续 Lua 对 ctx 的写入不能改变去重依据。
                var first = (ctx.CopyForEvent(), new HashSet<int>());
                responses.Add(first);
                return first;
            }
        }

        // 批次交互只能在当前发动和事件派发都结束时开始。
        /// <summary>是否已退出事件和卡牌发动栈</summary>
        internal bool IsDispatchIdle => currentEvent == null && activationFrames.Count == 0;

        /// <summary>检查卡牌是否已存在于发动栈</summary>
        internal bool IsActivating(StageCard card) => activationFrames.Any(frame => frame.Card == card);

        // 排队的监听者运行期间，原卡仍受重入保护，但监听者已经离开原卡的发动回调。
        /// <summary>检查卡牌是否正在当前触发上下文中发动</summary>
        internal bool IsExecutingActivation(StageCard card) => activationFrames.Any(frame =>
            frame.Card == card && ReferenceEquals(frame.TriggerEvent, currentEvent));

        /// <summary>入栈记录一次发动，防止同一卡重入</summary>
        internal IDisposable? BeginActivation(StageCard card, APIContext? trigger = null)
        {
            if (IsActivating(card)) return null;
            // 待发响应的 Apply 可能跨批发生。继续原事件链，防止同牌在后续事件中重入。
            trigger ??= currentEvent;
            var frame = new ActivationScope(this, card, currentEvent, trigger?.ChainId ?? ++nextChainId, trigger);
            activationFrames.Push(frame);
            return frame;
        }

        /// <summary>保存一次卡牌发动及其所属事件链</summary>
        private sealed class ActivationScope(Stage scene, StageCard card, APIContext? dispatch, long chainId, APIContext? trigger) : IDisposable
        {
            /// <summary>正在发动的卡牌。</summary>
            public StageCard Card { get; } = card;
            /// <summary>进入本次发动时正在派发的事件，独立发动时为空。</summary>
            public APIContext? TriggerEvent { get; } = dispatch;
            /// <summary>本次发动产生的事件所属的链。</summary>
            public long ChainId { get; } = chainId;
            /// <summary>从触发事件到当前卡的发动路径，供后续事件继承。</summary>
            public List<int> Path { get; } = trigger == null ? [card.Id] : [.. trigger.ActivationPath, card.Id];

            /// <summary>最外层发动结束时派发积压事件，随后释放当前卡的重入保护。</summary>
            public void Dispose()
            {
                try
                {
                    // 最外层发动要留在栈上直到队列排空，避免监听者再次发动原卡。
                    if (scene.activationFrames.Count == 1) scene.DrainEvents();
                }
                finally
                {
                    scene.activationFrames.Pop();
                }
            }
        }

        /// <summary>更新单链派发峰值并保存近期事件日志</summary>
        private void RecordDispatchedEvent(APIContext ctx, int count)
        {
            LargestEventChain = Math.Max(LargestEventChain, count);
            eventHistory.Enqueue($"Event={ctx.EventId} Chain={ctx.ChainId} {ctx.EventName} " +
                $"Caster={ctx.Caster?.Id} Source={ctx.SourceCard?.Id}:{ctx.SourceCard?.DefineId} " +
                $"Path=[{string.Join(",", ctx.ActivationPath)}]");
            if (eventHistory.Count > 64) eventHistory.Dequeue();
            if (count > EventChainBudget) AbortEventChain($"事件链超过诊断预算 {EventChainBudget}");
        }

        /// <summary>记录失败原因，标记本场结束并抛出异常</summary>
        internal void AbortEventChain(string reason)
        {
            EventFailure ??= $"局内事件链中止 Tick={CurrentTick}: {reason}; 最近事件: {string.Join(" | ", eventHistory)}";
            SetPhaseFinished();
            throw new InvalidOperationException(EventFailure);
        }

        /// <summary>让已中止的运转穿过 Lua 和 EventMgr 的异常处理，停止后续监听者。</summary>
        public void ThrowIfEventAborted()
        {
            if (EventFailure != null) throw new InvalidOperationException(EventFailure);
        }
    }
}
