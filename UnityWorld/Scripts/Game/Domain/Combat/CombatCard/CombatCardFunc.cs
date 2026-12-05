using UnityWorld.Core;

namespace UnityWorld.Game.Domain.Combat
{
    public partial class CombatCard
    {
        // ── 拼点与待发槽 ──

        /// <summary>
        /// 锁定本次拼点。普通招式入空槽，射击和后招留到行末处理。
        /// </summary>
        /// <param name="contestType">本次实际拼点类型。</param>
        /// <param name="element">元素类型（仅攻击类有效）</param>
        /// <param name="contestValue">拼点数值（攻击值/盾值/防值）</param>
        public void TryPushToPendingSlot(ContestType contestType, ElementType element, int contestValue)
        {
            // 只有当次已授权的法术或招式 Contest 回调能生成待发数据。
            if (!StartsContest || Phase != CombatCardPhase.Active || !AwaitingApply || Scene?.IsExecutingActivation(this) != true)
                throw new InvalidOperationException($"{DefineId} 只能在已配置拼点关键词并获准发动时提交拼点。");
            var previous = Owner.PendingSlot;
            if (Owner.RowContest.Contest != null)
                throw new InvalidOperationException($"{DefineId} 本行已提交拼点。");
            // 构造 ContestData 快照
            var contestData = new ContestData
            {
                ContestType = contestType,
                Element = element,
                ContestValue = contestValue,
                SourceCard = this,
                PresentationActionId = PresentationActionId
            };
            // 修正器可以读取卡牌阶段，因此先标记待发，再修正点数并入槽。
            SetPhase(CombatCardPhase.InPending);

            Owner.ModifyHook("Contest", CreateCtx("ContestData", contestData));
            contestData.ContestValue = contestData.FinalValue;
            if (contestType == ContestType.SheJi)
            {
                if (!GetKeywords().Contains("SheJi")) GetKeywords().Add("SheJi");
                Owner.RowContest = (contestData, null, Owner.GetTarget());
            }
            else if (previous != null)
                Owner.RowContest = (contestData, previous, null);
            else
                Owner.AddContestData(contestData);
        }

        /// <summary>用卡牌自己的 Lua 回调修正即将配对的拼点</summary>
        internal void ModifyPairedContest(ContestData contest)
        {
            if (!this.HasHook("OnBeforePairedContest") || CallMainKeyword("CanRespond", argument: true) is not true) return;
            var ctx = new APIContext { Caster = contest.OwnerNpc, Scene = Scene, SourceCard = contest.SourceCard };
            ctx.Set("ContestData", contest);
            var previous = contest.ContestValue;
            using var presentation = Scene.BeginPresentationEffect(this, "OnBeforePairedContest");
            this.CallLuaHook<bool>("OnBeforePairedContest", env, ctx);
            Scene.ThrowIfEventAborted();
            if (contest.ContestValue != previous) Scene.MarkPresentationEffect();
            presentation?.Complete();
        }

        /// <summary>为持有者的背包扫描充能。</summary>
        public void Charge(int Tick)
        {
            Owner.Backpack.Charge(Tick);
            Log($"背包充能基准进度 +{Math.Max(0, Tick)}");
        }

        /// <summary>向本场战斗写入带卡牌标识的日志。</summary>
        public void Log(string msg)
        {
            if (Owner?.Scene != null) Owner.Scene.Trace(Owner, $"[Card|{DefineId}] {msg}");
            else CombatScene.Log($"[Card|{DisplayName}] {msg}");
        }
    }
}
