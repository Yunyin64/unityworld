using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public partial class StageNpc
    {
        /// <summary>
        /// 应用无指定施术者的治疗，只结算目标的受疗修正，实际回复量受最大 HP 限制。
        /// </summary>
        public void ApplyHeal(int amount) => ApplyHeal(amount, null);

        /// <summary>先结算施术者的治疗量，再结算目标的受疗量，最后按目标缺失的 HP 截断。</summary>
        internal void ApplyHeal(int amount, StageNpc source)
        {
            // 目标满血或基础治疗量非正时，保留双方的单次状态。
            if (amount <= 0 || Hp >= GetHpMax()) return;

            var ctx = new APIContext { Caster = source, Scene = Scene, NpcTargets = [this] };
            if (source != null)
                amount = source.ModifyAmount("HealOut", amount, ctx);
            // 出手治疗量归零时，保留目标的单次受疗状态。
            if (amount <= 0) return;

            amount = ModifyAmount("HealIn", amount, ctx);
            var actual = Math.Min(amount, GetHpMax() - Hp);
            if (actual <= 0) return;

            // 治疗监听读取结算后的 HP。满血和无效治疗不产生事件。
            RecoverHP(actual);
            var healed = new APIContext { Caster = this, Scene = Scene };
            healed.Set("Amount", actual);
            healed.Set("SourceNpc", source);
            Scene.TriggerEvent("OnHeal", healed);
        }

        /// <summary>增加正数生命值并标记回放效果</summary>
        public void RecoverHP(int amount)
        {
            if (amount <= 0) return;
            SetHP(Hp + amount);
            Scene?.MarkPresentationEffect();
        }
        /// <summary>从定义创建完整伤势卡并排队加入局内</summary>
        public StageCard AddWound(string woundCardId)
        {
            var define = CardDefineMgr.Instance.Get(woundCardId)
                ?? throw new InvalidOperationException($"缺少完整伤口卡定义：{woundCardId}。");
            var card = StageCard.CreateFromDefine(define);
            AddStageCard(card);
            return card;
        }
    }
}
