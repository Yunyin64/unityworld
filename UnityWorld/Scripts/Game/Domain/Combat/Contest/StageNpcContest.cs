using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public partial class StageNpc
    {
        /// <summary>双方均可行动且有待发时进入拼点结算</summary>
        public void ProcessContest()
        {
            var target = GetTarget();
            if (!IsActive || target == null || !target.IsActive || PendingSlot == null || target.PendingSlot == null) return;
            ProcessContestAtBoundary(PendingSlot, target, target.PendingSlot);
        }

        /// <summary>只结算本批结束时快照中的槽，回调中新产生的待发留给下一批。</summary>
        internal bool ProcessContestAtBoundary(ContestData expectedOwn, StageNpc target, ContestData expectedOther)
        {
            bool IsCurrentPair() => ReferenceEquals(PendingSlot, expectedOwn) &&
                ReferenceEquals(GetTarget(), target) && ReferenceEquals(target.PendingSlot, expectedOther);
            if (!IsCurrentPair() || !Battle.TryContestPair(expectedOwn, expectedOther) || !IsCurrentPair())
                return false;

            ResolveContest(TakePending(), target.TakePending());
            return true;
        }

        /// <summary>本方轮末只处理自己剩余的一份；空槽不会触发对手。</summary>
        internal void ForceOwnPending()
        {
            if (!IsActive || PendingSlot == null) return;
            Log($"轮末强制 owner={Id} 卡={PendingSlot.SourceCard.DefineId}");
            Straight(TakePending());
        }

        // 取消只结束待发，不执行 Apply。沿用本卡的 Lua 分派，让关键词处理收尾。
        /// <summary>清空待发槽并恢复来源卡的充能阶段，派发取消事件</summary>
        internal void CancelPending(string reason)
        {
            var pending = PendingSlot;
            var row = RowContest.Contest;
            PendingSlot = null;
            RowContest = default;
            if (pending != null)
            {
                RecordPending(pending, false, reason);
                CancelContestCard(pending, reason);
            }
            if (row != null) CancelContestCard(row, reason);
        }

        /// <summary>通知来源卡，它提交的待发拼点已被撤销。</summary>
        internal void CancelContestCard(ContestData contest, string reason)
        {
            var card = contest.SourceCard;
            var ctx = new APIContext { Scene = Scene, Caster = this, SourceCard = card };
            ctx.Set("Reason", reason);
            card.CallMainKeyword("OnPendingCancelled", ctx);
            card.CallLua("OnPendingCancelled", ctx);
        }

        /// <summary>取出并清空待发数据，记录退出回放</summary>
        internal ContestData TakePending()
        {
            var data = PendingSlot;
            PendingSlot = null;
            if (data != null) RecordPending(data, false, "Taken");
            return data;
        }
        /// <summary>记录拼点进入或退出待发槽的回放事件</summary>
        private void RecordPending(ContestData data, bool entered, string reason) =>
            Scene.RecordPresentation(StagePresentationKind.PendingChanged, this, data.SourceCard,
                new PresentationOrigin(data.PresentationActionId, null, data.PresentationContestId, null),
                pending: new PendingPresentation(entered, reason, data.ContestType.ToString(), data.Element.ToString(), data.FinalValue));
        /// <summary>
        /// 直击处理：攻击直击=全额伤害，防御直击=无事发生。
        /// </summary>
        public CombatResult Straight(ContestData contestData) =>
            ResolveUnpairedContest(contestData, contestData.OwnerNpc.GetTarget());

        /// <summary>按本次预定目标处理未配对的攻击或防御。</summary>
        internal CombatResult ResolveUnpairedContest(ContestData contestData, StageNpc target)
        {
            using var presentationOrigin = Scene.EnterPresentationOrigin(new PresentationOrigin(contestData.PresentationActionId, null, null, null));
            var ret = new CombatResult();
            if (target == null || !target.IsActive) { contestData.SourceCard.Apply(); return ret; }

            if (contestData.ContestType != ContestType.SheJi)
            {
                var straightContext = new APIContext { Caster = this, SourceCard = contestData.SourceCard, Scene = Scene };
                straightContext.Set("ContestType", contestData.ContestType.ToString());
                Scene.TriggerEvent("OnStraight", straightContext);
            }
            if (contestData.IsAttackType)
            {
                string action = contestData.ContestType == ContestType.SheJi ? "射击" : "直击";
                Log($"  {action}: {contestData} → [{target.GetName()}]");
                Scene.TriggerEvent("OnAttack", new APIContext { Caster = this, SourceCard = contestData.SourceCard, Scene = Scene });
                target.AddDamage(new DamageInfo(contestData) { Damage = contestData.FinalValue, TargetNpc = target });
            }
            else
            {
                // 防御直击=无事发生，纯浪费
                Log($"  直击: {contestData} 防御溢出，无事发生");
            }

            contestData.SourceCard.Apply();
            return ret;
        }


        /// <summary>校验所属角色和槽位后保存待发拼点</summary>
        public void AddContestData(ContestData data)
        {
            // Modifier 修正拼点数值;
            if (data.OwnerNpc != this) throw new InvalidOperationException("待发数据所属者不匹配。");
            if (PendingSlot != null) throw new InvalidOperationException("每方待发槽只有一个位置。");
            PendingSlot = data;
            RecordPending(data, true, "Entered");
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
            if (!Scene.IsDispatchIdle)
                throw new InvalidOperationException("只能在战斗事件处理结束后的批次边界进行配对。");

            var contestId = Scene.NextPresentationIdentity();
            contestA.PresentationContestId = contestB.PresentationContestId = contestId;
            contestA.SourceCard.PresentationContestId = contestB.SourceCard.PresentationContestId = contestId;
            using var presentationOrigin = Scene.EnterPresentationOrigin(new PresentationOrigin(null, null, contestId, null));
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
            Scene.TriggerEvent("OnContest", pairedContext);
            int valueA = contestA.FinalValue;
            int valueB = contestB.FinalValue;

            // 用最终拼点判定对拼结果，表现和结算共用同一次比较。
            int comparison = valueA.CompareTo(valueB);
            bool isDraw = comparison == 0;
            int overflow = Math.Abs(valueA - valueB);
            if (Scene.PresentationRecordingEnabled)
            {
                // 把单方拼点转换为回放数据
                ContestSidePresentation Side(ContestData data) => new(data.OwnerNpc.Id,
                    Stage.PresentationCard(data.SourceCard), data.PresentationActionId,
                    data.ContestType.ToString(), data.Element.ToString(), data.FinalValue);
                Scene.RecordPresentation(StagePresentationKind.ContestResolved, npcA, contestA.SourceCard,
                    contest: new ContestPresentation(Side(contestA), Side(contestB),
                        isDraw ? null : comparison > 0 ? npcA.Id : npcB.Id, overflow));
            }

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
                    var eventName = contest.IsAttackType ? "OnAttack" : contest.IsDefenseType ? "OnDefend" : null;
                    if (eventName != null)
                        Scene.TriggerEvent(eventName, new APIContext { Caster = contest.OwnerNpc, SourceCard = contest.SourceCard, Scene = Scene });
                }
            }

            Scene.TriggerEvent("OnContestOverflow", pairedContext);
            contestA.SourceCard.Apply();
            contestB.SourceCard.Apply();

            return ret;
        }

        /// <summary>实际配对时执行主词和附加词的拼点修正。</summary>
        private void ApplyPairedContestKeywords(ContestData contest)
        {
            var source = contest.SourceCard;
            var ctx = new APIContext { Caster = contest.OwnerNpc, SourceCard = source, Scene = Scene };
            ctx.Set("ContestData", contest);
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
            var ctx = new APIContext { Caster = contest.OwnerNpc, SourceCard = contest.SourceCard, Scene = Scene };
            ctx.Set("ContestData", contest);
            ctx.Set("OpponentContestData", opponentContest);
            if (contest.SourceCard.HasHook("ModifyPairedContest"))
                contest.SourceCard.InvokeOwnHook("ModifyPairedContest", ctx);
            return ctx;
        }

        /// <summary>让两张拼点卡处理各自结果并计算溢出伤害</summary>
        private void ResolveContestKeywords(APIContext pairedContext, ContestData winner, ContestData loser, int overflow)
        {
            var damage = winner.IsAttackType ? new DamageInfo(winner) { TargetNpc = loser.OwnerNpc } : null;
            long baseDamage = damage == null ? 0 : overflow;
            // 只同步交给本次的两张来源卡。双方分别获得自己的 Self 上下文，只传递伤害结果。
            foreach (var side in new[] { winner, loser })
            {
                var ctx = pairedContext.CopyForEvent();
                ctx.Caster = side.OwnerNpc;
                ctx.SourceCard = side.SourceCard;
                ctx.Set("IsWinner", ReferenceEquals(side, winner));
                ctx.Set("WinnerIsAttack", winner.IsAttackType);
                ctx.Set("LoserIsAttack", loser.IsAttackType);
                ctx.Set("IsEnemy", winner.OwnerNpc.Team != loser.OwnerNpc.Team);
                ctx.Set("BaseDamage", baseDamage);
                side.SourceCard.RunKeywordHooks("OnResolveContest", ctx);
                baseDamage = ctx.GetValue("BaseDamage", baseDamage);
            }

            if (damage == null) return;
            damage.Damage = Math.Max(0, baseDamage);
            damage.TargetNpc.AddDamage(damage);
            Log($"  攻击胜，伤害={damage.Damage:F0} → [{damage.TargetNpc.GetName()}]");
        }
    }
}
