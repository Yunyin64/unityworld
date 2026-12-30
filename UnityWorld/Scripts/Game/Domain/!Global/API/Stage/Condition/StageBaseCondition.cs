using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public static partial class StageBaseFunc
    {
        /// <summary>统计背包格上的指定五行灵元，排除软尘与卡内已蓄灵元。</summary>
        [APIFunc("CountBackpackMana", APIType.Condition, "计算背包中的指定元素灵元", Scope.StageCard,
            "ManaElement:String", "Result:Int")]
        public static APIContext CountBackpackMana(APIContext ctx)
        {
            var element = ElementType.GetElementType(ctx.GetStringValue("ManaElement"));
            int count = element.IsBasic ? ctx.Caster?.GetManaCount(element) ?? 0 : 0;
            ctx.Set("Result", count);
            return ctx;
        }

        /// <summary>按持有者和装备父卡匹配选区，避免查询最终攻击时再次读取最终装备。</summary>
        [APIFunc("MatchWeaponAuraTarget", APIType.Condition, "判断当前读取的武器是否属于选区", Scope.StageCard,
            "Domain:CardDomain", "Reader:StageNpc", "EquipmentId:Int", "Result:Bool")]
        public static APIContext MatchWeaponAuraTarget(APIContext ctx)
        {
            var reader = ctx.Get<StageNpc>("Reader");
            int id = ctx.GetValue("EquipmentId", 0);
            bool matches = reader != null && APIMgr.Instance.GetTargetCard(ctx.GetStringValue("Domain"), ctx)
                .Any(card => card.Owner == reader && card.Id == id);
            ctx.Set("Result", matches);
            return ctx;
        }

        /// <summary>检查显式传入的卡是否具有弹药机制且余弹为零。</summary>
        [APIFunc("CheckAmmoExhausted", APIType.Condition, "指定卡的弹药已耗尽", Scope.StageCard,
            "Reference:StageCard", "Result:Bool")]
        public static APIContext CheckAmmoExhausted(APIContext ctx)
        {
            bool empty = ctx.Get<StageCard>("Reference") is { IsAmount: true, CurrentAmount: 0 };
            ctx.Set("Result", empty);
            ctx.Set("Ret", empty);
            return ctx;
        }

        /// <summary>检查指定卡当前的关键词，接受 Mod 注册的词名。</summary>
        [APIFunc("HasKeyword", APIType.Condition, "指定卡有该关键词", Scope.StageCard,
            "Reference:StageCard", "Keyword:String", "Result:Bool")]
        public static APIContext HasKeyword(APIContext ctx)
        {
            bool matches = ctx.Get<StageCard>("Reference")?.GetKeywords().Contains(ctx.GetStringValue("Keyword")) == true;
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        /// <summary>判断指定消耗卡的当前次数是否满足比较。</summary>
        [APIFunc("CheckConsumeCount", APIType.Condition, "按剩余次数判断消耗卡", Scope.StageCard,
            "Reference:StageCard", "Comparison:String", "Amount:Int", "Result:Bool")]
        public static APIContext CheckConsumeCount(APIContext ctx)
        {
            var card = ctx.Get<StageCard>("Reference");
            var amount = ctx.GetValue("Amount", 0);
            var satisfied = card?.HasConsume == true && amount >= 0 && (ctx.GetStringValue("Comparison") switch
            {
                "Equal" => card.ConsumeStack == amount,
                "AtLeast" => card.ConsumeStack >= amount,
                "AtMost" => card.ConsumeStack <= amount,
                _ => false
            });
            ctx.Set("Result", satisfied);
            ctx.Set("Ret", satisfied);
            return ctx;
        }

        /// <summary>选择背包指定方向共边的卡，可供动作使用 Selected 作为目标范围。</summary>
        [APIFunc("SelectDirectionalCards", APIType.Condition, "按固定六向或 Adjacent、关键词和占格数选取共边卡，同一张牌只选一次", Scope.StageCard,
            "Direction:String", "Keyword:String", "?Size:String", "Result:List<StageCard>")]
        public static APIContext SelectDirectionalCards(APIContext ctx)
        {
            var selected = FindDirectionalCards(ctx, ctx.GetStringValue("Size", "Any"));
            // SlideCard 的 Direction 会改为 Outward，保留选区指明的共边方向。
            ctx.Set("SelectedDirection", ctx.GetStringValue("Direction"));
            ctx.CardTargets = selected;
            ctx.Set("Result", selected.ToList());
            ctx.Set("Ret", selected.Count > 0);
            return ctx;
        }

        /// <summary>判断指定方向是否有一张符合关键词的共边卡。</summary>
        [APIFunc("HasDirectionalCard", APIType.Condition, "判断固定六向或 Adjacent 是否有匹配的共边卡", Scope.StageCard,
            "Direction:String", "Keyword:String", "Result:Bool")]
        public static APIContext HasDirectionalCard(APIContext ctx)
        {
            var found = FindDirectionalCards(ctx).Count > 0;
            ctx.Set("Result", found);
            ctx.Set("Ret", found);
            return ctx;
        }

        /// <summary>计算指定方向符合关键词的共边卡数，每张实例计一次。</summary>
        [APIFunc("CountDirectionalCards", APIType.Condition, "按固定六向或 Adjacent 计算匹配的共边卡数", Scope.StageCard,
            "Direction:String", "Keyword:String", "Result:Int")]
        public static APIContext CountDirectionalCards(APIContext ctx)
        {
            var count = FindDirectionalCards(ctx).Count;
            ctx.Set("Result", count);
            ctx.Set("Ret", count > 0);
            return ctx;
        }

        /// <summary>用方向与关键词查找来源卡周围的卡</summary>
        private static List<StageCard> FindDirectionalCards(APIContext ctx, string size = "Any")
            => APIDomainFunc.GetDirectionalCards(ctx.SourceCard, ctx.GetStringValue("Direction"), ctx.GetStringValue("Keyword", "Any"), size);

        /// <summary>筛选一次成功充入灵元的卡和元素。</summary>
        [APIFunc("CheckManaCharged", APIType.Condition, "筛选本次充入的元素、卡种和满灵", Scope.StageCard,
            "WantedElement:String", "Keyword:String", "OnlyFull:Bool", "Result:Bool")]
        public static APIContext CheckManaCharged(APIContext ctx)
        {
            var card = ctx.SourceCard;
            string element = ctx.GetStringValue("WantedElement", "Any");
            string keyword = ctx.GetStringValue("Keyword", "Any");
            bool matches = ctx.EventName == "OnManaCharged" && card != null &&
                (element == "Any" || element == ctx.GetStringValue("ChargedElement")) &&
                (keyword == "Any" || card.GetKeywords().Contains(keyword)) &&
                (!ctx.GetValue("OnlyFull", false) || ctx.GetValue("IsFullyCharged", false));
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        /// <summary>比较一次成功支付的五行明细。</summary>
        [APIFunc("CheckManaUsed", APIType.Condition, "判断本次使用灵元的数量", Scope.StageCard,
            "Measure:String", "AtLeast:Int", "Result:Bool")]
        public static APIContext CheckManaUsed(APIContext ctx)
        {
            int atLeast = ctx.GetValue("AtLeast", 0);
            bool matches = atLeast > 0 && ManaUsedAmount(ctx) >= atLeast;
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        /// <summary>按支付来源卡的关键词读取本次实付总数、种类数或指定五行数量。</summary>
        [APIFunc("ReadManaUsed", APIType.Condition, "读取指定卡种的本次实付灵元数量", Scope.StageCard,
            "Keyword:String", "Measure:String", "Result:Int")]
        public static APIContext ReadManaUsed(APIContext ctx)
        {
            string keyword = ctx.GetStringValue("Keyword");
            int amount = ctx.SourceCard is { } card && (keyword == "Any" || card.GetKeywords().Contains(keyword))
                ? ManaUsedAmount(ctx) : 0;
            ctx.Set("Result", amount);
            ctx.Set("Ret", amount > 0);
            return ctx;
        }

        // 通用费用按实际支付的颜色统计，不能从已清空蓄灵的来源卡反推。
        private static int ManaUsedAmount(APIContext ctx)
        {
            if (ctx.EventName != "OnManaUsed") return 0;
            string measure = ctx.GetStringValue("Measure");
            return measure switch
            {
                "Total" or "Kinds" => ctx.GetValue(measure, 0),
                "Jin" or "Mu" or "Shui" or "Huo" or "Tu" => ctx.GetValue("Paid" + measure, 0),
                _ => 0
            };
        }

        /// <summary>按具体五行状态或增减益类别、变化方向筛选已提交的层数变化。</summary>
        [APIFunc("CheckElementStackChange", APIType.Condition, "筛选五行状态、增减益类别及层数变化方向", Scope.StageCard,
            "StatusId:String", "Change:String", "Result:Bool")]
        public static APIContext CheckElementStackChange(APIContext ctx)
        {
            string changed = ctx.GetStringValue("ChangedBuffId");
            long delta = ctx.GetValue("Delta", 0L);
            bool matches = ctx.EventName == "OnElementStackChanged" &&
                (ctx.GetStringValue("StatusId") switch
                {
                    "Any" => StageNpc.IsBaseElementStatus(changed),
                    "AnyBuff" => ElementType.BaseElementBuff.Values.Any(pair => pair.Item1 == changed),
                    "AnyDebuff" => ElementType.BaseElementBuff.Values.Any(pair => pair.Item2 == changed),
                    var id => id == changed && StageNpc.IsBaseElementStatus(changed)
                }) && (ctx.GetStringValue("Change", "Any") switch
                {
                    "Increase" => delta > 0,
                    "Decrease" => delta < 0,
                    "Any" => delta != 0,
                    _ => false
                });
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        // 始终按本卡持有者确定自身和敌方。触发事件的施术者可能是另一方。
        private static StageNpc? ConditionNpc(APIContext ctx)
        {
            var owner = ctx.Get<StageNpc>("Reference");
            return ctx.GetStringValue("Domain") switch
            {
                "Self" => owner,
                "Target" => owner.GetTarget(),
                _ => null
            };
        }

        /// <summary>读取当前有效的五行状态层数。</summary>
        [APIFunc("CountElementStacks", APIType.Condition, "读取自身或敌方当前的五行状态层数", Scope.StageCard,
            "Reference:StageNpc", "Domain:NpcDomain", "StatusId:String", "Result:Int")]
        public static APIContext CountElementStacks(APIContext ctx)
        {
            var npc = ConditionNpc(ctx);
            string id = ctx.GetStringValue("StatusId");
            int count = npc != null && StageNpc.IsBaseElementStatus(id) ? (int)npc.ReadModifierAmount(id) : 0;
            ctx.Set("Result", count);
            ctx.Set("Ret", count > 0);
            return ctx;
        }

        /// <summary>从本卡持有者扣除五行状态，返回本次实付。只在效果实际执行时调用一次。</summary>
        [APIFunc("ConsumeElementStacks", APIType.Condition, "按固定层数或上限消耗自身五行状态，返回实付层数", Scope.StageCard,
            "Reference:StageNpc", "StatusId:String", "Count:Int", "RequireFull:Bool", "Result:Int")]
        public static APIContext ConsumeElementStacks(APIContext ctx)
        {
            var owner = ctx.Get<StageNpc>("Reference");
            int paid = owner.ConsumeElementStacks(ctx.GetStringValue("StatusId"), ctx.GetValue("Count", 0),
                ctx.GetValue("RequireFull", false));
            ctx.Set("Result", paid);
            ctx.Set("Ret", paid > 0);
            return ctx;
        }

        // 比例条件和资源缩放共用同一口径，SP 当前值为实际在场体量。
        private static (int Current, int Maximum) ReadCappedResource(StageNpc npc, string resource) => resource switch
        {
            "HP" => (npc.GetHp(), npc.GetHpMax()),
            "MP" => (npc.GetMp(), npc.GetMpMax()),
            "SP" => (npc.GetSp(), npc.GetSpMax()),
            _ => (0, 0)
        };

        /// <summary>判断指定资源是否严格低于一半。奇数上限不先除以二。</summary>
        [APIFunc("CheckResourceBelowHalf", APIType.Condition, "判断自身或敌方的 HP、MP 或 SP 是否低于上限一半", Scope.StageCard,
            "Reference:StageNpc", "Domain:NpcDomain", "Resource:String", "Result:Bool")]
        public static APIContext CheckResourceBelowHalf(APIContext ctx)
        {
            var npc = ConditionNpc(ctx);
            string resource = ctx.GetStringValue("Resource");
            var (current, maximum) = npc == null ? (0, 0) : ReadCappedResource(npc, resource);
            bool matches = 2L * current < maximum;
            ctx.Set("AuraCondition", new ResourceBelowHalf(ctx.GetStringValue("Domain"), resource));
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        /// <summary>读取 HP、MP、SP 或灵盾、属性、亲和的当前值。SP 当前值是已占用体量。</summary>
        [APIFunc("ReadStageResource", APIType.Condition, "读取自身或敌方的资源当前值、缺失值或最大值", Scope.StageCard,
            "Reference:StageNpc", "Domain:NpcDomain", "Resource:String", "Mode:String", "Result:Int")]
        public static APIContext ReadStageResource(APIContext ctx)
        {
            var npc = ConditionNpc(ctx);
            int value = 0;
            if (npc != null)
            {
                string resource = ctx.GetStringValue("Resource");
                string mode = ctx.GetStringValue("Mode");
                if (resource is "HP" or "MP" or "SP")
                {
                    var (current, maximum) = ReadCappedResource(npc, resource);
                    value = mode switch
                    {
                        "Current" => current,
                        "Missing" => maximum - current,
                        "Max" => maximum,
                        _ => 0
                    };
                }
                else if (mode == "Current")
                {
                    value = resource switch
                    {
                        "Shield" => npc.ShieldValue,
                        "QiXue" or "TiPo" or "QiGan" or "ShenShi" or "AffinityJin" or "AffinityMu"
                            or "AffinityShui" or "AffinityHuo" or "AffinityTu" => (int)npc.GetStat(resource),
                        _ => 0
                    };
                }
            }
            ctx.Set("Result", Math.Max(0, value));
            ctx.Set("Ret", value > 0);
            return ctx;
        }

        /// <summary>读取本场累计数。未发生的统计和没有对手时的敌方统计均为零。</summary>
        [APIFunc("ReadStageNpcFlag", APIType.Condition, "读取自身或敌方本场的累计数", Scope.StageCard,
            "Reference:StageNpc", "Domain:NpcDomain", "FlagId:String", "Result:Long")]
        public static APIContext ReadStageNpcFlag(APIContext ctx)
        {
            long value = ConditionNpc(ctx)?.Flags.GetLong(ctx.GetStringValue("FlagId")) ?? 0L;
            ctx.Set("Result", value);
            ctx.Set("Ret", value > 0);
            return ctx;
        }

        /// <summary>按耗尽原因筛选灵盾耗尽事件。</summary>
        [APIFunc("CheckShieldExhaustion", APIType.Condition, "筛选灵盾耗尽原因", Scope.StageCard,
            "Cause:String", "Result:Bool")]
        public static APIContext CheckShieldExhaustion(APIContext ctx)
        {
            string cause = ctx.GetStringValue("Cause");
            bool matches = ctx.EventName == "OnShieldExhausted" && (cause == "Any" || cause == ctx.GetStringValue("Reason"));
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        /// <summary>按发动瞬间的占格判断事件来源是否在指定参考卡的某一方向。</summary>
        [APIFunc("WasCardUsedOnSide", APIType.Condition, "按发动时的占格判断固定六向或 Adjacent 的共边卡是否发动", Scope.StageCard,
            "Reference:StageCard", "Direction:String", "Keyword:String", "Result:Bool")]
        public static APIContext WasCardUsedOnSide(APIContext ctx)
        {
            var source = ctx.SourceCard;
            var reference = ctx.Get<StageCard>("Reference");
            var keyword = ctx.GetStringValue("Keyword", "Any");
            var placements = ctx.EventPlacements;
            var matches = ctx.EventName == "OnUse" && reference?.Owner != null && source != null && !ReferenceEquals(reference, source) &&
                ReferenceEquals(reference.Owner, source.Owner) && (keyword == "Any" || source.GetKeywords().Contains(keyword)) &&
                placements != null && placements.TryGetValue(reference.Id, out var referenceCells) &&
                placements.TryGetValue(source.Id, out var sourceCells) &&
                reference.Owner.Backpack.HasSharedEdge(referenceCells, sourceCells, ctx.GetStringValue("Direction"));
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        /// <summary>判断被移动卡是否新进入参照卡的指定方位。</summary>
        [APIFunc("WasCardMovedIntoSide", APIType.Condition, "按位移前后的实际占格判断是否新进入固定六向或 Adjacent 的共边位置", Scope.StageCard,
            "Reference:StageCard", "Direction:String", "Keyword:String", "Result:Bool")]
        public static APIContext WasCardMovedIntoSide(APIContext ctx)
        {
            var moved = ctx.Get<StageCard>("MovedCard");
            var reference = ctx.Get<StageCard>("Reference");
            var keyword = ctx.GetStringValue("Keyword", "Any");
            var direction = ctx.GetStringValue("Direction");
            var placements = ctx.EventPlacements;
            bool matches = ctx.EventName == "OnCardDisplaced" && moved?.Owner != null && reference != null && moved != reference &&
                ReferenceEquals(moved.Owner, reference.Owner) && (keyword == "Any" || moved.GetKeywords().Contains(keyword)) &&
                placements != null && placements.TryGetValue(reference.Id, out var referenceCells) &&
                placements.TryGetValue(moved.Id, out var newCells) && ctx.PreviousCells.Count > 0 &&
                moved.Owner.Backpack.HasSharedEdge(referenceCells, newCells, direction) &&
                !moved.Owner.Backpack.HasSharedEdge(referenceCells, ctx.PreviousCells, direction);
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        /// <summary>判断一次位移事件中被移动的卡是否为指定实例。</summary>
        [APIFunc("WasCardDisplaced", APIType.Condition, "判断指定卡是否在这一事件中被位移", Scope.StageCard,
            "Reference:StageCard", "Result:Bool")]
        public static APIContext WasCardDisplaced(APIContext ctx)
        {
            var reference = ctx.Get<StageCard>("Reference");
            var matches = ctx.EventName == "OnCardDisplaced" && reference != null &&
                ReferenceEquals(reference, ctx.Get<StageCard>("MovedCard"));
            ctx.Set("Result", matches);
            ctx.Set("Ret", matches);
            return ctx;
        }

        /// <summary>按范围选出卡牌并保存给后续条件使用</summary>
        [APIFunc("SelectCards", APIType.Condition, "按战斗 Domain 选卡", Scope.StageCard, "Domain:CardDomain", "Result:List<StageCard>")]
        public static APIContext SelectCards(APIContext ctx)
        {
            var cards = APIMgr.Instance.GetTargetCard(ctx.GetStringValue("Domain"), ctx);
            // 选中域供后续动作使用。Lua 仍可独立修改返回的副本。
            ctx.Set("SelectedDirection", "");
            ctx.CardTargets = cards.ToList();
            ctx.Set("Result", cards.ToList());
            ctx.Set("Ret", cards.Count > 0);
            return ctx;
        }

        /// <summary>检查目标卡是否有指定关键词</summary>
        private static APIContext MatchTarget(APIContext ctx, Func<StageCard, bool> matches)
        {
            bool result = ctx.Get<StageCard>("Target") is { } target && matches(target);
            ctx.Set("Ret", result);
            ctx.Set("Result", result);
            return ctx;
        }
        /// <summary>是法宝。</summary>
        [APIFunc("IsFabao",APIType.Condition, "判断目标卡牌是否为法宝", Scope.StageCard, "Target:StageCard", "Result:Bool")]
        public static APIContext IsFabao(APIContext ctx)
        {
            return MatchTarget(ctx, card => card.IsFaBao);
        }
        /// <summary>检查目标卡是否有法术关键词</summary>
        [APIFunc("IsFaShu",APIType.Condition, "判断目标卡牌是否为法术", Scope.StageCard, "Target:StageCard", "Result:Bool")]
        public static APIContext IsFaShu(APIContext ctx)
        {
            return MatchTarget(ctx, card => card.IsFaShu);
        }
        /// <summary>检查目标卡是否有功法关键词</summary>
        [APIFunc("IsGongFa",APIType.Condition, "判断目标卡牌是否为功法", Scope.StageCard, "Target:StageCard", "Result:Bool")]
        public static APIContext IsGongFa(APIContext ctx)
        {
            return MatchTarget(ctx, card => card.GetKeywords().Contains("GongFa"));
        }
        /// <summary>检查目标卡是否有道具关键词</summary>
        [APIFunc("IsItem",APIType.Condition, "判断目标卡牌是否为物品", Scope.StageCard, "Target:StageCard", "Result:Bool")]
        public static APIContext IsItem(APIContext ctx)
        {
            return MatchTarget(ctx, card => card.IsItem);
        }
        /// <summary>检查目标卡是否有装备关键词</summary>
        [APIFunc("IsEquip",APIType.Condition, "判断目标卡牌是否为装备", Scope.StageCard, "Target:StageCard", "Result:Bool")]
        public static APIContext IsEquip(APIContext ctx)
        {
            return MatchTarget(ctx, card => card.GetEquip() != null);
        }
        
        /// <summary>检查目标卡是否有招式关键词</summary>
        [APIFunc("IsZhaoShi",APIType.Condition, "判断目标卡牌是否为招式", Scope.StageCard, "Target:StageCard", "Result:Bool")]
        public static APIContext IsZhaoShi(APIContext ctx)
        {
            return MatchTarget(ctx, card => card.IsZhaoShi);
        }
    }
}
