using UnityWorld.Core;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public static partial class CombatBaseFunc
    {
        /// <summary>以本卡持有者为本方，筛选实际对拼结果及双方招式。</summary>
        [APIFunc("CheckContestOutcome", APIType.Condition, "按本方视角判断对拼结果及双方招式", Scope.StageCard,
            "Reference:StageNpc", "Outcome:String", "SelfType:String", "OpponentType:String", "Result:Bool")]
        public static APIContext CheckContestOutcome(APIContext ctx)
        {
            bool matches = false;
            if (ctx.EventName == "OnContestOverflow")
            {
                var reference = ctx.Get<StageNpc>("Reference");
                var self = ctx.Get<ContestData>("ContestDataA");
                var opponent = ctx.Get<ContestData>("ContestDataB");
                if (ReferenceEquals(reference, opponent.OwnerNpc))
                    (self, opponent) = (opponent, self);

                matches = ReferenceEquals(reference, self.OwnerNpc) &&
                    MatchesContestType(self, ctx.GetStringValue("SelfType")) &&
                    MatchesContestType(opponent, ctx.GetStringValue("OpponentType")) &&
                    (ctx.GetStringValue("Outcome") switch
                    {
                        "Win" => ReferenceEquals(reference, ctx.Get<StageNpc>("Winner")),
                        "Lose" => ReferenceEquals(reference, ctx.Get<StageNpc>("Loser")),
                        "Draw" => ctx.GetValue("IsDraw", false),
                        "Any" => true,
                        _ => false
                    });
            }
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        private static bool MatchesContestType(ContestData contest, string filter) => filter switch
        {
            "Any" => true,
            "Attack" => contest.IsAttackType,
            "Defense" => contest.IsDefenseType,
            _ => filter == contest.ContestType.ToString()
        };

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
