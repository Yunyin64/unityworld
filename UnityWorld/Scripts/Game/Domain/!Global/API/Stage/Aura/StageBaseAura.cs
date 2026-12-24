using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    public static partial class StageBaseFunc
    {
        /// <summary>给来源卡登记冻结免疫光环，覆盖随位置及激活状态判定。</summary>
        [APIFunc("GrantFreezeImmunityAura", APIType.Aura, "激活时使固定六向、Adjacent 或 All 内符合关键词的卡免疫冻结", Scope.StageCard,
            "Direction:String", "Keyword:String")]
        public static APIContext GrantFreezeImmunityAura(APIContext ctx)
        {
            ctx.SourceCard?.GrantFreezeImmunityAura(ctx.GetStringValue("Direction"), ctx.GetStringValue("Keyword", "Any"));
            return ctx;
        }
    }
}
    