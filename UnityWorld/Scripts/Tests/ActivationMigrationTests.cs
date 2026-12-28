using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests
{
    /// <summary>Main Keyword 的末格发动、法宝生命周期与真实对拼回归。</summary>
    public static class ActivationMigrationTests
    {
        private static int _assertions;
        private static readonly Lua TestLua = new();
        private static void Check(bool condition, string message)
        {
            _assertions++;
            if (!condition) throw new InvalidOperationException("主动机会断言失败：" + message);
        }
        private static Npc NewNpc()
        {
            var npc = BackpackModelTests.CreateNpc();
            npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "activation-test"));
            return npc;
        }
        private static Card Place(Npc npc, string id, int x, int y) => BackpackModelTests.Place(npc, id, x, y);
        private static CombatStage Scene(Npc a, Npc b)
        {
            var scene = new CombatStage();
            scene.Init(7119, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 2000);
            scene.EnablePresentationRecording(true);
            scene.PreStart(); scene.Start();
            return scene;
        }
        private static StageCard Find(CombatStage scene, Npc npc, Card card) => scene.GetCombatants()[npc.Id].GetField().Single(c => c.Id == card.Id);
        private static void To(CombatStage scene, int tick)
        {
            while (!scene.IsFinished && scene.CurrentTick < tick) scene.Tick();
        }
        private static void Light(StageCard card)
        {
            if (card.HasActivationResources()) return;
            foreach (var cost in card.GetManaCost())
            for (int i = 0; i < cost.Value; i++)
            {
                var cell = card.Owner.Backpack.EmptyCells()[0];
                card.Owner.Backpack.PlaceMana(cell, cost.Key.Equals(ElementType.None) ? ElementType.Jin : cost.Key);
                Check(card.Owner.Backpack.TryAssign(cell, card), "主动卡可蓄灵");
            }
        }
        private static Card PassiveArtifact(Npc npc, int x, int y)
        {
            var card = Place(npc, "bp_focus", x, y);
            CardMgr.Instance.KeywordSystem.Initialize(card, ["FaBao"]);
            return card;
        }
        private static void Script(StageCard card, string body)
        {
            card.env = (LuaTable)TestLua.DoString("return {" + body + "}")[0];
            card.env["m_Self"] = card;
            card.env["m_Owner"] = card.Owner;
            card.ScanLuaHooks();
        }
        private static void WithEvent(string name, Action<APIContext> callback, Action action)
        {
            var listener = new DelegateEventListener((_, _, args) => callback((APIContext)args));
            EventMgr.Instance.RegisterEvent("activation-test:" + name, name, ScopeKey.Global, listener);
            try { action(); }
            finally { EventMgr.Instance.RemoveEvent(name, ScopeKey.Global, listener); }
        }
        private static void Fire(CombatStage scene, string name, StageNpc source, StageCard card = null) => scene.TriggerEvent(name, new APIContext { Scene = scene, Caster = source, SourceCard = card });

        public static void Run()
        {
            _assertions = 0;
            ResponseKeyword();
            CustomEventKeyword();
            ResponsePayment(true);
            ResponsePayment(false);
            ResponseTiming(true);
            ResponseTiming(false);
            ResponseOrderAndTargets();
            ResponseContests(false);
            ResponseContests(true);
            ResponseFollowups();
            ResponseChain();
            ScanAndApplyPhases();
            MainKeywordScanResult();
            LongSwordBattle();
            PassiveWindowAndEventIdentity();
            SharedRowQuota();
            FrozenScanAndPending();
            LuaAndEventMgrDispatchOrder();
            DuplicateCardEventResponses();
            EventCyclesAndBudget();
            Console.WriteLine($"ACTIVATION_MIGRATION_TESTS_OK assertions={_assertions}");
        }

        private static void ResponseKeyword()
        {
            var npc = NewNpc();
            var card = Place(npc, "bp_focus", 1, 0);
            var system = CardMgr.Instance.KeywordSystem;
            Check(card.HasScanOpportunity && !card.HasEventOpportunity, "主动法术保留扫描入口");
            system.Initialize(card, ["Response", "FaShu"]);
            Check(NpcSystemCard.ValidateCard(card).Success && card.MainKeyword == "Response" &&
                card.IsFaShu && card.HasActiveAbility && card.HasEventOpportunity && !card.HasScanOpportunity,
                "响应法术可以蓄灵，法术身份不给末格发动机会");
            bool rejected = false;
            try { card.AddKeyword("Active"); }
            catch (InvalidOperationException error) { rejected = error.Message.Contains("Active") && error.Message.Contains("Response"); }
            Check(rejected && card.MainKeyword == "Response" && !card.HasKeyword("Active"), "写入前拒绝第二个主词");
            foreach (string keyword in new[] { "Contest", "Zhan" })
            {
                card.AddKeyword(keyword);
                Check(NpcSystemCard.ValidateCard(card).Success && card.StartsContest, $"响应法术允许 {keyword} 发起拼点");
                card.RemoveKeyword(keyword);
            }
            card.AddKeyword("ZhaoShi");
            Check(!NpcSystemCard.ValidateCard(card).Success, "响应招式需要实际的拼点关键词");
            card.AddKeyword("Zhan");
            Check(NpcSystemCard.ValidateCard(card).Success, "响应斩击可以使用招式身份，发动前仍须检查装备来源");
            card.RemoveKeyword("Zhan");
            card.RemoveKeyword("ZhaoShi");
            card.BaseData.ManaCost.Clear();
            Check(!NpcSystemCard.ValidateCard(card).Success, "无费用的响应卡不能装配");
            system.Initialize(card, ["Passive"]);
            Check(!card.HasScanOpportunity && !card.HasActiveAbility && !card.HasEventOpportunity, "常驻监听不产生付费机会");
            system.Initialize(card, ["FaBao"]);
            Check(card.HasScanOpportunity && !card.HasEventOpportunity, "法宝监听不改变续期时机");
        }

        // 这个主词不叫 Response，没有单卡触发字段，也不使用离线制卡标记。
        private static void CustomEventKeyword()
        {
            var main = new KeywordDefine { ID = "EventUseProbe", IsMain = true, Script = "ActivationMigrationTests.cs" };
            GameDataMgr.Instance.Keywords.AddDefine(main, nameof(ActivationMigrationTests));
            var behavior = (LuaTable)TestLua.DoString("""
                return { Lifecycle = {
                    CanRespond = function() return true end,
                    CanCommitEvent = function(card, e) return e.EventName == "OnProbe" end,
                    OnEventCommitted = function(card) card:SetPhase("Active") end,
                    PaidUseAwaitsApply = function() return true end,
                    ApplyEndPhase = function(card) return card.ChargePhase end
                } }
                """)[0];
            KeywordMgr.Instance.RegisterKeyword(main, behavior);
            var a = NewNpc();
            var placed = Place(a, "bp_focus", 1, 0);
            CardMgr.Instance.KeywordSystem.Initialize(placed, [main.ID]);
            var scene = Scene(a, NewNpc());
            var card = Find(scene, a, placed);
            Light(card);
            To(scene, 10);
            Check(card.HasEventOpportunity && !card.HasScanOpportunity && card.UseCount == 0 && card.LitCount == 1,
                "自定义事件主词获得蓄灵资格，末格不发动");
            Fire(scene, "OnProbe", card.Owner);
            Check(card.UseCount == 1 && card.ApplyCount == 1 && card.LitCount == 0 && card.Owner.ShieldValue == 2,
                "自定义 Lua 主词独自决定事件时机，使用通用支付结算");
            scene.Cleanup();
        }

        // 与关键词共用游戏的 Lua 环境，脚本只装入测试实例，不写入卡牌目录。
        internal static void SetCardScript(StageCard card, string source)
        {
            string file = Path.GetTempFileName();
            try
            {
                File.WriteAllText(file, source);
                card.env = LuaMgr.Instance.LoadScriptTable(file);
            }
            finally { File.Delete(file); }
            card.env["m_Self"] = card;
            card.env["m_Owner"] = card.Owner;
            card.ScanLuaHooks();
        }

        private static void Respond(StageCard card, string trigger, string body)
        {
            CardMgr.Instance.KeywordSystem.Initialize(card, ["Response", "FaShu"]);
            SetCardScript(card, "return { ResponseTrigger='" + trigger + "'," + body + " }");
            card.CallMainKeyword("OnCardPreStart", new APIContext { Caster = card.Owner, SourceCard = card, Scene = card.Scene });
        }

        private static void ResponsePayment(bool spell)
        {
            var a = NewNpc();
            var b = NewNpc();
            var source = Place(a, "bp_focus", 1, 0);
            source.BaseData.ManaCost = new() { [ElementType.Huo] = 1, [ElementType.Mu] = 1 };
            Place(a, "card_huo_gift_stove", 2, 0);
            Place(a, "card_huo_gift_mixed", 3, 0);
            var hit = Place(b, "bp_focus", 1, 0);
            var scene = Scene(a, b);
            var card = Find(scene, a, source);
            var enemy = Find(scene, b, hit);
            Respond(card, "OnShieldExhausted", """
                ResponseCondition = function(self,event) return event.Caster == self.m_Owner end,
                Apply = function(self,ctx)
                    self.origin = ctx.EventSourceCard
                    self.source = ctx.SourceCard
                    self.caster = ctx.Caster
                end
                """);
            if (!spell) card.RemoveKeyword("FaShu");
            Light(card);
            Fire(scene, "OnShieldExhausted", enemy.Owner, enemy);
            Check(card.UseCount == 0 && card.LitCount == 2, "对手破盾不支付");
            var events = new List<APIContext>();
            WithEvent("OnManaUsed", events.Add, () => WithEvent("OnUse", events.Add, () =>
                WithEvent("OnApply", events.Add, () => Fire(scene, "OnShieldExhausted", card.Owner, enemy))));
            Check(events.Select(e => e.EventName).SequenceEqual(["OnManaUsed", "OnUse", "OnApply"]) &&
                events.All(e => e.SourceCard == card && e.Caster == card.Owner && e.TriggerEvent.SourceCard == enemy) &&
                events[0].GetValue("PaidHuo", 0) == 1 && events[0].GetValue("PaidMu", 0) == 1,
                "一次提交保留两种来源和清空前的实付颜色");
            Check(Equals(card.env["origin"], enemy) && Equals(card.env["source"], card) && Equals(card.env["caster"], card.Owner) &&
                card.LitCount == 0 && card.UseCount == 1 && card.ApplyCount == 1, "原事件来源与施术者分开，只结算一次");
            Check(card.Owner.ShieldValue == 4 && card.Owner.Backpack.ScanProgress == (spell ? 4m : 0m),
                "合色炉读取两色实付，借灶火只接左邻法术");
            scene.Cleanup();
        }

        private static void ResponseTiming(bool recording)
        {
            var a = NewNpc();
            var first = Place(a, "bp_focus", 1, 0);
            var second = Place(a, "bp_focus", 2, 0);
            var scene = Scene(a, NewNpc());
            scene.EnablePresentationRecording(recording);
            var instant = Find(scene, a, first);
            var other = Find(scene, a, second);
            Respond(instant, "OnManaCharged", """
                ResponseCondition = function(self,e)
                    return e.SourceCard == self.m_Self and e:GetObject("IsFullyCharged")
                end,
                Apply = function(self,ctx) self.m_Owner:ChangeShield(2) end
                """);
            Respond(other, "OnShieldExhausted", "Apply=function(self,ctx) self.seen=true end");
            using (scene.BeginActivation(instant.Owner.GetField().First(c => c.IsMainCard())))
            {
                Fire(scene, "OnShieldExhausted", instant.Owner);
                instant.Freeze();
                Light(instant);
                instant.Thaw();
                Light(other);
            }
            To(scene, 60);
            Check(instant.UseCount == 0 && other.UseCount == 0 && instant.LitCount == 1 && other.LitCount == 1,
                "同次牌效先充满再解冻、先破盾再蓄满，旧通知、他卡充满、扫描和换轮都不能补发");
            instant.StripAssignedMana(1, ElementType.Jin);
            scene.ClearPresentationEvents();
            Light(instant);
            Check(instant.UseCount == 1 && instant.ApplyCount == 1 && instant.Owner.ShieldValue == 2 && instant.LitCount == 0,
                "重新充满立即结算一次，开关回放结果一致");
            var facts = scene.ReadPresentationEvents().Where(e => e.Card?.Id == instant.Id).ToArray();
            if (recording)
                Check(facts.Select(e => e.Kind).SequenceEqual([StagePresentationKind.ManaAssigned, StagePresentationKind.CardUsed,
                    StagePresentationKind.CardApplied]) && facts[2].Applied?.IsPassive == false && facts[1].ActionId == facts[2].ActionId,
                    "同一步先充满再使用并记录付费生效");
            else Check(facts.Length == 0, "关闭录制后不产生表现事实");
            instant.Owner.ChangeShield(-2);
            Check(other.UseCount == 1 && other.env["seen"] is true, "新破盾可使用已保留的灵元");
            scene.Cleanup();
        }

        private static void ResponseOrderAndTargets()
        {
            var a = NewNpc();
            a.Stats.AddModifier("HpMax", StatModifier.Override(20, "response-order"));
            var right = Place(a, "bp_focus", 2, 0);
            var left = Place(a, "bp_focus", 1, 0);
            var target = Place(a, "bp_focus", 3, 0);
            var scene = Scene(a, NewNpc());
            var first = Find(scene, a, left);
            var second = Find(scene, a, right);
            var third = Find(scene, a, target);
            var owner = first.Owner;
            foreach (var card in new[] { first, second })
            {
                Respond(card, "OnDamage", """
                    ResponseCondition=function(self,e) return self.m_Owner:GetHp() < 10 end,
                    Apply=function(self,ctx) self.m_Owner:ApplyHeal(5) end
                    """);
                Light(card);
            }
            owner.ApplyDamage(new DamageInfo { TargetNpc = owner, Damage = 12 });
            Check(owner.GetHp() == 13 && first.UseCount == 1 && second.UseCount == 0 && second.LitCount == 1,
                "先放的右卡后判断，左卡从 8 回到 13 后右卡不再支付");
            Light(first);
            foreach (var card in new[] { first, second })
                Respond(card, "OnUse", """
                    ResponseCondition=function(self,e)
                        return e.SourceCard == self.target and self.m_Owner:GetField():Contains(e.SourceCard)
                    end,
                    Apply=function(self,ctx) self.m_Owner:TryRecall(ctx.EventSourceCard) end
                    """);
            // 只接受指定目标，避免把响应牌自己的用卡当成下一次召回请求。
            foreach (var card in new[] { first, second }) card.env["target"] = third;
            Fire(scene, "OnUse", owner, third);
            Check(owner.GetReserve().Contains(third) && first.UseCount == 2 && second.UseCount == 0 && second.LitCount == 1,
                "指定目标先被召回，后者不换目标也不支付");
            scene.Cleanup();
        }

        private static void ArmResponse(StageCard card, string trigger, string condition, string contest)
        {
            CardMgr.Instance.KeywordSystem.Initialize(card, ["Response", "Contest", "FaShu"]);
            SetCardScript(card, $$"""
                return {
                    ResponseTrigger = "{{trigger}}",
                    ResponseCondition = function(self, e) return {{condition}} end,
                    Contest = function(self, ctx) {{contest}} end,
                    Apply = function(self, ctx) self.origin = ctx.TriggerEvent.SourceCard end
                }
                """);
            card.CallMainKeyword("OnCardPreStart", new APIContext { Caster = card.Owner, SourceCard = card, Scene = card.Scene });
            Light(card);
        }

        private static void ResponseContests(bool scanBoth)
        {
            var a = NewNpc();
            var b = NewNpc();
            var attack = Place(a, "bp_attack", 1, 0);
            var active = Place(b, "card_huo_shot", 1, 0);
            // 登记顺序与位置刻意相反。
            var cards = Enumerable.Range(1, 4).Reverse().Select(x => Place(b, "bp_focus", x, 1)).Reverse().ToArray();
            var scene = Scene(a, b);
            try
            {
                var source = Find(scene, a, attack);
                var extra = Find(scene, b, active);
                var replies = cards.Select(c => Find(scene, b, c)).ToArray();
                const string incoming = "e.Caster ~= self.m_Owner and e:GetObject('IsAttack') == true";
                ArmResponse(replies[0], "OnUse", incoming, "Defend(ctx, 'Block', 5)");
                ArmResponse(replies[1], "OnUse", incoming, "Attack(ctx, 'Huo', 'SheJi', 1)");
                ArmResponse(replies[2], "OnUse", incoming, "Attack(ctx, 'Huo', 'SheJi', 2)");
                ArmResponse(replies[3], "OnDamage", "e.Caster == self.m_Owner", "Attack(ctx, 'Huo', 'SheJi', 1)");
                Light(source);
                Light(extra);
                source.Owner.Backpack.Charge(9);
                if (scanBoth) extra.Owner.Backpack.Charge(9);
                var order = new List<StageCard>();
                int hp = extra.Owner.GetHp();
                WithEvent("OnUse", e =>
                {
                    if (replies.Contains(e.SourceCard)) order.Add(e.SourceCard);
                }, scene.Tick);
                Check(order.SequenceEqual(replies) && replies.All(card => card.UseCount == 1 && card.ApplyCount == 1 &&
                    card.LitCount == 0 && Equals(card.env["origin"], source)), "三张响应按位置支付，受伤后再反击，结算仍能读到来源卡");
                Check(extra.Owner.GetHp() == hp - 1 && extra.UseCount == (scanBoth ? 1 : 0),
                    "格挡在配对前接住六点斩，响应不等扫描也不挤占主动机会");
                var shots = scene.ReadPresentationEvents().Where(e => e.Damage?.DamageType == "SheJi")
                    .Select(e => e.Damage!.SourceCard!.Id).Where(id => id != extra.Id);
                Check(shots.SequenceEqual(replies.Skip(1).Select(card => card.Id)), "多次响应射击按实际提交顺序全部入伤");
            }
            finally { scene.Cleanup(); }
        }

        private static void ResponseFollowups()
        {
            var a = NewNpc();
            var b = NewNpc();
            var probes = Enumerable.Range(1, 3).Select(x => Place(a, "bp_focus", x, 0)).ToArray();
            var scene = Scene(a, b);
            try
            {
                var cards = probes.Select(c => Find(scene, a, c)).ToArray();
                ArmResponse(cards[0], "OnProbe", "true", "Defend(ctx, 'Block', 5)");
                ArmResponse(cards[1], "OnProbe", "true", "Attack(ctx, 'Jin', 'Ci', 4)");
                ArmResponse(cards[2], "OnProbe", "true", "Attack(ctx, 'Jin', 'Zhan', 6)");
                var owner = cards[0].Owner;
                var straights = new List<StageCard>();
                WithEvent("OnStraight", e => straights.Add(e.SourceCard), () =>
                {
                    Fire(scene, "OnProbe", owner, cards[0]);
                    scene.Tick();
                });
                Check(straights.SequenceEqual([cards[1]]) && cards[0].ApplyCount == 1 && cards[1].ApplyCount == 1 &&
                    cards[2].ApplyCount == 0 && owner.PendingSlot?.SourceCard == cards[2], "防招收招不直击，第二张被催出，末招留在唯一待发槽");
                owner.ForceOwnPending();
                Check(cards[2].ApplyCount == 1 && Equals(cards[2].env["origin"], cards[0]), "延后出槽的响应仍保留最初事件");
            }
            finally { scene.Cleanup(); }
        }

        private static void ResponseChain()
        {
            var a = NewNpc();
            var first = Place(a, "bp_focus", 1, 0);
            var second = Place(a, "bp_focus", 2, 0);
            var scene = Scene(a, NewNpc());
            var x = Find(scene, a, first);
            var y = Find(scene, a, second);
            Respond(x, "OnManaCharged", "Apply=function(self,ctx) self.m_Self:TryChargeMana(self.element) end");
            x.env["element"] = ElementType.Jin;
            Light(x);
            Check(x.UseCount == 1 && x.LitCount == 1, "自身发动中补回的灵元不沿原路径再发动");
            x.StripAssignedMana(1, ElementType.Jin);
            Respond(x, "OnManaCharged", "ResponseCondition=function(self,e) return e.SourceCard == self.m_Self end");
            Respond(y, "OnUse", "Apply=function(self,ctx) ctx.EventSourceCard:TryChargeMana(self.element) end");
            y.env["element"] = ElementType.Jin;
            Light(y);
            Light(x);
            Check(x.UseCount == 2 && y.UseCount == 1 && x.LitCount == 1,
                "甲发动引出乙，乙补满甲，不能沿原路径再发动甲");
            x.StripAssignedMana(1, ElementType.Jin);
            Respond(x, "OnDamage", "Apply=function(self,ctx) self.m_Self:TryChargeMana(self.element) end");
            x.env["element"] = ElementType.Jin;
            Light(x);
            scene.EnablePresentationRecording(false);
            WithEvent("OnUse", e =>
            {
                if (e.SourceCard == x) x.Owner.AddDamage(new DamageInfo { Damage = 1, TargetNpc = x.Owner });
            }, () => Fire(scene, "OnDamage", x.Owner));
            x.Owner.DealDamage();
            Check(x.UseCount == 3 && x.LitCount == 1, "关闭表现后，直接补灵与排队伤害仍保留原发动路径");
            Fire(scene, "OnDamage", x.Owner);
            Fire(scene, "OnDamage", x.Owner);
            Check(x.UseCount == 5, "同 Tick 两个独立事件允许各自发动");
            Respond(x, "OnTick", "Apply=function(self,ctx) self.tick=true end");
            Respond(y, "OnTick", "Apply=function(self,ctx) self.tick=true end");
            Light(y);
            scene.Tick();
            Check(x.env["tick"] is true && y.env["tick"] is true && x.UseCount == 6 && y.UseCount == 2,
                "没有普通 OnTick 钩子的两张响应牌可同时响应场景 Tick");
            Respond(x, "OnCardLeave", "Apply=function(self,ctx) self.m_Self:TryChargeMana(self.element) end");
            x.env["element"] = ElementType.Jin;
            Light(x);
            WithEvent("OnUse", e => x.Owner.RemoveStageCard(y), () => Fire(scene, "OnCardLeave", x.Owner));
            x.Owner.DealFieldChange();
            Check(!x.Owner.GetField().Contains(y) && x.UseCount == 7 && x.LitCount == 1,
                "排队离场引起的事件不能重新发动来源牌");
            scene.Cleanup();
        }

        private static void MainKeywordScanResult()
        {
            var a = NewNpc();
            var b = NewNpc();
            var placed = PassiveArtifact(a, 1, 0);
            var scene = Scene(a, b);
            var card = Find(scene, a, placed);
            var originalDefinition = KeywordMgr.Instance.GetAll().Single(word => word.ID == "FaBao");
            var original = KeywordMgr.Instance.GetKeyword("FaBao");
            using var keyword = (LuaTable)TestLua.DoString("""
                return {
                    OnScanEnd = function(card) card.env.broadcast = true end,
                    Lifecycle = {
                        CanCommitScan = function() return true end,
                        CanRespond = function() return true end,
                        OnScanEnd = function(card, ctx, committed)
                            local env = card.env
                            env.results = (env.results or 0) + 1
                            env.committed = committed
                            env.frozen = card.IsFrozen
                            env.mana = card.LitCount
                            env.uses = card.UseCount
                        end
                    }
                }
                """)[0];
            try
            {
                KeywordMgr.Instance.RegisterKeyword(new() { ID = "FaBao", Script = "ActivationMigrationTests.cs", IsMain = originalDefinition.IsMain }, keyword);
                Script(card, "OnScanEnd=function(self,ctx) self.cardBroadcast=true end");
                Light(card);
                card.Freeze();
                To(scene, 10);
                Check(card.env["committed"] is false && card.env["frozen"] is true && !card.IsFrozen &&
                    Convert.ToInt32(card.env["mana"]) == 1 && Convert.ToInt32(card.env["uses"]) == 0,
                    "冻结末格同步通知失败，保留灵元和次数，通知后才解冻");
                WithEvent("OnUse", ctx =>
                {
                    if (ctx.SourceCard == card)
                        Check(card.env["committed"] is true, "OnUse 分派前主词已拿到成功结果");
                }, () => To(scene, 60));
                Check(Convert.ToInt32(card.env["results"]) == 2 && Convert.ToInt32(card.env["uses"]) == 1 &&
                    Convert.ToInt32(card.env["mana"]) == 0 && card.env["broadcast"] == null && card.env["cardBroadcast"] == null,
                    "成功和失败各一次，只交主词生命周期，成功通知可读实付后的状态");
                Fire(scene, "OnScanEnd", card.Owner, card);
                Check(Convert.ToInt32(card.env["results"]) == 2 && card.env["broadcast"] is true && card.env["cardBroadcast"] is true,
                    "同名战斗广播可执行普通监听，但不能伪造末格结果");
            }
            finally
            {
                KeywordMgr.Instance.RegisterKeyword(originalDefinition, original);
                scene.Cleanup();
            }
        }

        private static void ScanAndApplyPhases()
        {
            var a = NewNpc();
            var b = NewNpc();
            var spell = Place(a, "bp_focus", 1, 0);
            spell.AddKeyword("Contest");
            var attack = Place(a, "bp_attack", 1, 1);
            var scene = Scene(a, b);
            try
            {
                var card = Find(scene, a, spell);
                var pending = Find(scene, a, attack);
                Script(card, """
                    Contest=function(self,ctx) self.contestPhase=self.m_Self.Phase:ToString() end,
                    Apply=function(self,ctx)
                        self.applyPhase=self.m_Self.Phase:ToString()
                        self.m_Self:Apply()
                    end
                    """);
                Check(card.Phase == StageCardPhase.Waiting, "缺灵时等待充灵");
                Light(card);
                Light(pending);
                Check(card.Phase == StageCardPhase.Fulling && pending.Phase == StageCardPhase.Fulling, "满灵后等待末格");
                StageCardPhase? afterApply = null;
                WithEvent("OnApply", ctx =>
                {
                    if (ctx.SourceCard == card) afterApply = card.Phase;
                }, () => To(scene, 10));
                Check((string)card.env["contestPhase"] == "Active" && (string)card.env["applyPhase"] == "Applying",
                    "Lua 从 Phase 读到末格发动和结算中的实际阶段");
                Check(card.ApplyCount == 1 && afterApply == StageCardPhase.Finished && card.Phase == StageCardPhase.Waiting,
                    "Apply 不能重入，事件派发时已完成，刷新后重新等待灵元");

                To(scene, 20);
                Check(pending.Phase == StageCardPhase.InPending && pending.Owner.PendingSlot?.SourceCard == pending,
                    "拼点卡在待发槽中保持 InPending");
                pending.Owner.RemoveStageCard(pending);
                pending.Owner.DealFieldChange();
                To(scene, 50);
                Check(pending.ApplyCount == 1 && pending.Owner.PendingSlot == null,
                    "卡离场前已入槽的拼点仍在轮末直击后结算一次");
            }
            finally { scene.Cleanup(); }
        }

        private static void LongSwordBattle()
        {
            var a = NewNpc();
            var b = NewNpc();
            var equipment = a.GainEquip("card_fabao_jian", "long_sword");
            var weapon = EquipDefineMgr.Instance.Get("long_sword");
            a.EquipFaBao(equipment.Id);
            a.PlaceBackpackCardInternal(equipment.Id, 1, 0);
            var forms = a.GetAllCards().Where(c => c.Id != equipment.Id && c.ParentCardId == equipment.Id).ToArray();
            var thrust = forms.Single(c => c.DefineId == "card_form_ci");
            var slash = forms.Single(c => c.DefineId == "card_form_zhan");
            a.PlaceBackpackCardInternal(thrust.Id, 1, 3);
            a.PlaceBackpackCardInternal(slash.Id, 1, 4);
            a.PlaceBackpackCardInternal(forms.Single(c => c.DefineId == "card_form_ge").Id, 3, 4);
            var slashes = new[] { Place(a, "bp_attack", 1, 1), Place(a, "bp_attack", 1, 2) };
            var guards = Enumerable.Range(1, 4).Select(row => Place(b, "bp_guard", 1, row)).ToArray();
            var scene = Scene(a, b);
            var sword = Find(scene, a, equipment);
            var thrustCard = Find(scene, a, thrust);
            var slashCard = Find(scene, a, slash);
            Check(thrustCard.GetEquipData().GetValue("Attack", 0) == weapon.AttackBase && thrustCard.GetEquipData().GetValue("Defend", 0) == weapon.DefendBase,
                "父法宝未激活时已绑定的招式可读真实攻防");
            foreach (var card in slashes.Select(c => Find(scene, a, c)).Concat(guards.Select(c => Find(scene, b, c))).Append(sword).Append(thrustCard).Append(slashCard))
                Light(card);
            sword.Owner.DoManaDraw();
            Check(sword.Phase != StageCardPhase.Active && sword.UseCount == 0 && sword.LitCount == 2 && sword.Owner.PendingSlot == null,
                "主人抽灵不能直接发动长剑");
            To(scene, 10);
            Check(sword.Phase == StageCardPhase.Active && sword.UseCount == 1 && sword.LitCount == 0 && sword.Owner.PendingSlot == null,
                "长剑满灵扫到末格开启被动，不产生拼点");
            Check(thrustCard.GetEquipData().GetValue("Attack", 0) == weapon.AttackBase && thrustCard.GetEquipData().GetValue("Defend", 0) == weapon.DefendBase,
                "长剑激活后绑定招式仍读取同一份装备攻防");
            To(scene, 30);
            var hit = new ContestData { SourceCard = thrustCard, ContestType = ContestType.Ci, ContestValue = weapon.AttackBase, Element = ElementType.Jin };
            sword.Owner.Straight(hit);
            Check(hit.ContestValue == weapon.AttackBase, "直击保留装备原点数");
            To(scene, 50);
            var values = scene.ReadPresentationEvents().Where(e => e.Contest != null)
                .Select(e => e.Contest.Left.NpcId == a.Id ? e.Contest.Left.Value : e.Contest.Right.Value).ToArray();
            Check(values.SequenceEqual(new[] { 6, 6, weapon.AttackBase + 1, weapon.AttackBase }), "两次斩击获胜只存一份加值，下一次实际招式对拼使用一次");
            Check(thrustCard.UseCount == 1 && slashCard.UseCount == 1, "剑刺和剑斩分别发动一次");
            var victory = new APIContext { Caster = sword.Owner, SourceCard = slashCard };
            victory.Set("WinnerTypeName", "Zhan");
            scene.TriggerEvent("OnContestOverflow", victory);
            Check(sword.env["nextFormBonus"] is true, "激活期记录新胜利");
            To(scene, 60);
            Check(sword.Phase != StageCardPhase.Active && sword.UseCount == 1 && sword.env["nextFormBonus"] is false, "没能续期时清理加值");
            scene.TriggerEvent("OnContestOverflow", victory);
            Check(sword.env["nextFormBonus"] is false, "失活后不领取加值");
            scene.Cleanup();
        }

        private static void PassiveWindowAndEventIdentity()
        {
            var a = NewNpc();
            var b = NewNpc();
            var attack = Place(a, "bp_attack", 1, 0);
            var artifact = PassiveArtifact(a, 2, 1);
            var scene = Scene(a, b);
            var card = Find(scene, a, artifact);
            var enemy = scene.GetCombatants()[b.Id];
            Script(card, "OnPassiveActivated=function(self,ctx) self.starts=(self.starts or 0)+1 end," +
                "OnPassiveDeactivated=function(self,ctx) self.stops=(self.stops or 0)+1 end," +
                "OnProbe=function(self,ctx) self.seen=ctx end");
            var enemyCard = enemy.GetField()[0];
            Fire(scene, "OnProbe", enemy, enemyCard);
            Check(card.env["seen"] == null, "未激活不监听事件");
            Light(Find(scene, a, attack));
            Light(card);
            Check(card.Phase == StageCardPhase.Fulling, "法宝首次满灵时等待扫描");
            To(scene, 20);
            Check(card.Phase == StageCardPhase.Active && card.Owner.PendingSlot?.SourceCard.Id == attack.Id, "满待发槽仍可激活法宝");
            APIContext observed = null;
            WithEvent("OnProbe", ctx => observed = ctx, () => Fire(scene, "OnProbe", enemy, enemyCard));
            Check(observed != null && ReferenceEquals(card.env["seen"], observed) && observed.Caster == enemy && observed.SourceCard == enemyCard,
                "激活期收到实际事件的施放者和来源");
            Light(card);
            Check(card.Phase == StageCardPhase.Active, "激活法宝为续期蓄满灵时仍在生效");
            To(scene, 70);
            Check(card.Phase == StageCardPhase.Active && card.UseCount == 2 && Convert.ToInt32(card.env["starts"]) == 1 && card.env["stops"] == null,
                "激活期可蓄灵并连续续期，激活回调只执行一次");
            Light(card);
            card.Freeze();
            card.Owner.Backpack.AddHaste(100);
            To(scene, 95);
            Check(card.Phase == StageCardPhase.Fulling && !card.IsFrozen && card.UseCount == 2 && card.LitCount == 1 &&
                Convert.ToInt32(card.env["stops"]) == 1, "加速后的实际末格仍会处理冻结解冻和失败到期");
            To(scene, 120);
            Check(card.Phase == StageCardPhase.Active && card.UseCount == 3, "下次完整扫描可重新激活");
            card.Owner.RemoveStageCard(card);
            card.Owner.DealFieldChange();
            Check(card.Phase != StageCardPhase.Active && Convert.ToInt32(card.env["stops"]) == 2, "离场结束激活并执行清理");
            scene.Cleanup();
        }

        private static void SharedRowQuota()
        {
            var a = NewNpc();
            var b = NewNpc();
            var spell = Place(a, "bp_focus", 1, 0);
            var artifact = PassiveArtifact(a, 2, 0);
            var weapon = a.GainEquip("card_fabao_jian", "short_sword");
            a.EquipFaBao(weapon.Id);
            var forms = a.GetAllCards().Where(c => c.Id != weapon.Id && c.ParentCardId == weapon.Id).ToArray();
            var slash = forms.Single(c => c.DefineId == "card_form_zhan");
            var firstAttack = Place(a, "bp_attack", 3, 0);
            a.PlaceBackpackCardInternal(slash.Id, 4, 0);
            a.PlaceBackpackCardInternal(forms.Single(c => c.DefineId == "card_form_jie").Id, 1, 4);
            var scene = Scene(a, b);
            var fabao = Find(scene, a, artifact);
            var form = Find(scene, a, slash);
            var attack = Find(scene, a, firstAttack);
            var left = Find(scene, a, spell);
            Script(left, "Contest=function(self) self.contestCalled=true end");
            Light(fabao);
            Light(attack);
            Light(form);
            To(scene, 10);
            Check(fabao.UseCount == 1 && fabao.Phase == StageCardPhase.Active && attack.UseCount == 1 &&
                form.UseCount == 0 && form.LitCount == 1, "法宝先激活，第一张拼点牌占用同行出招机会，后招保持满灵");
            Light(fabao);
            fabao.Freeze();
            Light(left);
            To(scene, 60);
            Check(left.UseCount == 1 && fabao.UseCount == 1 && fabao.Phase != StageCardPhase.Active &&
                !fabao.IsFrozen && fabao.LitCount == 1 && attack.UseCount == 1 && form.UseCount == 1 && form.LitCount == 0,
                "非拼点法术不占出招机会，冻结法宝到期并保留灵元，上轮等待的招式成功出手");
            Check(left.ApplyCount == 1 && left.env["contestCalled"] == null, "没有拼点关键词的主动卡直接结算 Apply");
            scene.Cleanup();
        }

        private static void FrozenScanAndPending()
        {
            var a = NewNpc(); var b = NewNpc(); var left = Place(a, "bp_attack", 1, 0); var right = Place(a, "bp_focus", 3, 0);
            var scene = Scene(a, b); var lc = Find(scene, a, left); var rc = Find(scene, a, right);
            Light(lc); Light(rc); Check(lc.Freeze() && !lc.Freeze(), "冻结不叠加"); To(scene, 10);
            Check(!lc.IsFrozen && lc.UseCount == 0 && lc.LitCount == 1 && rc.UseCount == 1, "满灵左卡冻结跳过解冻，右卡使用"); scene.Cleanup();

            scene = Scene(a, b); lc = Find(scene, a, left); rc = Find(scene, a, right);
            Light(lc); rc.Freeze(); To(scene, 10);
            Check(lc.UseCount == 1 && !rc.IsFrozen && rc.UseCount == 0, "缺灵且行额度已用的右卡仍在末格解冻"); scene.Cleanup();

            a = NewNpc(); b = NewNpc(); var multi = BackpackModelTests.Place(a, "bp_charge", 2, 1, BackpackRotation.Clockwise60);
            scene = Scene(a, b); var card = Find(scene, a, multi); card.Freeze();
            To(scene, 20); Check(card.IsFrozen, "多格冻结非末格不解冻"); To(scene, 30);
            Check(!card.IsFrozen && card.UseCount == 0, "跨行末格缺灵仍解冻"); scene.Cleanup();

            a = NewNpc(); b = NewNpc(); left = Place(a, "bp_attack", 1, 0);
            scene = Scene(a, b); card = Find(scene, a, left); Light(card); To(scene, 10); card.Freeze(); To(scene, 50);
            Check(card.ApplyCount == 1 && card.IsFrozen && card.Owner.PendingSlot == null, "待发被冻结仍正常结算且保留冻结");
            Light(card); To(scene, 60); Check(!card.IsFrozen && card.UseCount == 1 && card.LitCount == 1, "已待发冻结在下次完整扫描跳过解冻");
            scene.Cleanup();
        }

        private static void LuaAndEventMgrDispatchOrder()
        {
            var owner = NewNpc();
            var source = Place(owner, "bp_focus", 1, 0);
            var scene = Scene(owner, NewNpc());
            try
            {
                var card = Find(scene, owner, source);
                Script(card, """
                    OnQueueParent = function(self, ctx)
                        self.lastHook = "parent"
                        ctx.Scene:TriggerEvent("OnQueueChild", ctx)
                    end,
                    OnQueueChild = function(self, ctx)
                        self.lastHook = "child"
                    end
                    """);

                // EventMgr 监听者读取同一张牌刚执行的 Lua。子事件提前派发或通道颠倒都会改变结果。
                var observed = new List<(string Event, string LuaHook)>();
                void Observe(APIContext ctx) => observed.Add((ctx.EventName, (string)card.env["lastHook"]));
                WithEvent("OnQueueParent", Observe, () =>
                    WithEvent("OnQueueChild", Observe, () => Fire(scene, "OnQueueParent", card.Owner, card)));
                Check(observed.SequenceEqual([("OnQueueParent", "parent"), ("OnQueueChild", "child")]),
                    "先完成父事件的 Lua 和 EventMgr 通道，再处理 Lua 回调排入的子事件");
            }
            finally
            {
                scene.Cleanup();
            }
        }

        private static void DuplicateCardEventResponses()
        {
            var a = NewNpc();
            var b = NewNpc();
            var drawCard = Place(a, "bp_focus", 1, 0);
            var observerCard = Place(a, "bp_focus", 2, 0);
            var scene = Scene(a, b);
            try
            {
                var owner = scene.GetCombatants()[a.Id];
                var opponent = scene.GetCombatants()[b.Id];
                var draw = Find(scene, a, drawCard);
                var observer = Find(scene, a, observerCard);
                Script(draw, """
                    OnManaDraw = function(self, ctx)
                        self.draws = (self.draws or 0) + 1
                        ctx.Caster:DrawMana(1)
                    end
                    """);
                Script(observer, """
                    OnManaDraw = function(self, ctx)
                        self.draws = (self.draws or 0) + 1
                    end,
                    OnPayloadProbe = function(self, ctx)
                        ctx:Set('Amount', 999)
                        self.probes = (self.probes or 0) + 1
                    end
                    """);

                var tick = scene.CurrentTick;
                var mp = owner.GetMp();
                owner.DrawMana(1);
                Check(Convert.ToInt32(draw.env["draws"]) == 1 && Convert.ToInt32(observer.env["draws"]) == 1 && owner.GetMp() == mp - 2,
                    "同链补灵自触发只响应一次，两张监听牌各自可以响应");
                owner.DrawMana(1);
                Check(scene.CurrentTick == tick && Convert.ToInt32(draw.env["draws"]) == 2 &&
                    Convert.ToInt32(observer.env["draws"]) == 2 && owner.GetMp() == mp - 4,
                    "同帧第二次独立补灵仍可触发");

                void Probe(int amount, StageNpc receiver)
                {
                    var ctx = new APIContext { Scene = scene, Caster = owner, SourceCard = draw };
                    ctx.Set("Amount", amount);
                    ctx.Set("Receiver", receiver);
                    scene.TriggerEvent("OnPayloadProbe", ctx);
                }

                WithEvent("OnProbeRoot", _ =>
                {
                    Probe(1, owner);
                    Probe(1, owner);
                    Probe(2, owner);
                    Probe(2, opponent);
                    Probe(2, opponent);
                }, () => Fire(scene, "OnProbeRoot", owner));
                Check(Convert.ToInt32(observer.env["probes"]) == 3,
                    "同链事件按原始数值和接收方区分，Lua 写入的参数不参与后续事件比较");
            }
            finally
            {
                scene.Cleanup();
            }
        }

        private static void EventCyclesAndBudget()
        {
            var a = NewNpc(); var b = NewNpc(); var scene = Scene(a, b); var owner = scene.GetCombatants()[a.Id];
            var seen = 0;
            WithEvent("OnStress", ctx => { seen++; if (seen < 5000) Fire(scene, "OnStress", owner); }, () => Fire(scene, "OnStress", owner));
            Check(seen == 5000 && scene.LargestEventChain == 5000 && !scene.IsFinished, "5000事件链无递归栈增长或静默丢失");
            for (int i = 0; i < 100; i++) Fire(scene, "OnStress", owner);
            Check(!scene.IsFinished, "独立事件不累计为旧链预算");
            bool budgetStopped = false;
            WithEvent("OnLoop", ctx => Fire(scene, "OnLoop", owner), () =>
            {
                try { Fire(scene, "OnLoop", owner); }
                catch (InvalidOperationException ex) { budgetStopped = ex.Message.Contains("10000") && ex.Message.Contains("OnLoop"); }
            });
            Check(budgetStopped && scene.IsFinished && scene.EventFailure != null, "无主动Use的无限事件链超过预算也明确停止");
            scene.Cleanup();
            Console.WriteLine("ACTIVATION_EVENT_PRESSURE finite=5000 independent=100 budget=10000 diagnostics=64");
        }
    }
}
