using UnityWorld.Core;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    /// <summary>战斗专属的伤害、防护和拼点操作。</summary>
    public static partial class CombatBaseFunc
    {
        /// <summary>获得按实际灵盾吸收量累计的蓄力效果。</summary>
        [APIFunc("AddShieldCharge", APIType.Action, "以盾蓄力，按指定五行累计吸收", Scope.StageNpc,
            "Domain:NpcDomain", "Element:String", "Amount:Int")]
        public static APIContext AddShieldCharge(APIContext ctx)
        {
            string element = ctx.GetStringValue("Element", "None");
            int amount = ctx.GetValue("Amount", 0);
            if (amount <= 0 || element is not ("None" or "Jin" or "Mu" or "Shui" or "Huo" or "Tu")) return ctx;
            foreach (var target in APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx))
                target.AddShieldCharge(element, amount);
            return ctx;
        }

        /// <summary>给予一次性护甲，仅下一次来自敌方的正向伤害消耗。</summary>
        [APIFunc("AddArmor", APIType.Action, "获得护甲，减免下一次敌方伤害", Scope.StageNpc, "Domain:NpcDomain", "Amount:Int")]
        public static APIContext AddArmor(APIContext ctx)
        {
            var amount = ctx.GetValue("Amount", 0);
            foreach (var target in APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx))
                target.AddArmor(amount);
            return ctx;
        }

        /// <summary>给予持续到持有者本轮结束的固定减伤。</summary>
        [APIFunc("AddFortification", APIType.Action, "获得坚甲，减免本轮受到的每次伤害", Scope.StageNpc, "Domain:NpcDomain", "Amount:Int")]
        public static APIContext AddFortification(APIContext ctx)
        {
            var amount = ctx.GetValue("Amount", 0);
            foreach (var target in APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx))
                target.AddFortification(amount);
            return ctx;
        }

        /// <summary>施加卸力 Buff，由 Buff 在下次敌方攻击配对时结算。</summary>
        [APIFunc("AddDeflection", APIType.Action, "获得卸力，减少下次配对时的敌方攻击点数", Scope.StageNpc, "Domain:NpcDomain", "Amount:Int")]
        public static APIContext AddDeflection(APIContext ctx)
        {
            var amount = ctx.GetValue("Amount", 0);
            if (amount <= 0) return ctx;
            foreach (var target in APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx))
                target.AddModifier("Deflection", amount);
            return ctx;
        }


        /// <summary>按百分比调整受伤前回调正在处理的那段伤害，正数整除向下取整。</summary>
        [APIFunc("ScaleIncomingDamage", APIType.Action, "按百分比调整本段伤害，向下取整", Scope.StageNpc, "Percent:Int")]
        public static APIContext ScaleIncomingDamage(APIContext ctx)
        {
            var trigger = ctx.EventId != 0 ? ctx : ctx.TriggerEvent;
            if (trigger?.EventName != "OnBeforeDamage" || !ctx.Scene.IsCurrentEvent(trigger)) return ctx;
            var hit = trigger.Get<DamageInfo>("DamageInfo");
            long damage = hit.Damage * ctx.GetValue<int>("Percent") / 100;
            if (hit.Damage != damage) ctx.Scene.MarkPresentationEffect();
            hit.Damage = damage;
            return ctx;
        }

        /// <summary>排入直接伤害。对敌方造成伤害时记录来源角色及来源卡。</summary>
        [APIFunc("SelfDamage", APIType.Action, "造成直接伤害", Scope.StageNpc, "Domain:NpcDomain", "DamageValue:Int")]
        public static APIContext SelfDamage(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return ctx;
            ctx.NpcTargets = APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx);

            int damageValue = ctx.GetValue("DamageValue", 0);
            foreach (var npc in ctx.NpcTargets)
            {
                var dmg = new DamageInfo { Damage = damageValue, TargetNpc = npc };
                // 敌方护甲依赖来源阵营。自伤仍沿用无来源的伤害路径。
                if (npc.Team != caster.Team)
                {
                    dmg.SourceNpc = caster;
                    if (ReferenceEquals(ctx.SourceCard?.Owner, caster)) dmg.SourceCard = ctx.SourceCard;
                }
                npc.AddDamage(dmg);
            }
            return ctx;
        }
    }
}
