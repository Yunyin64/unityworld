using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public partial class StageNpc
    {
        /// <summary>应用来源角色的伤害修正后把伤害放入队列</summary>
        public void AddDamage(DamageInfo dmg)
        {
            dmg.PresentationOrigin ??= Scene.CapturePresentationOrigin();
            dmg.ActivationOrigin ??= Scene.CaptureActivation();
            if (dmg.SourceNpc != null && dmg.Damage > 0)
            {
                var ctx = new APIContext { Caster = dmg.SourceNpc, SourceCard = dmg.SourceCard, Scene = Scene };
                ctx.Set("DamageInfo", dmg);
                dmg.SourceNpc.ModifyHook("DamageOut", ctx);
            }
            dmg.Damage = Math.Clamp(dmg.Damage, 0, int.MaxValue);
            if (dmg.Damage > 0) Scene.MarkPresentationEffect();
            // 自损类卡牌在独立运转时也可生效。只有战斗需要等同批伤害全部入队再处理。
            if (Scene is CombatStage) BattleData.DamageQueue.Enqueue(dmg);
            else ApplyDamage(dmg);
        }

        /// <summary>按入队顺序结算伤害</summary>
        public void DealDamage()
        {
            while (BattleData.DamageQueue.Count > 0)
            {
                ApplyDamage(BattleData.DamageQueue.Dequeue());
            }

        }

        /// <summary>
        /// 应用伤害，自动检测击败条件。
        /// </summary>
        public void ApplyDamage(DamageInfo info)
        {
            using var presentationOrigin = Scene.EnterPresentationOrigin(info.PresentationOrigin);
            using var activationOrigin = Scene.EnterDeferredActivation(info.ActivationOrigin);
            // 守方减伤管线
            var ctx = new APIContext { Caster = this, SourceCard = info.SourceCard, Scene = Scene };
            ctx.Set("DamageInfo", info);
            if (info.Damage > 0) ModifyHook("DamageIn", ctx);
            info.Damage = Math.Clamp(info.Damage, 0, int.MaxValue);

            var hpBefore = Hp;
            var shieldBefore = ShieldValue;
            var finalval = ApplyShieldAbsorb(ApplyFixedDamageReduction(info));
            if (finalval > 0) Hp -= finalval;
            int shieldAfter = ShieldValue;
            int absorbed = shieldBefore - shieldAfter;
            var charged = AccumulateShieldCharge(info, absorbed);
            // 先保存真实扣盾和扣血，再派发可能改变两者的玩法事件。
            Scene.RecordPresentation(StagePresentationKind.DamageResolved, this, info.SourceCard, info.PresentationOrigin,
                damage: new DamagePresentation(info.SourceNpc?.Id, info.SourceCard == null ? null : Stage.PresentationCard(info.SourceCard),
                    Id, hpBefore, Hp, Math.Max(0, hpBefore - Hp), absorbed, info.damageType.ToString(), info.ElementType.ToString()));
            DispatchShieldExhausted(shieldBefore, shieldAfter, "Damage", info.SourceNpc, info.SourceCard);
            if (charged != null)
                foreach (var charge in charged) Scene.TriggerEvent("OnShieldChargeReady", charge);
            if (finalval > 0)
            {
                Scene.TriggerEvent("OnDamage" , new APIContext { Caster = this, SourceCard = info.SourceCard, Scene = Scene });
            }
            Log($"受到伤害: {finalval}，剩余 HP: {Hp}");

            if (Hp <= 0)
            {
                HandleHpZero(info);
            }
        }

        
        /// <summary>
        /// Shield 吸收：先扣盾再返回剩余伤害。
        /// </summary>
        private int ApplyShieldAbsorb(int damage)
        {
            if (ShieldValue <= 0 || damage <= 0) return damage;

            int absorbed = Math.Min(ShieldValue, damage);
            ApplyShieldChange(-absorbed);
            return damage - absorbed;
        }

        /// <summary>按元素累计实际吸收量并收集已达阈值的事件</summary>
        private List<APIContext> AccumulateShieldCharge(DamageInfo damage, int absorbed)
        {
            if (absorbed <= 0) return null;
            var element = damage.ElementType.Kind.ToString();
            List<APIContext> ready = null;
            foreach (var modifier in GetAllModifiers())
            {
                if (modifier.DefineId != "ShieldCharge_None" && modifier.DefineId != $"ShieldCharge_{element}") continue;
                var progress = modifier.ShieldChargeProgress;
                if (progress.Round != Backpack.Round) progress = (Backpack.Round, 0L, false);
                if (progress.Triggered) continue;
                progress.Absorbed += absorbed;
                progress.Triggered = progress.Absorbed >= modifier.CurrentStack;
                modifier.ShieldChargeProgress = progress;
                if (!progress.Triggered) continue;

                var ctx = new APIContext { Caster = this, SourceCard = damage.SourceCard, SourceBuff = modifier, Scene = Scene };
                ctx.Set("Round", progress.Round);
                ctx.Set("Absorbed", progress.Absorbed);
                ctx.Set("Threshold", modifier.CurrentStack);
                ctx.Set("DamageElement", element);
                ctx.Set("ChargeBuffId", modifier.DefineId);
                (ready ??= new()).Add(ctx);
            }
            return ready;
        }

        /// <summary>增加一次性护甲减伤量</summary>
        internal void AddArmor(int amount) => AddRoundModifier("Armor", amount, 0);

        /// <summary>增加本轮持续生效的坚甲减伤量</summary>
        internal void AddFortification(int amount) => AddRoundModifier("Fortification", amount, 1);

        /// <summary>扣除适用的护甲和坚甲减伤并将结果下限设为零</summary>
        private int ApplyFixedDamageReduction(DamageInfo info)
        {
            if (info.Damage <= 0) return 0;

            long damage = info.Damage;
            // 护甲只消耗在一次来自不同阵营的伤害上，坚甲在持有者本轮的每次伤害上生效。
            if (info.SourceNpc != null && info.SourceNpc.Team != Team)
                damage -= ConsumeModifierAmount("Armor");

            damage -= ReadModifierAmount("Fortification");
            return (int)Math.Max(0, damage);
        }
        /// <summary>
        /// HP 清零处理：根据伤害来源选择对应伤势卡，塞入卡组，按 HpZeroRecoverRate 恢复 HP。
        /// </summary>
        public void HandleHpZero( DamageInfo ctx)
        {
            // 根据伤害来源的元素/物理类型选择对应的伤势卡 ID
            string woundCardId = ResolveWoundCardId(ctx);
            AddWound(woundCardId);
            Hp = (GetCombatHpMax() * GetStat("HpZeroRecoverRate")).ToInt() ;
         }
        
        /// <summary>
        /// 沿用伤害与体魄的轻重伤选择，只从具备完整形状的新伤口定义中抽取。
        /// </summary>
        private string ResolveWoundCardId(DamageInfo ctx)
        {
            int size = ctx.Damage > GetTiPo() ? 2 : 1;
            var woundCards = CardDefineMgr.Instance?.Query(c => c.ID != ManaExhaustionWoundId
                && c.Keywords?.Contains("Wound") == true && c.GetShape().Count == size).ToList();
            if(woundCards != null && woundCards.Count > 0)
            {
                return woundCards[Scene.Soul.Random(0,woundCards.Count)].ID;
            }
            
            
            throw new InvalidOperationException("缺少符合轻重伤条件且具备完整形状的伤口卡定义。");
            
        }
    }
}
