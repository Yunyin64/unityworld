using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public partial class StageCard
    {
        /// <summary>点亮需求由卡牌配置的费用决定，不再读取资源池或旧减费属性。</summary>
        public Dictionary<ElementType, int> GetCombatManaCost() => new(GetManaCost());

        // 只留到本次 OnUse 组装完毕。关键词允许拼点并不代表这次确实出招。
        private ContestData submittedContest;

        /// <summary>
        /// 锁定本次拼点，等本卡完成发动后交给对应出招词。
        /// </summary>
        /// <param name="contestType">本次实际拼点类型。</param>
        /// <param name="element">元素类型（仅攻击类有效）</param>
        /// <param name="contestValue">拼点数值（攻击值/盾值/防值）</param>
        public void TryPushToPendingSlot(ContestType contestType, ElementType element, int contestValue)
        {
            // 扫描或响应都必须先获得本次发动资格。
            if (submittedContest != null || !StartsContest || Phase != StageCardPhase.Active ||
                !AwaitingApply || Scene?.IsExecutingActivation(this) != true)
                throw new InvalidOperationException($"{DefineId} 只能在已配置拼点关键词并获准发动时提交拼点。");
            submittedContest = new ContestData
            {
                ContestType = contestType,
                Element = element,
                // 本卡 OnUse 会移除临时修正，先把它记入这次出招，连击各段共用。
                ContestValue = contestValue + (long)GetStat("ContestValueAdd"),
                SourceCard = this,
                PresentationActionId = PresentationActionId
            };
            // 非对抗运转保留自身出招的通知，不创建待发或伤害。
            if (Scene is not CombatStage && submittedContest.IsAttackType)
            {
                var straight = CreateCtx("ContestType", contestType.ToString());
                straight.Set("ContestData", submittedContest);
                Scene.TriggerEvent("OnStraight", straight);
                Scene.TriggerEvent("OnAttack", CreateCtx());
            }
        }

        // 按本次实际招式查词，不能用卡上的其他关键词代替。没有专属处理时默认排入待发。
        private void CommitContest(ContestData contest)
        {
            using var ready = KeywordMgr.Instance.GetKeyword(contest.ContestType.ToString())?["OnContestReady"] as LuaFunction;
            if (ready == null) SetPhase(StageCardPhase.InPending);
            Owner.ModifyHook("Contest", CreateCtx("ContestData", contest));
            contest.ContestValue = contest.FinalValue;
            if (ready == null) Owner.AddContestData(contest);
            else ready.Call(this, contest);
        }

        /// <summary>用卡牌自己的 Lua 回调修正即将配对的拼点</summary>
        internal void ModifyPairedContest(ContestData contest)
        {
            if (!this.HasHook("OnBeforePairedContest") || !HasFieldEffect) return;
            var ctx = contest.SourceCard.CreateCtx("ContestData", contest);
            var previous = contest.ContestValue;
            using var presentation = Scene.BeginPresentationEffect(this, "OnBeforePairedContest");
            this.CallLuaHook<bool>("OnBeforePairedContest", env, ctx);
            Scene.ThrowIfEventAborted();
            if (contest.ContestValue != previous) Scene.MarkPresentationEffect();
            presentation?.Complete();
        }
    }
}
