using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 世界条件与动作，由 APIMgr 扫描并导出 Lua 包装。
    /// </summary>
    public static class StoryBaseFunc
    {
        /// <summary>判断本次修士的实际属性值是否严格大于阈值。</summary>
        [APIFunc("NpcStatAbove", APIType.Condition, "修士属性高于指定值", Scope.Npc, "StatId:String", "Threshold:Float", "Result:Bool")]
        public static void NpcStatAbove(StoryContext ctx)
        {
            var npc = ctx.Subject;
            ctx.Set("Result", npc.GetStat(ctx.GetValue("StatId")) > ctx.GetValue<float>("Threshold"));
        }

        /// <summary>判断本次修士是否持有指定特质。</summary>
        [APIFunc("NpcHasTrait", APIType.Condition, "修士拥有指定特质", Scope.Npc, "TraitId:String", "Result:Bool")]
        public static void NpcHasTrait(StoryContext ctx)
        {
            var npc = ctx.Subject;
            ctx.Set("Result", npc.HasTrait(new TraitId(ctx.GetValue("TraitId"))));
        }

        // ── Trait 操作 ────────────────────────────────────────

        /// <summary>给NPC添加特质。参数：int(String), TraitId(String)</summary>
        [APIFunc("GiveTrait", APIType.Action, "给NPC添加特质", Scope.Npc, "int:String", "TraitId:String")]
        public static void GiveTrait(ContextBase ctx)
        {
            string npcIdStr = ctx.GetValue("int", "");
            string traitId = ctx.GetValue("TraitId", "");
            if (!int.TryParse(npcIdStr, out int npcIdVal))
            {
                LogMgr.Instance.Warn("[StoryBaseFunc] GiveTrait npcId 非整数: {0}", npcIdStr);
                return;
            }
            NpcMgr.Instance?.TraitSystem?.AddTrait(NpcMgr.Instance.GetById(npcIdVal), new TraitId(traitId));
            LogMgr.Instance.Dbg("[StoryBaseFunc] GiveTrait npc={0} trait={1}", npcIdVal, traitId);
        }

        /// <summary>移除NPC特质。参数：int(String), TraitId(String)</summary>
        [APIFunc("RemoveTrait", APIType.Action, "移除NPC特质", Scope.Npc, "int:String", "TraitId:String")]
        public static void RemoveTrait(ContextBase ctx)
        {
            string npcIdStr = ctx.GetValue("int", "");
            string traitId = ctx.GetValue("TraitId", "");
            if (!int.TryParse(npcIdStr, out int npcIdVal)) return;
            NpcMgr.Instance?.TraitSystem?.RemoveTrait(NpcMgr.Instance.GetById(npcIdVal), new TraitId(traitId));
            LogMgr.Instance.Dbg("[StoryBaseFunc] RemoveTrait npc={0} trait={1}", npcIdVal, traitId);
        }

        // ── 行为卡操作 ────────────────────────────────────────

        /// <summary>给NPC添加行为卡。参数：int(String), CardDefineId(String)</summary>
        [APIFunc("GiveBehaviorCard", APIType.Action, "给NPC添加行为卡", Scope.Npc, "int:String", "CardDefineId:String")]
        public static void GiveBehaviorCard(ContextBase ctx)
        {
            string npcIdStr = ctx.GetValue("int", "");
            string cardDefineId = ctx.GetValue("CardDefineId", "");
            if (!int.TryParse(npcIdStr, out int npcIdVal)) return;
            if (BehaviorMgr.Instance?.GiveCard(npcIdVal, cardDefineId) == null) return;
            LogMgr.Instance.Dbg("[StoryBaseFunc] GiveBehaviorCard npc={0} card={1}", npcIdVal, cardDefineId);
        }

        // ── 灵气/属性修改 ─────────────────────────────────────

        /// <summary>修改地块五行浓度的预留入口，当前只记录参数。参数：PlaneId(String), Element(String), Delta(Float)</summary>
        [APIFunc("ModifyAura", APIType.Action, "修改地块五行浓度", Scope.Global, "PlaneId:String", "Element:String", "Delta:Float")]
        public static void ModifyAura(ContextBase ctx)
        {
            string planeId = ctx.GetValue("PlaneId", "");
            string element = ctx.GetValue("Element", "");
            float delta = ctx.GetValue("Delta", 0f);
            // TODO: 待 PlaneMgr/TileSystemAura 提供直接修改接口后接入
            LogMgr.Instance.Dbg("[StoryBaseFunc] ModifyAura plane={0} element={1} delta={2}（暂未实现）", planeId, element, delta);
        }

        /// <summary>修改NPC属性值。参数：int(String), StatId(String), Delta(Float)</summary>
        [APIFunc("ModifyStat", APIType.Action, "修改NPC属性值", Scope.Npc, "int:String", "StatId:String", "Delta:Float")]
        public static void ModifyStat(ContextBase ctx)
        {
            string npcIdStr = ctx.GetValue("int", "");
            string statId = ctx.GetValue("StatId", "");
            float delta = ctx.GetValue("Delta", 0f);
            if (!int.TryParse(npcIdStr, out int npcIdVal)) return;
            var npc = NpcMgr.Instance?.GetById(npcIdVal);
            if (npc == null)
            {
                LogMgr.Instance.Warn("[StoryBaseFunc] ModifyStat 找不到 NPC {0}", npcIdVal);
                return;
            }
            // TODO: 接入 StatBlock 的 AddFlat
            LogMgr.Instance.Dbg("[StoryBaseFunc] ModifyStat npc={0} stat={1} delta={2}", npcIdVal, statId, delta);
        }

        // ── Story 触发 ───────────────────────────────────────

        /// <summary>链式触发故事，省略主体时沿用原修士，使用同一随机序列。</summary>
        [APIFunc("TriggerStory", APIType.Action, "链式触发Story", Scope.Global, "StoryId:String", "?SubjectId:String")]
        public static void TriggerStory(StoryContext ctx)
        {
            var subjectId = ctx.GetValue("SubjectId");
            var subject = string.IsNullOrEmpty(subjectId)
                ? ctx.Subject
                : NpcMgr.Instance.GetById(int.Parse(subjectId));
            StoryMgr.Instance.TriggerStory(ctx.GetValue("StoryId"), subject, ctx.SourcePool, ctx.Rng);
        }

        /// <summary>按Tag匹配触发Story。参数：Tags(String)（逗号分隔）</summary>
        [APIFunc("TriggerStoryByTag", APIType.Action, "按Tag匹配触发Story", Scope.Global, "Tags:String")]
        public static void TriggerStoryByTag(StoryContext ctx)
        {
            string tagsStr = ctx.GetValue("Tags", "");
            var tags = tagsStr.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (tags.Count == 0)
            {
                LogMgr.Instance.Warn("[StoryBaseFunc] TriggerStoryByTag 参数 Tags 为空");
                return;
            }

            StoryMgr.Instance.TriggerStoryByTags(tags, ctx.Subject, ctx.SourcePool, ctx.Rng);
        }

        // ── 池操作 ───────────────────────────────────────────

        /// <summary>向宿命池写入条目。参数：SubjectId(String), Time(Float), StoryId(String)</summary>
        [APIFunc("AddToFatePool", APIType.Action, "向宿命池写入条目", Scope.Npc, "SubjectId:String", "Time:Float", "StoryId:String")]
        public static void AddToFatePool(ContextBase ctx)
        {
            string subjectIdStr = ctx.GetValue("SubjectId", "");
            float time = ctx.GetValue("Time", 0f);
            string storyId = ctx.GetValue("StoryId", "");
            if (!int.TryParse(subjectIdStr, out int npcIdVal)) return;
            StoryMgr.Instance?.AddToFatePool(npcIdVal, time, storyId);
            LogMgr.Instance.Dbg("[StoryBaseFunc] AddToFatePool npc={0} time={1} story={2}", npcIdVal, time, storyId);
        }

        /// <summary>向劫缘池写入条目。参数：SubjectId(String), StoryId(String), Weight(Float)</summary>
        [APIFunc("AddToKarmaPool", APIType.Action, "向劫缘池写入条目", Scope.Npc, "SubjectId:String", "StoryId:String", "Weight:Float")]
        public static void AddToKarmaPool(ContextBase ctx)
        {
            int npcId = int.Parse(ctx.GetValue("SubjectId"));
            StoryMgr.Instance.AddToKarmaPool(npcId, ctx.GetValue("StoryId"), ctx.GetValue<float>("Weight"));
        }

        /// <summary>把当前选项交给战前准备。只有接收方给出真实对手才算成功。</summary>
        [APIFunc("RequestBattle", APIType.Action, "请求进入战前准备", Scope.Npc, "OpponentDefineId:String", "Result:Bool")]
        public static void RequestBattle(StoryContext ctx)
        {
            // 同一选项的 JSON 和 Lua 共用一次交接，后续调用只读取首次结果。
            ctx.Battle ??= ctx.OptionId == null || ctx.CardId == null ||
                TrainMgr.Instance.GetByNpcId(ctx.Subject.Id) is not { } train
                ? (null, "只能从本次探索选项进入战前准备。")
                : StoryMgr.Instance.BattleReceiver?.Invoke(train, ctx.GetValue("OpponentDefineId"))
                    ?? (null, "战前准备尚未就绪。");
            ctx.Set("Result", ctx.Battle.Value.Opponent != null);
        }

        /// <summary>按现有成长规则增加本次修士的主功法进度，返回封顶后的实增点数。</summary>
        [APIFunc("AddGongFaProgress", APIType.Action, "增加主功法进度", Scope.Npc, "Amount:Int", "Result:Int")]
        public static void AddGongFaProgress(StoryContext ctx)
        {
            int gained = CultivationMgr.Instance.AddProgress(ctx.Subject, ctx.GetValue<int>("Amount"));
            ctx.Set("Result", gained);
        }

        /// <summary>给当前修士一本未修炼的功法，保留原主功法和装配。</summary>
        [APIFunc("GiveGongFa", APIType.Action, "授予一本零进度功法", Scope.Npc, "GongFaId:String")]
        public static void GiveGongFa(StoryContext ctx) =>
            CultivationMgr.Instance.AddCultivation(ctx.Subject, ctx.GetValue("GongFaId"), currentPoint: 0);

        /// <summary>将法宝卡与器形一同交给本次修士，放入装备格时再生成招式。</summary>
        [APIFunc("GiveEquip", APIType.Action, "授予一件未装配的法宝", Scope.Npc, "CardDefineId:String", "EquipDefineId:String")]
        public static void GiveEquip(StoryContext ctx) =>
            ctx.Subject.GainEquip(ctx.GetValue("CardDefineId"), ctx.GetValue("EquipDefineId"));

        // ── 事件广播 ─────────────────────────────────────────

        /// <summary>通过EventMgr广播事件。参数：EventName(String)</summary>
        [APIFunc("TriggerEvent", APIType.Action, "通过EventMgr广播事件", Scope.Global, "EventName:String")]
        public static void TriggerEvent(ContextBase ctx)
        {
            string eventName = ctx.GetValue("EventName", "");
            if (string.IsNullOrEmpty(eventName))
            {
                LogMgr.Instance.Warn("[StoryBaseFunc] TriggerEvent 参数 EventName 为空");
                return;
            }
            // 带上修士作用域后，事件总线仍会同时通知原有的全局监听者。
            if (ctx is StoryContext story)
                EventMgr.Instance.TriggerEvent(eventName, "", (Scope.Npc, story.SubjectId));
            else
                EventMgr.Instance.TriggerEvent(eventName, "");
            LogMgr.Instance.Dbg("[StoryBaseFunc] TriggerEvent {0}", eventName);
        }
    }
}
