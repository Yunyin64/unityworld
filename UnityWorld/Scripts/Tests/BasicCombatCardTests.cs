using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests;

/// <summary>单独运行已选卡的小样本，不依赖整套模板回归。</summary>
public static class BasicCombatCardTests
{
    private static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException("基础卡检查失败：" + message);
    }

    /// <summary>核对同一来源的生命周期和数值结算。</summary>
    public static void Run()
    {
        VerifyCatalog();
        VerifyModifiers();
        VerifyOpening();
        VerifySpells();
        VerifyTemplates();
        Console.WriteLine("BASIC_COMBAT_CARDS_OK");
    }

    private static void VerifyTemplates()
    {
        var fighters = new Dictionary<string, Npc>();
        foreach (var id in new[] { "test_npc_a", "test_npc_b", "monster_wolf_0",
                     "trial_lu_qinglan", "trial_shen_guiyun", "trial_gu_changfeng" })
        {
            var npc = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get(id));
            Check(npc != null && npc.ValidateBackpackLayout().Success, id + " 正式模板");
            Check(npc.GetStageCardSnapshot().AllCards.All(card => LuaMgr.Instance.HasCardScript(card.DefineId)), id + " 装配卡脚本");
            fighters.Add(id, npc);
        }
        var martial = fighters["test_npc_a"];
        Check(martial.GetPath() == PracticePath.Wu && fighters["test_npc_b"].GetPath() == PracticePath.Ling &&
            fighters["monster_wolf_0"].GetPath() == PracticePath.None, "保留武修、灵修、怪物的装配规则");
        var scene = new CombatStage();
        try
        {
            Check(scene.Init(173, [(martial, CombatTeam.TeamA), (fighters["test_npc_b"], CombatTeam.TeamB)]).Success, "真实配装进战");
            scene.PreStart();
            scene.Start();
            var owner = scene.GetCombatants()[martial.Id];
            var sword = owner.GetField().Single(card => card.DefineId == "card_fabao_jian");
            var forms = owner.GetField().Where(card => card.ParentCardId == sword.Id && card.IsZhaoShi).ToList();
            int before = sword.GetEquip().Attack;
            Check(forms.Count == 3, "长剑三个招式绑定");
            Use(forms.Single(card => card.DefineId == "card_form_zhan"), ElementType.Jin);
            Check(sword.GetEquip().Attack == before + 1, "临阵磨枪只强化对应武器一次");
        }
        finally { scene.Cleanup(); }
    }

    private static void VerifyCatalog()
    {
        // 这六张在原功法卡表中就地补全，其余定义按批次文件读取。
        var ids = new HashSet<string> { "Ling_TuNa", "Ling_JuLing", "Ling_XuanRui", "Ling_XuanSheng", "wu_stone_body", "hun_frost_mind" };
        foreach (var file in new[] { "BasicSpells", "BasicItems", "BasicArtifacts", "BasicGongFa" })
        {
            using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(CardDefineMgr.Instance.DataDir, file + ".json")));
            foreach (var row in data.RootElement.EnumerateArray())
                Check(ids.Add(row.GetProperty("ID").GetString()), "卡 ID 重复");
        }
        Check(ids.Count == 153, "已选清单应有 153 个独立 ID");
        foreach (string id in ids)
        {
            var card = CardDefineMgr.Instance.Get(id);
            Check(card != null && card.GetShape().Count > 0, id + " 卡形");
            if (card.Keywords.Contains("GongFa")) Check(CultivationDefineMgr.Instance.Contains(id), id + " 功法定义");
            if (card.Keywords.Contains("Item")) Check(ItemDefineMgr.Instance.Contains(id), id + " 物品定义");
            using var script = LuaMgr.Instance.LoadCardScript(card);
            Check(script != null && script.Values.OfType<NLua.LuaFunction>().Any(), id + " 无有效牌效");
        }
    }

    private static void Use(StageCard card, params ElementType[] mana)
    {
        foreach (var element in mana) Check(card.TryChargeMana(element), card.DefineId + " 蓄灵");
        bool used = false;
        card.ResolveScanEnd(ref used);
        Check(used, card.DefineId + " 末格发动");
    }

    private static void VerifyOpening()
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        a.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "sample"));
        BackpackModelTests.Place(a, "card_item_xian_ji_fu", 1, 0);
        BackpackModelTests.Place(a, "card_item_xian_ji_fu", 2, 0);
        BackpackModelTests.Place(a, "card_item_bing_feng_fu", 3, 0);
        BackpackModelTests.Place(a, "card_item_gan_qi_huan", 1, 1);
        BackpackModelTests.Place(a, "card_item_chu_ling_jie", 2, 1);
        BackpackModelTests.Place(a, "card_item_hui_ling_dan", 3, 1);
        BackpackModelTests.Place(a, "card_item_yang_xue_huan", 1, 2);
        BackpackModelTests.Place(a, "card_item_ning_shen_huan", 2, 2);
        BackpackModelTests.Place(a, "card_item_jie_yuan_huan", 3, 2);
        BackpackModelTests.Place(b, "card_fabao_hou_dun", 1, 0);
        BackpackModelTests.Place(b, "card_basic_lei_ji", 3, 0);
        var scene = new CombatStage();
        try
        {
            Check(scene.Init(171, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)]).Success, "符箓样本装配");
            scene.PreStart();
            scene.Start();
            var owner = scene.GetCombatants()[a.Id];
            var rival = scene.GetCombatants()[b.Id];
            Check(owner.GetReserve().Count == 3 && owner.Backpack.ScanProgress == 40 &&
                owner.GetReserve().All(c => c.ApplyCount == 1 && !c.HasHook("OnBattleStart")), "符箓关键词统一发动并召回");
            Check(rival.GetField().Single(c => c.IsFrozen).DefineId == "card_basic_lei_ji", "冰封符只冻主动卡");
            var talisman = owner.GetReserve().First(c => c.DefineId == "card_item_xian_ji_fu");
            Check(owner.TryDeploy(talisman, new BackpackPosition(2, 1)) && talisman.ApplyCount == 1 &&
                owner.Backpack.ScanProgress == 40, "部署不重复开战");
            var ring = owner.GetField().Single(c => c.DefineId == "card_item_chu_ling_jie");
            Check(owner.GetQiXue() == 11 && owner.GetHp() == 22 && owner.GetQiGan() == 11 &&
                owner.GetSpMax() == 11 && owner.GetJiYuan() == 11, "四种属性环同时生效");
            Check(owner.Stats.GetReadOnly("MpMax") == 38 && owner.Stats.Get("MpMax") == 30 &&
                owner.GetMpMax() == 38 && owner.GetMpMax() == 38, "派生公式与观察值不污染裸属性缓存");
            Check(owner.GetMp() == 38 && owner.TryRecall(ring) && owner.GetMp() == 33, "上限参与开场并在离场时截断");
            Check(owner.Stats.GetReadOnly("MpMax") == 33, "离场后的只读上限");
            Check(owner.TryDeploy(ring, new BackpackPosition(3, 2)) && owner.GetMp() == 33 && owner.GetCombatMpMax() == 38,
                "再次部署不送 MP");
            var pill = owner.GetField().Single(c => c.IsPill);
            Use(pill, ElementType.Shui);
            Check(owner.GetMp() == 36 && pill.ConsumeStack == 0, "回灵丹实际扣一份");
            var artifact = rival.GetField().Single(c => c.IsFaBao);
            void Lose()
            {
                var ctx = new APIContext { Caster = owner, Scene = scene };
                ctx.Set("Loser", rival);
                scene.TriggerEvent("OnContestOverflow", ctx);
            }
            Lose();
            Check(rival.ShieldValue == 0, "未激活法宝不响应");
            Use(artifact, ElementType.Huo, ElementType.Mu);
            Lose();
            Check(rival.ShieldValue == 4, "激活法宝只结算一次");
        }
        finally { scene.Cleanup(); }
    }

    private static void VerifySpells()
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        a.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "sample"));
        BackpackModelTests.Place(a, "card_basic_po_fu_chen_zhou", 1, 0);
        BackpackModelTests.Place(a, "card_basic_xing_huo_liao_yuan", 2, 0);
        BackpackModelTests.Place(a, "Ling_GeAnGuanHuo", 1, 1);
        BackpackModelTests.Place(a, "card_item_jie_gu_dan", 2, 1);
        BackpackModelTests.Place(a, "card_wound_crush", 3, 1);
        BackpackModelTests.Place(a, "card_wound_huo", 4, 1);
        var scene = new CombatStage();
        try
        {
            Check(scene.Init(172, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)]).Success, "法术样本装配");
            scene.PreStart();
            scene.Start();
            var owner = scene.GetCombatants()[a.Id];
            var rival = scene.GetCombatants()[b.Id];
            StageCard Find(string id) => owner.GetField().Single(c => c.DefineId == id);
            owner.ChangeShield(6);
            Use(Find("card_basic_po_fu_chen_zhou"), ElementType.Huo);
            Check(owner.ShieldValue == 0 && owner.GetAllModifiers().Single(m => m.DefineId == "Attack_Changed_Once").CurrentStack == 6, "按实际扣盾强化");
            owner.Backpack.PlaceMana(new BackpackCell(5, 4), ElementType.Mu);
            Use(Find("card_basic_xing_huo_liao_yuan"), ElementType.Huo, ElementType.Huo);
            Check(rival.GetAllModifiers().Any(m => m.DefineId == "Element_Debuff_Huo") &&
                owner.GetAllModifiers().Any(m => m.DefineId == "Element_Buff_Huo"), "星火燎原触发隔岸观火");
            Use(Find("card_item_jie_gu_dan"), ElementType.Mu);
            owner.DealFieldChange();
            Check(owner.GetField().Single(c => c.IsWound).DefineId == "card_wound_huo", "接骨丹只治疗一格物理伤");
        }
        finally { scene.Cleanup(); }
    }

    private static void VerifyModifiers()
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        var c = BackpackModelTests.CreateNpc();
        foreach (var npc in new[] { a, b, c })
        {
            npc.Stats.SetBase("AffinityHuo", 10);
            npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "sample"));
        }
        var first = BackpackModelTests.Place(a, "card_item_ling_zhu_huo", 1, 0);
        BackpackModelTests.Place(a, "card_item_ling_zhu_huo", 2, 0);
        var extraCard = BackpackModelTests.Place(a, "bp_main_6x5", 3, 0);
        BackpackModelTests.Place(b, "card_item_suo_huo_yin", 1, 0);
        var scene = new CombatStage();
        using var lua = new NLua.Lua();
        try
        {
            Check(scene.Init(170, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB), (c, CombatTeam.TeamA)]).Success, "光环样本装配");
            scene.PreStart();
            var owner = scene.GetCombatants()[a.Id];
            var enemy = scene.GetCombatants()[b.Id];
            var other = scene.GetCombatants()[c.Id];
            enemy.ChangeTarget(owner);
            var source = owner.GetField().Single(card => card.Id == first.Id);
            // 用单独的被动卡验证数值结算和属性读取，保留真实火灵珠与锁印的脚本。
            using var extra = (NLua.LuaTable)lua.DoString("""
                return {
                    ModifyShieldGain = function(self, ctx) ctx:Set("Amount", ctx:GetObject("Amount") + 1) end,
                    OnModifierStatTiPo = function(self, caller)
                        -- 间接读回同一属性时不重复进入本卡，独立查询仍可正常生效。
                        return caller == self.m_Owner and caller:GetTiPo() == 10 and 2 or 0
                    end
                }
                """)[0];
            var probe = owner.GetField().Single(card => card.Id == extraCard.Id);
            probe.env = extra;
            probe.env["m_Owner"] = owner;
            probe.ScanLuaHooks();
            scene.Start();
            Check(owner.GetAffinity().Huo == 13 && owner.GetStat("TiPo") == 12, "同名叠加与动态体魄");
            enemy.ChangeTarget(other);
            Check(owner.GetAffinity().Huo == 16 && other.GetAffinity().Huo == 7, "锁印跟随当前对手");
            owner.AddModifier("All_ShieldGain_Changed_Once", 2);
            owner.ChangeShield(4);
            Check(owner.ShieldValue == 7, "卡和 Buff 各贡献一次");
            owner.ChangeShield(4);
            Check(owner.ShieldValue == 12 && owner.TryRecall(probe), "单次状态已消费，召回修正卡");
            owner.ChangeShield(4);
            Check(owner.ShieldValue == 16 && owner.GetTiPo() == 10, "召回后动作与属性修正都不生效");
            Check(owner.TryRecall(source) && owner.GetAffinity().Huo == 13, "两颗火灵珠只召回一颗");
            Check(owner.TryDeploy(source, new BackpackPosition(2, 1)) && owner.GetAffinity().Huo == 16, "再次部署只恢复一次");
            Check(a.GetAffinity().Huo == 10, "战外属性不受影响");
        }
        finally { scene.Cleanup(); }
    }
}
