using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public partial class StageNpc
    {
        /// <summary>当前能与对方配对的待发。后招不能越过队首接招。</summary>
        public ContestData PendingSlot => Scene is CombatStage && BattleData.PendingSlots.TryPeek(out var head) ? head : null;

        // 响应可以在本方未扫描时出招。已尝试过的单独一招留到下一批。
        private bool HasNewPending => BattleData.PendingChanged || BattleData.PendingSlots.Count > 1;

        // 同批先配对，再由后招催出前招。回调产生的新招下一轮单独处理。
        internal static void ResolvePending(IReadOnlyList<StageNpc> participants,
            IReadOnlyList<StageNpc>? due = null, IReadOnlyList<StageNpc>? endingRounds = null)
        {
            HashSet<(ContestData, ContestData)>? attempted = null;
            for (int pass = 1; ; pass++)
            {
                List<(StageNpc Owner, ContestData Own, StageNpc Target, ContestData Other, bool Followup)>? pairs = null;
                foreach (var owner in participants)
                {
                    if (!owner.HasNewPending && due?.Contains(owner) != true) continue;
                    if (pass > Stage.EventChainBudget)
                        owner.Scene.AbortEventChain($"连续响应出招超过诊断预算 {Stage.EventChainBudget}");
                    var data = owner.BattleData;
                    data.PendingChanged = false;
                    if (!data.PendingSlots.TryPeek(out var own)) continue;
                    var target = owner.GetTarget();
                    (pairs ??= []).Add((owner, own, target, target?.PendingSlot, data.PendingSlots.Count > 1));
                }
                if (pairs == null) break;
                due = null;

                foreach (var (owner, own, target, other, _) in pairs)
                {
                    if (other == null) continue;
                    if ((attempted ??= []).Add(owner.Id < target.Id ? (own, other) : (other, own)))
                        owner.TryContest(own, target, other);
                }
                foreach (var pair in pairs)
                    if (pair.Followup && pair.Owner.PendingSlot == pair.Own)
                        pair.Owner.ForceOwnPending();
            }

            if (endingRounds != null)
                foreach (var npc in endingRounds) npc.ForceOwnPending();
        }

        /// <summary>双方均可行动且有待发时进入拼点结算</summary>
        public void ProcessContest()
        {
            var target = GetTarget();
            if (!IsActive || target == null || !target.IsActive || PendingSlot == null || target.PendingSlot == null) return;
            TryContest(PendingSlot, target, target.PendingSlot);
        }

        /// <summary>用本次发动的招式或本方队首尝试接对方队首，取消或换招时保留双方待发。</summary>
        public bool TryContest(ContestData own, StageNpc target, ContestData other)
        {
            bool immediate = Scene.IsExecutingActivation(own.SourceCard);
            if (!immediate && !Scene.IsDispatchIdle) return false;
            bool IsCurrentPair() => (immediate || PendingSlot == own) && GetTarget() == target && target.PendingSlot == other;
            if (!IsCurrentPair() || !Battle.TryContestPair(own, other) || !IsCurrentPair())
                return false;

            ResolveContest(immediate ? own : TakePending(), target.TakePending());
            return true;
        }

        /// <summary>后招催出和本方轮末都只结算当前队首。</summary>
        internal void ForceOwnPending()
        {
            if (!IsActive || PendingSlot == null) return;
            var current = TakePending(promote: false);
            var slots = BattleData.PendingSlots;
            if (slots.Count == 0) Log($"轮末强制 owner={Id} 卡={current.SourceCard.DefineId}");
            var waiting = slots.ToArray();
            slots.Clear();
            Straight(current);
            // 直击回调可以占据空槽。原定接替的后招不能覆盖回调的新招。
            for (int i = 0; i < waiting.Length; i++)
                if (Scene.IsFinished || !IsActive || (i == 0 && slots.Count != 0))
                    CancelContestCard(waiting[i], "PendingUnavailable");
                else AddContestData(waiting[i]);
        }

        // 取消只结束待发，不执行 Apply。沿用本卡的 Lua 分派，让关键词处理收尾。
        /// <summary>清空待发槽并恢复来源卡的充能阶段，派发取消事件</summary>
        internal void CancelPending(string reason)
        {
            var slots = BattleData.PendingSlots;
            if (slots.Count == 0) return;
            var pending = slots.ToArray();
            slots.Clear();
            BattleData.PendingChanged = false;
            Scene.RecordPending(pending[0], false, reason);
            foreach (var contest in pending) CancelContestCard(contest, reason);
        }

        /// <summary>通知来源卡，它提交的待发拼点已被撤销。</summary>
        internal void CancelContestCard(ContestData contest, string reason)
        {
            var card = contest.SourceCard;
            var ctx = card.CreateCtx("Reason", reason);
            card.CallMainKeyword("OnPendingCancelled", ctx);
            card.CallLua("OnPendingCancelled", ctx);
        }

        /// <summary>取出队首，下一招接替它成为当前待发。</summary>
        internal ContestData TakePending(bool promote = true)
        {
            if (!BattleData.PendingSlots.TryDequeue(out var data)) return null;
            BattleData.PendingChanged = false;
            Scene.RecordPending(data, false, "Taken");
            data.SourceCard.SetPhase(StageCardPhase.Active);
            if (promote && PendingSlot is { } next) Scene.RecordPending(next, true, "Entered");
            return data;
        }

        /// <summary>
        /// 攻击未配对时全额直击，防御未配对时只收招。
        /// </summary>
        public CombatResult Straight(ContestData contestData) =>
            ResolveUnpairedContest(contestData, contestData.OwnerNpc.GetTarget());

        /// <summary>按本次预定目标处理未配对的攻击或防御。</summary>
        public CombatResult ResolveUnpairedContest(ContestData contestData, StageNpc target)
        {
            using var action = Scene.EnterContest(contestData);
            using var activation = Scene.EnterDeferredActivation(contestData.Context.Activation);
            var ret = new CombatResult();
            if (contestData.IsAttackType && target is { IsActive: true })
            {
                var straightContext = contestData.SourceCard.CreateCtx("ContestData", contestData);
                straightContext.Set("ContestType", contestData.ContestType.ToString());
                Scene.TriggerContestEvent("OnStraight", straightContext);
                Log($"  直击: {contestData} → [{target.GetName()}]");
                Scene.TriggerEvent("OnAttack", new APIContext { Caster = this, SourceCard = contestData.SourceCard, Scene = Scene });
                QueueAttackDamage(contestData, target, contestData.FinalValue);
            }
            contestData.SourceCard.ApplyEffect(contestData.Context.TriggerEvent);
            return ret;
        }

        // 每段从相同的基础值开始，独立消费一次性增伤；不能复制已经经过 DamageOut 的数值。
        private static int QueueAttackDamage(ContestData attack, StageNpc target, long baseDamage)
        {
            int count = attack.Context.GetValue("DamageCount", 1);
            for (int i = 0; i < count; i++)
                target.AddDamage(new DamageInfo(attack)
                {
                    TargetNpc = target, Damage = Math.Max(0, baseDamage), ActivationOrigin = attack.Context.Activation
                });
            return count;
        }

        /// <summary>普通攻防依次进入待发，只有队首显示在槽中。</summary>
        public void AddContestData(ContestData data)
        {
            if (data.OwnerNpc != this) throw new InvalidOperationException("待发数据所属者不匹配。");
            data.SourceCard.SetPhase(StageCardPhase.InPending);
            BattleData.PendingSlots.Enqueue(data);
            if (BattleData.PendingSlots.Count > 1) return;
            // 后招接替队首时已经参加过本批调度，不能再向刚取消配对的对手发起一次尝试。
            BattleData.PendingChanged = Scene.IsExecutingActivation(data.SourceCard);
            Scene.RecordPending(data, true, "Entered");
        }

        /// <summary>
        /// 对拼结算：按差值生成基础伤害，由双方来源卡的关键词修正后提交。
        /// </summary>
        public CombatResult ResolveContest(ContestData contestA, ContestData contestB)
        {
            var ret = new CombatResult();
            if (contestA == null || contestB == null)
            {
                Log("  对拼跳过：双方待发数据未齐全");
                ret.Set("IsEmpty", true);
                return ret;
            }

            var npcA = contestA.OwnerNpc;
            var npcB = contestB.OwnerNpc;
            if (!Scene.IsDispatchIdle && !Scene.IsExecutingActivation(contestA.SourceCard))
                throw new InvalidOperationException("普通武招只能在战斗事件处理结束后的批次边界进行配对。");

            using var action = Scene.EnterContest(contestA, contestB);
            // 先处理场上牌的修正，再让来源卡按实际对手修正本次拼点，最后处理角色状态。
            ApplyPairedContestKeywords(contestA);
            ApplyPairedContestKeywords(contestB);
            var contestContextA = ApplySourceContestModifier(contestA, contestB);
            var contestContextB = ApplySourceContestModifier(contestB, contestA);
            // 来源卡已由 ApplySourceContestModifier 处理，本次全场修正只遍历其余卡牌。
            npcB.ModifyHook("PairedContest", contestContextB, contestContextB.SourceCard);
            npcA.ModifyHook("PairedContest", contestContextA, contestContextA.SourceCard);
            contestA.ContestValue = contestA.FinalValue;
            contestB.ContestValue = contestB.FinalValue;

            // 对拼事件报告本次配对的参与者、来源卡与类型。
            var pairedContext = new APIContext { Caster = npcA, SourceCard = contestA.SourceCard, Scene = Scene };
            pairedContext.Set("ContestA", npcA);
            pairedContext.Set("ContestB", npcB);
            pairedContext.Set("ContestCardA", contestA.SourceCard);
            pairedContext.Set("ContestCardB", contestB.SourceCard);
            pairedContext.Set("ContestTypeA", contestA.ContestType.ToString());
            pairedContext.Set("ContestTypeB", contestB.ContestType.ToString());
            using (Scene.EnterDeferredActivation(contestA.Context.Activation))
                Scene.TriggerEvent("OnContest", pairedContext);
            int valueA = contestA.FinalValue;
            int valueB = contestB.FinalValue;

            // 用最终拼点判定对拼结果，表现和结算共用同一次比较。
            int comparison = valueA.CompareTo(valueB);
            bool isDraw = comparison == 0;
            int overflow = Math.Abs(valueA - valueB);
            Scene.RecordContest(contestA, contestB, comparison, overflow);

            Log($"  对拼: [{npcA.GetName()}]{contestA} vs [{npcB.GetName()}]{contestB}");

            pairedContext.Set("IsDraw", isDraw);
            pairedContext.Set("Overflow", overflow);
            pairedContext.Set("ContestValueA", valueA);
            pairedContext.Set("ContestValueB", valueB);
            if (isDraw)
            {
                Log("    平局，差值=0，无伤害");
                ret.Set("IsDraw", true);
            }
            else
            {
                var winnerContest = comparison > 0 ? contestA : contestB;
                var loserContest = comparison > 0 ? contestB : contestA;
                var winner = winnerContest.OwnerNpc;
                var loser = loserContest.OwnerNpc;

                // 有胜负时，事件主体和来源卡取胜方。
                pairedContext.Caster = winner;
                pairedContext.SourceCard = winnerContest.SourceCard;
                pairedContext.Set("Winner", winner);
                pairedContext.Set("Loser", loser);
                pairedContext.Set("WinnerType", winnerContest.ContestType);
                pairedContext.Set("WinnerTypeName", winnerContest.ContestType.ToString());
                pairedContext.Set("LoserType", loserContest.ContestType);
                pairedContext.Set("LoserTypeName", loserContest.ContestType.ToString());
                pairedContext.Set("WinnerValue", Math.Max(valueA, valueB));
                pairedContext.Set("LoserValue", Math.Min(valueA, valueB));
                pairedContext.Set("WinnerCard", winnerContest.SourceCard);
                pairedContext.Set("LoserCard", loserContest.SourceCard);
                ResolveContestKeywords(pairedContext, winnerContest, loserContest, overflow);

                foreach (var contest in new[] { winnerContest, loserContest })
                {
                    using var activation = Scene.EnterDeferredActivation(contest.Context.Activation);
                    var eventName = contest.IsAttackType ? "OnAttack" : contest.IsDefenseType ? "OnDefend" : null;
                    if (eventName != null)
                        Scene.TriggerEvent(eventName, new APIContext { Caster = contest.OwnerNpc, SourceCard = contest.SourceCard, Scene = Scene });
                }
            }

            // 保持原配对顺序，平局时也能从任一方的视角筛选双方招式。
            pairedContext.Set("ContestDataA", contestA);
            pairedContext.Set("ContestDataB", contestB);
            var source = pairedContext.SourceCard == contestA.SourceCard ? contestA : contestB;
            using (Scene.EnterDeferredActivation(source.Context.Activation))
                Scene.TriggerEvent("OnContestOverflow", pairedContext);
            contestA.SourceCard.ApplyEffect(contestA.Context.TriggerEvent);
            contestB.SourceCard.ApplyEffect(contestB.Context.TriggerEvent);

            return ret;
        }

        /// <summary>实际配对时执行主词和附加词的拼点修正。</summary>
        private void ApplyPairedContestKeywords(ContestData contest)
        {
            var source = contest.SourceCard;
            var ctx = source.CreateCtx("ContestData", contest);
            source.CallMainKeyword("OnBeforePairedContest", ctx, contest);
            source.RunKeywordHooks("OnBeforePairedContest", ctx);
        }

        /// <summary>让本方场上卡牌对指定的实际拼点执行配对前修正。</summary>
        public void ApplyFieldContestModifiers(ContestData contest)
        {
            foreach (var card in Field) card.ModifyPairedContest(contest);
        }

        /// <summary>让来源卡按双方实际拼点修正本次出招，再返回供角色状态使用的上下文。</summary>
        private APIContext ApplySourceContestModifier(ContestData contest, ContestData opponentContest)
        {
            var ctx = contest.SourceCard.CreateCtx("ContestData", contest);
            ctx.Set("OpponentContestData", opponentContest);
            if (contest.SourceCard.HasHook("ModifyPairedContest"))
                contest.SourceCard.InvokeOwnHook("ModifyPairedContest", ctx);
            return ctx;
        }

        /// <summary>让两张拼点卡处理各自结果并计算溢出伤害</summary>
        private void ResolveContestKeywords(APIContext pairedContext, ContestData winner, ContestData loser, int overflow)
        {
            long baseDamage = winner.IsAttackType ? overflow : 0;
            // 每张来源卡修改自己的出招数据，基础伤害则依次交给胜方、败方修正。
            foreach (var side in new[] { winner, loser })
            {
                using var activation = Scene.EnterDeferredActivation(side.Context.Activation);
                var ctx = pairedContext.CopyForEvent();
                ctx.Caster = side.OwnerNpc;
                ctx.SourceCard = side.SourceCard;
                ctx.Set("IsWinner", ReferenceEquals(side, winner));
                ctx.Set("WinnerIsAttack", winner.IsAttackType);
                ctx.Set("LoserIsAttack", loser.IsAttackType);
                ctx.Set("IsEnemy", winner.OwnerNpc.Team != loser.OwnerNpc.Team);
                ctx.Set("ContestData", side);
                ctx.Set("BaseDamage", baseDamage);
                side.SourceCard.RunKeywordHooks("OnResolveContest", ctx);
                baseDamage = ctx.GetValue("BaseDamage", baseDamage);
            }

            if (!winner.IsAttackType) return;
            int count = QueueAttackDamage(winner, loser.OwnerNpc, baseDamage);
            Log($"  攻击胜，基础伤害={baseDamage} × {count} → [{loser.OwnerNpc.GetName()}]");
        }
    }
}
