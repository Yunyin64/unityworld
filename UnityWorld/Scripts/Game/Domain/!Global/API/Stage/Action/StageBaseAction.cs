using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 局内通用操作。
    /// 每个方法以 [APIFunc] 标记，由 APIMgr 反射扫描自动注册。
    /// 角色和卡牌均取自本场的 APIContext。
    /// </summary>
    public static partial class StageBaseFunc
    {
        /// <summary>创建尚未指定受益者、也未登记的状态实例。</summary>
        [APIFunc("CreateAuraModifier", APIType.Action, "创建待组装的光环状态", Scope.StageCard,
            "Result:StageNpcModifier")]
        public static APIContext CreateAuraModifier(APIContext ctx)
        {
            ctx.Set("Result", StageNpcModifier.CreateDynamic());
            return ctx;
        }

        /// <summary>只向传入的状态实例追加属性修正。</summary>
        [APIFunc("AddModifierStat", APIType.Action, "为指定状态追加属性修正", Scope.StageCard,
            "Modifier:StageNpcModifier", "StatId:String", "Amount:Float", "ModifierType:String")]
        public static APIContext AddModifierStat(APIContext ctx)
        {
            ctx.Get<StageNpcModifier>("Modifier").StatModifiers.Add(new StatModifierEntry
            {
                StatId = ctx.GetStringValue("StatId"),
                Type = Enum.Parse<ModifierType>(ctx.GetStringValue("ModifierType")),
                Value = ctx.GetValue<float>("Amount")
            });
            return ctx;
        }

        /// <summary>追加持续数值行为，保留每个行为自己的数值。</summary>
        [APIFunc("AddModifierEffect", APIType.Action, "为指定状态追加持续数值效果", Scope.StageCard,
            "Modifier:StageNpcModifier", "BuffId:String", "Amount:Int")]
        public static APIContext AddModifierEffect(APIContext ctx)
        {
            ctx.Get<StageNpcModifier>("Modifier").Effects.Add((ctx.GetStringValue("BuffId"), ctx.GetValue<int>("Amount")));
            return ctx;
        }

        /// <summary>向指定受益者提交一枚光环。同目标的独立提交按顺序保留。</summary>
        [APIFunc("ApplyAuraModifier", APIType.Action, "提交一枚由来源卡维持的状态", Scope.StageCard,
            "Domain:NpcDomain", "Modifier:StageNpcModifier")]
        public static APIContext ApplyAuraModifier(APIContext ctx)
        {
            var target = APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx).SingleOrDefault();
            if (target?.IsActive != true) return ctx;
            var modifier = ctx.Get<StageNpcModifier>("Modifier");
            var submitted = ctx.SubmittedAuras ??= [];
            modifier.SetAuraSource(ctx.SourceCard, target, submitted.Count(item => item.Owner == target));
            submitted.Add(modifier);
            return ctx;
        }

        /// <summary>补充指定卡的弹药，返回实际补充的总发数。</summary>
        [APIFunc("RefillAmmo", APIType.Action, "补充目标卡的弹药", Scope.StageCard,
            "Domain:CardDomain", "Amount:Int")]
        public static APIContext RefillAmmo(APIContext ctx)
        {
            var count = ctx.GetValue("Amount", 0);
            long restored = 0;
            foreach (var card in APIMgr.Instance.GetTargetCard(ctx.GetStringValue("Domain"), ctx).Distinct())
                restored += card.RefillAmount(count);
            ctx.Set("RestoredAmmo", restored);
            ctx.Set("Ret", restored > 0);
            return ctx;
        }

        /// <summary>请求指定卡离场。实际执行时，场地将本次原因交给 OnLeave。</summary>
        [APIFunc("RemoveCard", APIType.Action, "使指定战斗卡离场", Scope.StageCard,
            "Domain:CardDomain", "Reason:String")]
        public static APIContext RemoveCard(APIContext ctx)
        {
            var reason = ctx.GetStringValue("Reason", "Effect");
            foreach (var card in APIMgr.Instance.GetTargetCard(ctx.GetStringValue("Domain"), ctx).Distinct())
            {
                var owner = card.Owner;
                if (owner != null && (owner.GetField().Contains(card) || owner.GetReserve().Contains(card)))
                    owner.QueueCardRemoval(card, reason);
            }
            return ctx;
        }

        /// <summary>选择目标并尝试沿指定方向滑移，统计成功移动的卡牌。</summary>
        [APIFunc("SlideCard", APIType.Action, "整牌滑移至受阻，外移沿选区共边方向推动。RandomOne 从能走的目标中随机选一张", Scope.StageCard,
            "Domain:CardDomain", "Direction:String", "?Pick:String")]
        public static APIContext SlideCard(APIContext ctx)
        {
            var direction = StageBackpack.ReadSlideDirection(ctx.GetObject("Direction"));
            var domain = ctx.GetStringValue("Domain");
            var pickOne = ctx.GetStringValue("Pick", "All") == "RandomOne";
            var randomTarget = !pickOne && domain == "TargetRandom";
            var candidates = APIMgr.Instance.GetTargetCard(domain switch
            {
                "TargetRandom" => "TargetAll",
                "Random" => "All",
                _ => domain
            }, ctx).Where(card => !card.IsFixed).Distinct().ToArray();
            if (direction == StageCardSlideType.Outward)
            {
                var side = ctx.GetStringValue("SelectedDirection");
                if (domain != "Selected" || side.Length == 0) candidates = [];
                else if (side != "Adjacent")
                {
                    // 同一张牌可与来源在多侧共边。指定方位只沿原选区方向推，受阻时不改向。
                    direction = StageBackpack.ReadSlideDirection(side);
                    candidates = candidates.Intersect(APIDomainFunc.GetDirectionalCards(ctx.SourceCard, side, "Any")).ToArray();
                }
            }
            if (pickOne)
            {
                // 先按牌抽选，再由该牌在可走的方向中抽选。多处共边不增加被抽中的机会。
                var movable = candidates.Where(card => card.Owner.Backpack.TrySlide(card, direction, ctx.Caster,
                    ctx.SourceCard, checkOnly: true)).OrderBy(card => card.Id).ToArray();
                candidates = movable.Length <= 1 ? movable : [movable[ctx.Caster.Scene.RandomIndex(movable.Length)]];
            }
            else if (domain == "Random" && candidates.Length > 0)
            {
                Array.Sort(candidates, (left, right) => left.Id.CompareTo(right.Id));
                candidates = [candidates[ctx.Caster.Scene.Soul.Random(0, candidates.Length)]];
            }
            int movedCount = 0;
            for (int i = 0; i < candidates.Length; i++)
            {
                if (randomTarget)
                {
                    // 随机遍历候选，直到一张卡确实可以在该方向滑移。
                    var index = ctx.Caster.Scene.Soul.Random(i, candidates.Length);
                    (candidates[i], candidates[index]) = (candidates[index], candidates[i]);
                }
                var card = candidates[i];
                if (card.Owner == null || !card.Owner.SlideStageCard(card, direction, ctx.Caster, ctx.SourceCard)) continue;
                movedCount++;
                if (randomTarget) break;
            }
            ctx.Set("MovedCount", movedCount);
            ctx.Set("Ret", movedCount > 0);
            return ctx;
        }

        /// <summary>修改目标装备或目标招式所属装备的攻、防、速。</summary>
        [APIFunc("ChangeEquipmentStat", APIType.Action, "修改目标装备的攻防速", Scope.StageCard,
            "Domain:CardDomain", "Stat:String", "Delta:Float", "Rounds:Int")]
        public static APIContext ChangeEquipmentStat(APIContext ctx)
        {
            var stat = ctx.GetStringValue("Stat");
            var delta = ctx.GetValue("Delta", 0f);
            var rounds = ctx.GetValue("Rounds", 0);
            var ids = new HashSet<(int OwnerId, int EquipmentId)>();
            foreach (var target in APIMgr.Instance.GetTargetCard(ctx.GetStringValue("Domain"), ctx))
            {
                if (target.Owner == null) continue;
                var id = target.IsZhaoShi ? target.ParentCardId : target.Id;
                if (ids.Add((target.Owner.Id, id))) target.Owner.ChangeEquipmentStat(target, stat, delta, rounds);
            }
            return ctx;
        }

        /// <summary>给予额外灵盾，减伤后的伤害优先扣盾。</summary>
        [APIFunc("GainShield", APIType.Action, "获得灵盾", Scope.StageNpc, "Domain:NpcDomain", "Amount:Int")]
        public static APIContext GainShield(APIContext ctx)
        {
            var amount = ctx.GetValue("Amount", 0);
            if (amount <= 0) return ctx;
            foreach (var target in APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx))
                target.ChangeShield(amount, ctx.Caster, ctx.SourceCard);
            return ctx;
        }

        // ── 效果类 ────────────────────────────────────────────

        /// <summary>对 Domain 指定的角色施加 HealValue 点治疗，逐个结算施术者和目标的治疗修正。</summary>
        [APIFunc("Heal", APIType.Action, "恢复战斗中HP", Scope.StageNpc, "Domain:NpcDomain", "HealValue:Int")]
        public static APIContext Heal(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return ctx;
            ctx.NpcTargets = APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx);

            int healValue = ctx.GetValue("HealValue", 0);
            foreach (var npc in ctx.NpcTargets)
            {
                npc.ApplyHeal(healValue, caster);
            }
            return ctx;
        }

        // ── 破甲/护盾类 ──────────────────────────────────────

        /// <summary>破甲：消除目标护盾值。参数：Domain(NpcDomain), BreakValue(Int)</summary>
        [APIFunc("ArmorBreak", APIType.Action, "消除目标护盾值", Scope.StageNpc, "Domain:NpcDomain", "BreakValue:Int")]
        public static APIContext ArmorBreak(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return ctx;
            ctx.NpcTargets = APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx);

            int breakValue = ctx.GetValue("BreakValue", 0);
            foreach (var npc in ctx.NpcTargets)
            {
                int actual = Math.Min(npc.ShieldValue, breakValue);
                if (actual > 0)
                    npc.ChangeShield(-actual, ctx.Caster, ctx.SourceCard);
            }
            return ctx;
        }

        // ── Buff 类 ──────────────────────────────────────────

        /// <summary>给目标 NPC 添加 Buff，可选按持有者轮次到期。</summary>
        [APIFunc("AddNpcBuff", APIType.Action, "给目标NPC添加Buff", Scope.StageNpc,
            "Domain:NpcDomain", "BuffId:String", "Stacks:Int", "Duration:Float", "?DurationRounds:Int")]
        public static void AddNpcBuff(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return;
            ctx.NpcTargets = APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx);

            string buffId = ctx.GetValue("BuffId", "");
            int stacks = ctx.GetValue("Stacks", 1);
            float duration = ctx.GetValue("Duration", -1f);
            int? rounds = ctx.GetObject("DurationRounds") == null ? null : ctx.GetValue("DurationRounds", -1);
            // Lua 包装仅写入显式提供的可选参数，避免同一上下文后续施加沿用此次轮数。
            if (rounds.HasValue) ctx.Set<int?>("DurationRounds", null);

            if (string.IsNullOrEmpty(buffId)) return;

            foreach (var npc in ctx.NpcTargets)
            {
                if (rounds.HasValue) npc.AddRoundModifier(buffId, stacks, rounds.Value);
                else npc.AddModifier(buffId, stacks, duration);
            }
        }

        // ── 轻量属性修正类 ──────────────────────────────────────

        /// <summary>给目标添加本场属性修正，可让当前 HP 随上限的实际增量一起增长。</summary>
        [APIFunc("AddStatBuff", APIType.Action, "给目标添加永久属性修正", Scope.StageNpc, "Domain:NpcDomain", "StatId:String", "Value:Float", "ModifierType:String", "SourceId:String", "SyncHp:Bool")]
        public static APIContext AddStatBuff(APIContext ctx)
        {
            var caster = ctx.Caster;
            if (caster == null) return ctx;
            ctx.NpcTargets = APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx);

            string statId = ctx.GetValue("StatId", "");
            StageStatValidation.RequireRegisteredStat(statId, nameof(Npc));
            float value = ctx.GetValue("Value", 0f);
            string modifierType = ctx.GetValue("ModifierType", "Flat");
            string sourceId = ctx.GetValue("SourceId", "");

            if (!Enum.TryParse<ModifierType>(modifierType, true, out var type))
            {
                LogMgr.Instance.Warn($"[StatBuff] 无法解析 ModifierType: '{modifierType}'，已忽略");
                return ctx;
            }

            if (string.IsNullOrEmpty(statId)) return ctx;

            bool syncHp = ctx.GetValue("SyncHp", false);
            foreach (var npc in ctx.NpcTargets)
            {
                int before = syncHp ? npc.GetHpMax() : 0;
                npc.AddStatBuff(statId, value, type, string.IsNullOrEmpty(sourceId) ? null : sourceId);
                // 同步增长保留原有的缺血量，不受治疗加成影响，也不派发 OnHeal。
                if (syncHp) npc.RecoverHP(npc.GetHpMax() - before);
            }
            return ctx;
        }

        // ── 卡组操作类 ────────────────────────────────────────

        /// <summary>按体量和可选伤势标签筛选后，随机治愈一张符合条件的伤势卡。</summary>
        [APIFunc("RemoveRandomWound", APIType.Action, "移除目标随机一张伤势卡", Scope.StageNpc,
            "Domain:NpcDomain", "Size:Int", "Exact:Bool", "?WoundTag:String")]
        public static APIContext RemoveRandomWound(APIContext ctx)
        {
            string tag = ctx.GetStringValue("WoundTag");
            ctx.Set("WoundTag", ""); // 同卡的下一段普通治疗不继承本次筛选。
            var caster = ctx.Caster;
            if (caster == null) return ctx;
            ctx.NpcTargets = APIMgr.Instance.GetTargetNpc(ctx.GetStringValue("Domain"), ctx);

            int size = ctx.GetValue("Size", 1);
            bool exact = ctx.GetValue("Exact", true);

            foreach (var npc in ctx.NpcTargets)
            {
                var deck = npc.GetField();
                var wounds = deck.Where(c => c.IsWound && (exact ? c.GetSize() == size : c.GetSize() <= size)
                    && (tag.Length == 0 || c.BaseData.Tags.Contains(tag))).ToList();
                if (wounds.Count == 0) continue;

                var picked = wounds[npc.Scene.Soul.Random(0, wounds.Count)];
                npc.HealWound(picked);
                LogMgr.Instance.Dbg("[RemoveRandomWound] {0} 移除伤势卡: {1} (Size:{2})", npc.GetName(), picked.DisplayName, picked.GetSize());
            }

            return ctx;
        }

    }
}
