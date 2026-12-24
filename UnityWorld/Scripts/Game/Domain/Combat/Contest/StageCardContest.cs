using UnityWorld.Core;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public partial class StageCard
    {
        /// <summary>点亮需求由卡牌配置的费用决定，不再读取资源池或旧减费属性。</summary>
        public Dictionary<ElementType, int> GetCombatManaCost() => new(GetManaCost());

        // ── 拼点与待发槽 ──

        /// <summary>
        /// 锁定本次拼点。普通招式入空槽，射击和后招留到批末处理。
        /// </summary>
        /// <param name="contestType">本次实际拼点类型。</param>
        /// <param name="element">元素类型（仅攻击类有效）</param>
        /// <param name="contestValue">拼点数值（攻击值/盾值/防值）</param>
        public void TryPushToPendingSlot(ContestType contestType, ElementType element, int contestValue)
        {
            // 只有当次已授权的法术或招式 Contest 回调能生成待发数据。
            if (!StartsContest || Phase != StageCardPhase.Active || !AwaitingApply || Scene?.IsExecutingActivation(this) != true)
                throw new InvalidOperationException($"{DefineId} 只能在已配置拼点关键词并获准发动时提交拼点。");
            // 非对抗运转没有交手对象。保留本方出招事件，后续 Apply 由正常用卡流程执行一次。
            // 不制造命中、受击或胜负，也不为单人场景分配待发槽。
            if (Scene is not CombatStage)
            {
                if (contestType != ContestType.SheJi)
                    Scene.TriggerEvent("OnStraight", CreateCtx("ContestType", contestType.ToString()));
                if (contestType is ContestType.Zhan or ContestType.Ci or ContestType.Da or ContestType.SheJi)
                    Scene.TriggerEvent("OnAttack", CreateCtx());
                return;
            }

            var previous = Owner.PendingSlot;
            if (Owner.RowContest.Contest != null)
                throw new InvalidOperationException($"{DefineId} 本批已提交拼点。");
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
            SetPhase(StageCardPhase.InPending);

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
            if (!this.HasHook("OnBeforePairedContest") || !HasFieldEffect) return;
            var ctx = new APIContext { Caster = contest.OwnerNpc, Scene = Scene, SourceCard = contest.SourceCard };
            ctx.Set("ContestData", contest);
            var previous = contest.ContestValue;
            using var presentation = Scene.BeginPresentationEffect(this, "OnBeforePairedContest");
            this.CallLuaHook<bool>("OnBeforePairedContest", env, ctx);
            Scene.ThrowIfEventAborted();
            if (contest.ContestValue != previous) Scene.MarkPresentationEffect();
            presentation?.Complete();
        }
    }
}
