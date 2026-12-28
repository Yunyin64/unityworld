using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests
{
    /// <summary>真实API/Lua包装与已迁移旧定义的效果回归。</summary>
    public static class EffectMigrationTests
    {
        private static int _count;
        private static void Check(bool condition, string message)
        {
            _count++;
            if (!condition) throw new InvalidOperationException("效果迁移断言失败：" + message);
        }
        private static Npc Npc()
        {
            var npc = BackpackModelTests.CreateNpc();
            npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "effect-test"));
            return npc;
        }
        private static CombatStage Scene(Npc a, Npc b)
        {
            var scene = new CombatStage();
            scene.Init(93471, new[] { (a, CombatTeam.TeamA), (b, CombatTeam.TeamB) }, 500);
            scene.PreStart(); scene.Start(); return scene;
        }
        private static APIContext Ctx(StageNpc npc, string domain = "Self", StageCard source = null)
        {
            var ctx = new APIContext { Caster = npc, Scene = npc.Scene, SourceCard = source };
            ctx.Set("Domain", domain); return ctx;
        }
        private static void Light(StageNpc npc, StageCard card)
        {
            foreach (var (element, count) in card.GetManaCost())
                for (int i = 0; i < count; i++)
                {
                    var cell = npc.Backpack.EmptyCells()[0];
                    npc.Backpack.PlaceMana(cell, element.Equals(ElementType.None) ? ElementType.Jin : element);
                    Check(npc.Backpack.TryAssign(cell, card), "真实元素点亮");
                }
        }
        public static void Run()
        {
            _count = 0;
            ResponseFreeze();
            SpatialAndControl();
            ManaEffects();
            LuaEffectChain();
            StatValidation();
            PassiveEventTiming();
            CardDefinitions();
            Console.WriteLine($"EFFECT_MIGRATION_TESTS_OK assertions={_count}");
        }

        private static void ResponseFreeze()
        {
            var a = Npc();
            var source = BackpackModelTests.Place(a, "bp_focus", 1, 0);
            var scene = Scene(a, Npc());
            var npc = scene.GetCombatants()[a.Id];
            var card = npc.GetField().Single(c => c.Id == source.Id);
            CardMgr.Instance.KeywordSystem.Initialize(card, ["Response", "FaShu"]);
            card.env["ResponseTrigger"] = "OnManaCharged";
            var ctx = Ctx(npc, "Self", card);
            StageBaseFunc.Freeze(ctx);
            Check(card.IsFrozen && card.TryChargeMana(ElementType.Jin) && card.UseCount == 0,
                "响应卡可以冻结，冻结中接受最后一枚但不能发动");
            StageBaseFunc.ThawCard(ctx);
            Check(!card.IsFrozen && card.LitCount == 1 && card.UseCount == 0, "显式解冻不补发");
            StageBaseFunc.Freeze(ctx);
            for (int i = 0; i < 10; i++) scene.Tick();
            Check(!card.IsFrozen && card.LitCount == 1 && card.UseCount == 0, "真实末格解除冻结也不补发");
            scene.Cleanup();
        }

        private static void SpatialAndControl()
        {
            var a = Npc(); var b = Npc();
            var source = BackpackModelTests.Place(a, "bp_focus", 3, 2);
            var top = BackpackModelTests.Place(a, "bp_focus", 4, 0);
            var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
            var card = npc.GetField().Single(c => c.Id == source.Id);
            var ctx = Ctx(npc, "Self", card); ctx.Set("DurationTicks", 20);
            StageBaseFunc.Haste(ctx); Check(npc.Backpack.HasteTicks == 20, "加速只应用于目标角色的背包");
            StageBaseFunc.Haste(ctx); Check(npc.Backpack.HasteTicks == 40, "同类加时");
            StageBaseFunc.Slow(ctx); Check(npc.Backpack.SlowTicks == 20, "减速独立时长");
            ctx.Set("ProgressTicks", 10); StageBaseFunc.Charge(ctx);
            Check(npc.Backpack.ScanProgress == 10m && npc.Backpack.HasteTicks == 40 && npc.Backpack.SlowTicks == 20, "整包充能一次且不扣效果时间");
            Check(scene.GetCombatants()[b.Id].Backpack.ScanProgress == 0, "充能不推进对手");

            foreach (var candidate in npc.GetField().Where(c => c.Id != top.Id && c.HasActiveAbility))
                candidate.Freeze();
            ctx = Ctx(npc, "Random", card); StageBaseFunc.Freeze(ctx);
            Check(npc.GetField().Single(c => c.Id == top.Id).IsFrozen && ctx.CardTargets.Count == 1,
                "随机冻结命中范围内唯一未冻结的主动卡");
            StageBaseFunc.Freeze(ctx);
            Check(ctx.CardTargets.Count == 0 && npc.GetField().Where(c => !c.HasActiveAbility).All(c => !c.IsFrozen),
                "主动卡全冻结后不会改冻被动卡");
            scene.Cleanup();

            a = Npc(); b = Npc(); scene = Scene(a, b); npc = scene.GetCombatants()[a.Id];
            npc.AddModifier("Element_Buff_Huo", 1);
            npc.AddModifier("Element_Debuff_Shui", 2);
            npc.DoManaDraw();
            Check(npc.Backpack.HasteTicks == 10 && npc.Backpack.SlowTicks == 20, "真实元素Buff每层折算10个真实Tick并作用于整包");
            scene.Tick();
            Check(npc.Backpack.HasteTicks == 9 && npc.Backpack.SlowTicks == 19 && npc.Backpack.ScanProgress == 1m, "真实时间仅扣一次，双效果倍率抵消");
            Console.WriteLine("ELEMENT_TIMELINE_OK draw:haste=10,slow=20 tick1:haste=9,slow=19,progress=1");
            scene.Cleanup();
        }

        private static void ManaEffects()
        {
            var a = Npc(); var b = Npc(); var source = BackpackModelTests.Place(a, "bp_charge", 2, 0);
            var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
            npc.Backpack.ManaDustEnabled = true;
            var card = npc.GetField().Single(c => c.Id == source.Id); Light(npc, card);
            using var eventLua = new NLua.Lua();
            card.env = (NLua.LuaTable)eventLua.DoString("return {OnMPChanged=function(self,ctx) self.changes=(self.changes or 0)+1 end}")[0];
            card.ScanLuaHooks();
            var empty = npc.Backpack.EmptyCells();
            npc.Backpack.PlaceMana(empty[0], ElementType.Jin); npc.Backpack.PlaceMana(empty[1], ElementType.Huo);
            var ctx = Ctx(npc); ctx.Set("Element", "None"); ctx.Set("MaxAmount", 3);
            StageBaseFunc.Convert(ctx); Check(npc.Backpack.Mana.Count == 5 && npc.Backpack.Mana.Values.Count(e => e.Equals(ElementType.Dust)) == 3, "MP满回收0个实体，三尘两灵仍在");
            npc.ReduceMP(1); var before = npc.GetMp(); StageBaseFunc.Convert(ctx);
            Check(npc.Backpack.Mana.Count == 4 && npc.GetMp() == before + 1, "仅差1MP只回收一个");
            Check(System.Convert.ToInt32(card.env["changes"]) == 2, "一次回收只发送一次MP变化，满MP回收不发送");
            Check(card.LitCount == 3, "回收保护卡上点亮");
            ctx.Set("MaxAmount", -1); StageBaseFunc.Convert(ctx); Check(npc.Backpack.Mana.Count == 4, "非正请求不删除");
            ctx.Set("Amount", 5); StageBaseFunc.ReduceMana(ctx);
            Check(npc.Backpack.Mana.Count == 0 && card.LitCount == 3, "减灵部分成功且不影响卡上资源");
            npc.ReduceMP(3);
            empty = npc.Backpack.EmptyCells();
            npc.Backpack.PlaceMana(empty[0], ElementType.Jin); npc.Backpack.PlaceMana(empty[1], ElementType.Huo);
            ctx.Set("Element", "Jin"); ctx.Set("MaxAmount", 5); before = npc.GetMp();
            StageBaseFunc.Convert(ctx);
            Check(npc.GetMp() == before + 1 && npc.Backpack.Mana.Count == 1 && npc.Backpack.Mana.Values.Single().Equals(ElementType.Huo), "元素过滤与候选不足只回收实际数量");
            var mp = npc.GetMp(); npc.RecoverMP(-2); npc.ReduceMP(-2); Check(npc.GetMp() == mp, "非正MP操作无副作用");
            scene.Cleanup();

            // Same seed and entity order replay exactly, regardless of dictionary insertion order.
            a = Npc(); b = Npc(); scene = Scene(a, b);
            npc = scene.GetCombatants()[a.Id]; var other = scene.GetCombatants()[b.Id];
            var positions = npc.Backpack.EmptyCells().Take(5).ToArray();
            foreach (var cell in positions) npc.Backpack.PlaceMana(cell, cell == positions[0] ? ElementType.Huo : ElementType.Jin);
            foreach (var cell in positions.Reverse()) other.Backpack.PlaceMana(cell, cell == positions[0] ? ElementType.Huo : ElementType.Jin);
            var soul1 = new SoulData(734); var soul2 = new SoulData(734);
            var r1 = npc.Backpack.RemoveMana(4, null, soul1); var r2 = other.Backpack.RemoveMana(4, null, soul2);
            Check(r1.SequenceEqual(r2) && r1.Select(p => p.Key).Distinct().Count() == 4, "实体随机不放回且稳定候选可重放");
            scene.Cleanup();
        }

        private static void LuaEffectChain()
        {
            var a = Npc(); var b = Npc(); var source = BackpackModelTests.Place(a, "bp_focus", 1, 0);
            var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
            var card = npc.GetField().Single(c => c.Id == source.Id); Light(npc, card);
            npc.Backpack.PlaceMana(new(4, 0), ElementType.Jin);
            using var lua = new NLua.Lua(); lua.LoadCLRPackage(); lua["API"] = APIMgr.Instance;
            var scripts = Path.Combine(Path.GetDirectoryName(CardDefineMgr.Instance.DataDir)!, "LuaScripts");
            lua.DoString(File.ReadAllText(Path.Combine(scripts, "StageNpc_Action.lua")));
            lua.DoString("function chain(ctx) ReduceMana(ctx, 'Self', 'None', 3); Draw(ctx, 'Self', 1) end");
            var apply = (NLua.LuaTable)lua.DoString("return {Apply=function(self,ctx) ReduceMana(ctx, 'Self', 'None', 3) end}")[0];
            card.env = apply; card.ScanLuaHooks();
            while (scene.CurrentTick < 10) scene.Tick();
            Check(card.UseCount == 1 && npc.Backpack.Mana.Count == 0 && card.LitCount == 0, "左侧真实Lua/API减灵使右侧实体不再被扫描分配");
            var free = npc.Backpack.EmptyCells()[0]; npc.Backpack.PlaceMana(free, ElementType.Jin);
            var mp = npc.GetMp(); lua.GetFunction("chain").Call(Ctx(npc));
            Check(npc.Backpack.Mana.Count == 1 && npc.GetMp() == mp - 1, "效果链删除立即腾格供后续Draw使用");
            Check(npc.Backpack.Row == 1 && card.UseCount == 1, "已扫格不倒退重扫");
            scene.Cleanup();
        }

        private static void StatValidation()
        {
            var a = Npc(); var b = Npc();
            var source = BackpackModelTests.Place(a, "bp_attack", 1, 0);
            var scene = Scene(a, b);
            var npc = scene.GetCombatants()[a.Id];
            var card = npc.GetField().Single(c => c.Id == source.Id);
            var ctx = Ctx(npc, "Self", card);
            ctx.Set("StatId", "__unknown_stat__");
            foreach (var action in new Func<APIContext, APIContext>[] { StageBaseFunc.AddStatBuff, StageBaseFunc.AddCardStatBuff })
            {
                var rejected = false;
                try { action(ctx); }
                catch (ArgumentException e) { rejected = e.ParamName == "statId"; }
                Check(rejected, "战斗属性修正拒绝未注册的属性");
            }
            scene.Cleanup();
        }

        private static void PassiveEventTiming()
        {
            var first = Npc();
            var second = Npc();
            var skin = BackpackModelTests.Place(first, "card_monster_shepi", 1, 0);
            var fang = first.GainCard("card_monster_langya");
            first.AssignToReserve(fang.Id);
            var events = new List<(string Name, int? Card)>();
            var listener = new DelegateEventListener((name, _, args) =>
            {
                var ctx = (APIContext)args;
                if (name == "OnCardEnter")
                    Check(ctx.SourceCard is { } card && ctx.Caster == card.Owner && card.Owner.Backpack.Placements.ContainsKey(card.Id),
                        "入场事件携带已经取得占格的卡和主人");
                else if (name == "OnBattleStart")
                    Check(ctx.Caster == null && ctx.SourceCard == null, "开战是一次全场事件");
                events.Add((name, ctx.SourceCard?.Id));
            });
            string[] names = ["OnCardEnter", "OnBattleStart", "OnRoundStart"];
            foreach (string name in names)
                EventMgr.Instance.RegisterEvent("passive-event-timing", name, ScopeKey.Global, listener);
            var scene = new CombatStage();
            try
            {
                scene.Init(93471, [(first, CombatTeam.TeamA), (second, CombatTeam.TeamB)], 500);
                scene.PreStart();
                Check(events.Count == 0, "准备阶段尚未广播入场或开战");
                scene.Start();

                var owner = scene.GetCombatants()[first.Id];
                var skinCard = owner.GetField().Single(card => card.Id == skin.Id);
                var initial = scene.GetCombatants().Values.SelectMany(npc => npc.GetField()).Select(card => card.Id);
                var opening = events.Where(e => e.Name == "OnCardEnter").Select(e => e.Card!.Value);
                Check(opening.Order().SequenceEqual(initial.Order()) &&
                    events.FindLastIndex(e => e.Name == "OnCardEnter") < events.FindIndex(e => e.Name == "OnBattleStart") &&
                    events.FindIndex(e => e.Name == "OnBattleStart") < events.FindIndex(e => e.Name == "OnRoundStart"),
                    "初始阵容逐卡入场，再开战一次，最后进入首轮");
                Check(skinCard.ApplyCount == 0 && owner.ShieldValue == 4, "蛇皮在开战回调加盾，未走自动 Apply");

                int firstLaterEvent = events.Count;
                var fangCard = owner.GetReserve().Single(card => card.Id == fang.Id);
                var skinPosition = owner.Backpack.GetCardPosition(skin.Id)!.Value;
                Check(owner.TryDeploy(fangCard, new BackpackPosition(3, 1)), "候补狼牙首次入场");
                Check(owner.TryRecall(skinCard) && owner.TryDeploy(skinCard, skinPosition), "开场蛇皮召回后再入场");
                var wound = owner.AddWound("bp_wound_small");
                owner.DealFieldChange();
                Check(events.Skip(firstLaterEvent).SequenceEqual([
                    ("OnCardEnter", (int?)fang.Id), ("OnCardEnter", skin.Id), ("OnCardEnter", wound.Id)
                ]) && events.Count(e => e.Name == "OnBattleStart") == 1, "两次部署和新增伤势分别只发入场事件");
                Check(owner.ShieldValue == 4 && skinCard.ApplyCount == 0 && fangCard.ApplyCount == 0 &&
                    owner.GetAllModifiers().All(modifier => modifier.DefineId != "Attack_Changed_Once"),
                    "重新部署蛇皮不再给盾，候补狼牙不补发开战强化");
            }
            finally
            {
                foreach (string name in names)
                    EventMgr.Instance.RemoveEvent(name, ScopeKey.Global, listener);
                scene.Cleanup();
            }
        }

        private static void CardDefinitions()
        {
            var all = CardDefineMgr.Instance.GetAll().Where(c => !c.ID.StartsWith("bp_")).ToArray();
            Check(all.All(c => c.GetShape().Count > 0), "正式卡定义具有合法的本体占格");
            foreach (var definition in all.Where(c => c.ID.StartsWith("card_jin_", StringComparison.Ordinal) ||
                         c.ID.StartsWith("card_mu_", StringComparison.Ordinal) || c.ID.StartsWith("card_shui_", StringComparison.Ordinal) ||
                         c.ID.StartsWith("card_huo_", StringComparison.Ordinal) || c.ID.StartsWith("card_tu_", StringComparison.Ordinal) ||
                         (c.ID.StartsWith("card_monster_", StringComparison.Ordinal) && c.Keywords.Contains("Material"))))
            {
                if (definition.Keywords?.Contains("ZhaoShi") == true) continue;
                // 卡表也保存尚无 Lua 效果的内容。这段回归只执行已有脚本的卡。
                var scriptPath = Path.Combine(CardDefineMgr.Instance.DataDir, "Lua", definition.ID + ".lua");
                if (!File.Exists(scriptPath) || new FileInfo(scriptPath).Length == 0) continue;
                var a = Npc(); var b = Npc(); var source = BackpackModelTests.Place(a, definition.ID, 1, 0);
                var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
                var card = npc.GetField().Single(c => c.Id == source.Id);
                if (card.HasActiveAbility)
                {
                    Check(card.GetManaCost().Values.Sum() > 0, definition.ID + "具有主动点亮需求");
                    StageCard lightWound = null;
                    if (definition.ID == "card_mu_heal_wound")
                    {
                        lightWound = npc.AddWound("bp_wound_small");
                        npc.DealFieldChange();
                        Check(npc.GetField().Contains(lightWound) && lightWound.GetSize() == 1, "疗愈发动前有一格伤势可选");
                    }
                    Light(npc, card); while (scene.CurrentTick < 50 && !scene.IsFinished) scene.Tick();
                    Check(card.UseCount == 1 && card.ApplyCount == 1, definition.ID + "真实定义Lua一次Use/Apply");
                    if (lightWound != null) Check(!npc.GetField().Contains(lightWound), "疗愈会实际移除该伤势");
                }
                else
                {
                    Check(!card.CanAcceptMana(ElementType.Jin) && card.UseCount == 0 && card.ApplyCount == 0,
                        definition.ID + "纯被动不收灵，开战也不走 Apply");
                    if (definition.ID == "card_monster_langya")
                        Check(npc.GetAllModifiers().SingleOrDefault(m => m.DefineId == "Attack_Changed_Once")?.CurrentStack == 2,
                            "狼牙在开场时提供一次下次攻击强化 2");
                    if (definition.ID == "card_monster_shoupi")
                        Check(npc.GetAllModifiers().SingleOrDefault(m => m.DefineId == "Defend_Changed_Once")?.CurrentStack == 2,
                            "兽皮在开场时提供一次下次防御强化 2");
                    if (definition.ID == "card_monster_shepi")
                        Check(npc.ShieldValue == 4, "蛇皮开场获得 4 点灵盾");
                    if (definition.ID == "card_monster_yingyan")
                        Check(npc.GetAllModifiers().SingleOrDefault(m => m.DefineId == "Ci_DamageOut_Changed")?.CurrentStack == 2,
                            "鹰眼开场获得 2 点刺击出伤修正");
                    if (definition.ID == "card_monster_meat")
                        Check(npc.GetStat("QiXue") == a.GetStat("QiXue") + 1, "兽肉开场获得 1 点气血");
                }
                Console.WriteLine($"CARD_EFFECT_OK id={definition.ID} size={card.GetSize()} use={card.UseCount} apply={card.ApplyCount}");
                scene.Cleanup();
            }

            // 基础兵器和爪招都用通用灵元，实际攻击类型由各自的脚本决定。
            var expected = new (string Form, string Weapon, ContestType Type, ElementType Mana)[]
            {
                ("card_form_zhan", "long_sword", ContestType.Zhan, ElementType.None),
                ("card_form_ci", "long_sword", ContestType.Ci, ElementType.None),
                ("card_form_za", "great_sword", ContestType.Da, ElementType.None),
                ("card_form_yao", "monster_claw", ContestType.Ci, ElementType.None),
                ("card_form_strike", "monster_claw", ContestType.Ci, ElementType.None)
            };
            foreach (var (formId, weaponId, type, mana) in expected)
            {
                var a = Npc(); var b = Npc();
                var equipment = a.GainEquip(weaponId == "monster_claw" ? "card_monster_lizhao" : "card_fabao_jian", weaponId);
                // 正式利爪提供斩和咬。抓击另装在本次独立实例，继续覆盖其真实脚本。
                if (formId == "card_form_strike") equipment.GetEquip().FormList.Add(formId);
                var attack = EquipDefineMgr.Instance.Get(weaponId).AttackBase;
                a.EquipFaBao(equipment.Id);
                var forms = a.GetAllCards().Where(c => c.Id != equipment.Id && c.ParentCardId == equipment.Id).ToArray();
                var selected = forms.Single(c => c.DefineId == formId);
                a.PlaceBackpackCardInternal(selected.Id, 1, 0);
                int column = 0;
                foreach (var form in forms.Where(c => c.Id != selected.Id)) a.PlaceBackpackCardInternal(form.Id, column++, 1);
                var scene = Scene(a, b);
                var owner = scene.GetCombatants()[a.Id];
                var card = owner.GetField().Single(c => c.Id == selected.Id);
                var cost = card.GetManaCost();
                Check(card.GetSize() == 1 && cost.Count == 1 && cost.TryGetValue(mana, out int amount) && amount == 1,
                    formId + "一格招式需要一份指定灵元");
                Light(owner, card);
                while (scene.CurrentTick < 10 && !scene.IsFinished) scene.Tick();
                Check(owner.PendingSlot?.SourceCard == card && owner.PendingSlot.ContestValue == attack && owner.PendingSlot.ContestType == type,
                    formId + "真实脚本使用绑定装备的点数和拼点类型");
                while (scene.CurrentTick < 50 && !scene.IsFinished) scene.Tick();
                Check(card.UseCount == 1 && card.ApplyCount == 1, formId + "真实招式进入待发并结算一次");
                Console.WriteLine($"MIGRATED_FORM_OK id={formId} weapon={weaponId} type={type} attack={attack}");
                scene.Cleanup();
            }
        }
    }
}
