using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    public static partial class CombatBaseFunc
    {
        /// <summary>判断指定角色在实际对拼中获胜、落败或打平。</summary>
        [APIFunc("CheckContestOutcome", APIType.Condition, "判断目标角色在实际对拼中获胜、落败或打平", Scope.StageCard,
            "Reference:StageNpc", "Outcome:String", "Result:Bool")]
        public static APIContext CheckContestOutcome(APIContext ctx)
        {
            var reference = ctx.Get<StageNpc>("Reference");
            var matches = ctx.EventName == "OnContestOverflow" && reference != null &&
                (ctx.GetStringValue("Outcome") switch
                {
                    "Win" => ReferenceEquals(reference, ctx.Get<StageNpc>("Winner")),
                    "Lose" => ReferenceEquals(reference, ctx.Get<StageNpc>("Loser")),
                    "Draw" => ctx.GetValue("IsDraw", false) &&
                        (ReferenceEquals(reference, ctx.Get<StageNpc>("ContestA")) ||
                         ReferenceEquals(reference, ctx.Get<StageNpc>("ContestB"))),
                    _ => false
                });
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        /// <summary>筛选伤势所属阵营与实际大小。</summary>
        [APIFunc("CheckWoundEvent", APIType.Condition, "筛选本次伤势的阵营和体量", Scope.StageCard,
            "Reference:StageNpc", "Side:String", "AtLeastSize:Int", "Result:Bool")]
        public static APIContext CheckWoundEvent(APIContext ctx)
        {
            var reference = ctx.Get<StageNpc>("Reference");
            int minSize = ctx.GetValue("AtLeastSize", 1);
            bool matches = (ctx.EventName is "OnWoundGained" or "OnWoundHealed") && reference != null && ctx.Caster != null &&
                ctx.GetValue("WoundSize", 0) >= minSize && minSize > 0 && (ctx.GetStringValue("Side", "Any") switch
                {
                    "Ally" => reference.Team == ctx.Caster.Team,
                    "Enemy" => reference.Team != ctx.Caster.Team,
                    "Any" => true,
                    _ => false
                });
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }
    }
}
