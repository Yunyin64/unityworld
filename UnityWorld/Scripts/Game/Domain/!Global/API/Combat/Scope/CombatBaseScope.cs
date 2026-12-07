namespace UnityWorld.Game.Domain
{
    public static partial class CombatBaseFunc
    {
        /// <summary>选出角色，供本段后续动作读取 Selected。</summary>
        [APIFunc("SelectNpcs", APIType.Scope, "按角色范围选择目标", Scope.CombatCard,
            "Domain:NpcDomain", "Result:List<CombatNpc>")]
        public static APIContext SelectNpcs(APIContext ctx)
        {
            // TODO：正式角色选区目前只配 Self 和 Target。等有实际用例时再设计其他角色选法。
            ctx.NpcTargets = APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx);
            ctx.Set("Result", ctx.NpcTargets.ToList());
            return ctx;
        }
    }
}
