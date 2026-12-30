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
        StatAuraTests.Run();
        VerifyModifiers();
        VerifyConditionalAura();
        VerifyOpening();
        VerifySpells();
        VerifyLiHuo();
        VerifyTuDe();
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
        // 凡兽诀在原 44 轮之后单独加入同一张功法表，也要核对其功法定义和脚本。
        Check(ids.Contains("Wu_FanShouJue") && ids.Count == 153 + 1, "已选 153 项和新增的凡兽诀应各有独立 ID");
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
        int before = card.UseCount;
        bool contestUsed = false;
        card.ResolveScanEnd(ref contestUsed);
        Check(card.UseCount == before + 1 && contestUsed == card.StartsContest, card.DefineId + " 发动一次，只在出招时占扫描额度");
    }

    private static void VerifyLiHuo()
    {
        const string prefix = "card_ling_li_huo_";
        var pool = CardDefineMgr.Instance.GetAll().Where(c => c.Tags.Contains("离火")).ToArray();
        Check(pool.Length == 17 && pool.Count(c => c.ID.StartsWith(prefix, StringComparison.Ordinal)) == 14 &&
            pool.All(c => LuaMgr.Instance.HasCardScript(c.ID)), "离火池复用三张已有法术，十七张都有独立脚本入口");

        void Sample((string Id, int X, int Y)[] layout, Action<CombatStage, StageNpc, StageNpc> verify)
        {
            var a = BackpackModelTests.CreateNpc();
            var b = BackpackModelTests.CreateNpc();
            foreach (var npc in new[] { a, b })
                npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "lihuo"));
            foreach (var (id, x, y) in layout)
                BackpackModelTests.Place(a, id.StartsWith("card_", StringComparison.Ordinal) ? id : prefix + id, x, y);
            var scene = new CombatStage();
            try
            {
                Check(scene.Init(1728, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)]).Success, "离火样本装配");
                scene.EnablePresentationRecording(true);
                scene.PreStart();
                scene.Start();
                verify(scene, scene.GetCombatants()[a.Id], scene.GetCombatants()[b.Id]);
            }
            finally { scene.Cleanup(); }
        }

        Sample([("yin_yan", 1, 0), ("card_ling_xuan_shot_huo", 1, 1), ("zhui_yan", 1, 2),
            ("yan_bao", 1, 3), ("liu_huo", 1, 4)], (scene, owner, enemy) =>
        {
            void Shoot(string name, int expected, params ElementType[] payment)
            {
                var spell = owner.GetField().Single(c => c.DisplayName == name);
                Use(spell, payment);
                if (spell.DefineId == prefix + "liu_huo")
                    Check(owner.Backpack.HasteTicks == 20, "流火发动即加速两秒，不等待结算伤害的时步");
                scene.Tick();
                var hit = scene.ReadPresentationEvents().Last(e => e.Damage?.SourceCard?.Id == spell.Id).Damage;
                Check(hit.HpDamage == expected && hit.Element == "Huo", $"{name}射击{expected}点");
            }
            Shoot("追焰术", 3, ElementType.Huo);
            Shoot("引焰术", 3, ElementType.Huo);
            Check(owner.ReadModifierAmount("Huo_Changed_Once") == 1 && owner.ReadModifierAmount("Huo_DamageOut_Changed_Once") == 0,
                "引焰给下一招拼点强化");
            Shoot("火球术", 11, ElementType.Huo, ElementType.Huo);
            enemy.AddModifier("Element_Debuff_Huo", 2);
            Shoot("追焰术", 9, ElementType.Huo);
            Check(enemy.ReadModifierAmount("Element_Debuff_Huo") == 3, "多层灼烧只增幅一次且不扣层");
            Shoot("炎爆术", 6, ElementType.Huo, ElementType.Huo);
            owner.AddModifier("Element_Buff_Huo", 5);
            Shoot("炎爆术", 11, ElementType.Huo, ElementType.Huo);
            Shoot("流火术", 7, ElementType.Huo, ElementType.Huo);
        });

        Sample([("xian_tian_huo_zhong", 1, 0), ("huo_ling_zhi_ti", 3, 0), ("yi_nian_ran_jin", 4, 0),
            ("ci_xiao_bi_zhang", 1, 1), ("rong_jin_hua_huo", 3, 1), ("huo_du_ru_ti", 5, 1)], (scene, owner, enemy) =>
        {
            var burn = owner.GetField().Single(c => c.DefineId == prefix + "yi_nian_ran_jin");
            // 留足金亲和底数，避免属性下限掩盖熔金化火的负值。
            owner.Stats.SetBase("AffinityJin", 40);
            enemy.AddModifier("Element_Debuff_Huo", 2);
            scene.RefreshAuras();
            float FireBonus(StageNpc npc) => npc.GetStat("AffinityHuo") - npc.Owner.Stats.GetReadOnly("AffinityHuo");
            Check(owner.ReadModifierAmount("Element_Buff_Huo") == 5 && FireBonus(owner) == 100 &&
                owner.GetStat("AffinityJin") == 10 && FireBonus(enemy) == 20,
                "开战五层心火，熔金与心火光环叠加，对手只吃灼烧光环");
            int haste = owner.Backpack.HasteTicks;
            Use(burn, ElementType.Huo);
            scene.RefreshAuras();
            Check(owner.Backpack.HasteTicks == haste + 100 && FireBonus(owner) == 50,
                "燃尽五层加速十秒，动态亲和随之回落");
            Use(owner.GetField().Single(c => c.DefineId == prefix + "ci_xiao_bi_zhang"), ElementType.Huo, ElementType.Mu);
            Check(owner.Backpack.HasteTicks == haste + 100 && enemy.Backpack.SlowTicks == 50, "此消彼长仍按累计五层计算");
            Check(burn.TryChargeMana(ElementType.Huo), "燃尽再次蓄灵");
            bool used = false;
            burn.ResolveScanEnd(ref used);
            Check(burn.UseCount == 1 && burn.LitCount == 1, "无心火时保留已充灵元");

            var source = owner.GetField().Single(c => c.DefineId == prefix + "huo_ling_zhi_ti");
            owner.AddModifier("Element_Buff_Huo", 5);
            scene.RefreshAuras();
            var aura = owner.GetAllModifiers().Single(m => m.SourceCard == source);
            owner.ConsumeElementStacks("Element_Buff_Huo", 3, true);
            Check(FireBonus(owner) == 100, "下一次清算前读属性不会触发光环刷新");
            scene.Tick();
            Check(FireBonus(owner) == 70 && owner.GetAllModifiers().Single(m => m.SourceCard == source) == aura,
                "无扫描的 Tick 仍会清算，五层降为两层更新同一枚光环");
            owner.RemoveModifier("Element_Buff_Huo");
            scene.RefreshAuras();
            Check(FireBonus(owner) == 50, "心火清零后只剩熔金化火");
        });

        Sample([("ling_yu", 1, 1), ("hui_yuan", 3, 1),
            ("can_yang", 2, 2), ("liao_yuan", 1, 3)], (scene, owner, enemy) =>
        {
            StageCard Find(string id) => owner.GetField().Single(c => c.DefineId == prefix + id);
            long Damage(ElementType element)
            {
                var hit = new DamageInfo(owner, null, enemy, 5, DamageType.SheJi, element);
                enemy.AddDamage(hit);
                return hit.Damage;
            }
            owner.ReduceMP(14);
            Check(Damage(ElementType.Huo) == 6 && Damage(ElementType.Jin) == 5, "燎原只提高火系伤害");
            Use(Find("ling_yu"), ElementType.Tu);
            Use(Find("can_yang"), ElementType.Mu);
            Check(owner.ShieldValue == 0, "法宝激活不送盾");
            Use(Find("hui_yuan"), ElementType.Shui, ElementType.Jin);
            Check(owner.GetMpMax() - owner.GetMp() == 9 && Damage(ElementType.Huo) == 5 && owner.ShieldValue == 1,
                "回元术接受异色费用，缺蓝回落，灵御按一次法术给盾");
            // 耗尽只能在战斗中生成。只给首行留一个空位，伤势入场后撤掉占位灵元。
            var target = new BackpackCell(1, 0);
            foreach (var cell in owner.Backpack.EmptyCells().Where(c => c != target))
                Check(owner.Backpack.PlaceMana(cell, ElementType.Jin), "预留耗尽的落格");
            var exhaustion = owner.AddWound(StageNpc.ManaExhaustionWoundId);
            owner.DealFieldChange();
            Check(owner.Backpack.GetCardCells(exhaustion.Id).SequenceEqual([target]), "耗尽落在首行");
            owner.Backpack.RemoveMana(int.MaxValue, null, scene.Soul);
            int sp = owner.GetSp();
            owner.Backpack.Charge(9);
            scene.Tick();
            Check(owner.Flags.GetLong(StageNpc.GeneratedManaCountFlag) == 1 && owner.GetSp() == sp &&
                owner.GetField().Any(c => c.DefineId == StageNpc.ManaExhaustionWoundId), "扫描一次耗尽生成一枚，伤势保留占位");
        });
    }

    private static void VerifyTuDe()
    {
        const string prefix = "card_ling_tu_de_";
        const string virtue = "Element_Buff_Tu";
        var pool = CardDefineMgr.Instance.GetAll().Where(c => c.Tags.Contains("土德")).ToArray();
        Check(pool.Length == 21 && pool.All(c => c.GetShape().Count > 0 && LuaMgr.Instance.HasCardScript(c.ID)),
            "土德两轮二十一张卡均有卡形和独立脚本");
        Check(ItemDefineMgr.Instance.Contains(prefix + "cheng_shang_yu"), "承伤玉登记为物品");

        void Sample(string[] ids, Action<StageNpc, StageNpc, StageCard[]> verify)
        {
            var a = BackpackModelTests.CreateNpc();
            var b = BackpackModelTests.CreateNpc();
            foreach (var npc in new[] { a, b })
                npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "tude"));
            for (int i = 0; i < ids.Length; i++)
                BackpackModelTests.Place(a, prefix + ids[i], 1 + i % 2 * 2, i / 2);
            BackpackModelTests.Place(b, "card_tu_strike", 1, 0);
            BackpackModelTests.Place(b, "card_jin_armor", 2, 0);
            var scene = new CombatStage();
            try
            {
                Check(scene.Init(1729, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)]).Success, "土德样本装配");
                scene.PreStart();
                scene.Start();
                var owner = scene.GetCombatants()[a.Id];
                var field = owner.GetField();
                verify(owner, scene.GetCombatants()[b.Id], ids.Select(id => field.Single(c => c.DefineId == prefix + id)).ToArray());
            }
            finally { scene.Cleanup(); }
        }

        Sample(["hou_tu", "cui_ti", "dun_meng", "wu_de", "hou_sheng"], (owner, enemy, cards) =>
        {
            var other = enemy.GetField().Single(c => c.DefineId == "card_tu_strike");
            var guard = enemy.GetField().Single(c => c.DefineId == "card_jin_armor");
            owner.ApplyDamage(new DamageInfo(enemy, null, owner, 4));
            int hp = owner.GetHp(), max = owner.GetHpMax();
            Use(cards[0], ElementType.Tu);
            Use(cards[1], ElementType.Tu);
            owner.ResolveContest(owner.TakePending(), new ContestData { SourceCard = other, ContestType = ContestType.Da, ContestValue = 1 });
            Check(owner.ShieldValue == 2 && owner.ReadModifierAmount(virtue) == 0, "格挡胜差转盾，不触发武德");
            Check(owner.GetHp() == hp + 2 && owner.GetHpMax() == max + 2, "淬体同步增加上限和当前 HP");
            Use(cards[2], ElementType.Tu, ElementType.Tu);
            var strike = owner.TakePending();
            Check(strike.ContestType == ContestType.Da && strike.FinalValue == 2 && owner.ShieldValue == 2, "盾猛不耗盾");
            owner.ChangeShield(-2);
            owner.ResolveContest(strike, new ContestData { SourceCard = guard, ContestType = ContestType.Block, ContestValue = 1 });
            Check(owner.ReadModifierAmount(virtue) == 1, "盾猛已锁定点数，攻击获胜触发武德");
            Use(cards[4], ElementType.Tu);
            Check(owner.ReadModifierAmount(virtue) == 2 && owner.GetHp() == hp + 2 && owner.GetHpMax() == max + 4,
                "厚生增加载德和上限，当前 HP 不变");
        });

        foreach (var order in new[] { new[] { "cheng_shang_yu", "hou_de_zai_wu" }, new[] { "hou_de_zai_wu", "cheng_shang_yu" } })
            Sample(order, (owner, enemy, _) =>
            {
                owner.AddModifier(virtue, 3);
                owner.ChangeShield(10);
                void Hit(int amount) => owner.ApplyDamage(new DamageInfo(enemy, null, owner, amount));
                Hit(3);
                Check(owner.ShieldValue == 10 && owner.ReadModifierAmount(virtue) == 3, "抗性先消掉小伤害，换位也不扣层");
                Hit(10);
                Check(owner.ShieldValue == 7 && owner.ReadModifierAmount(virtue) == 2, "余伤7减半向下取3，在灵盾前扣层");
                Hit(10);
                Check(owner.ShieldValue == 3 && owner.ReadModifierAmount(virtue) == 1, "下一段按剩余两层重新减伤");
            });

        Sample(["wu_xia", "wu_qi_chao_yuan", "xue_rou_wei_cheng", "tiao_he"], (owner, _, cards) =>
        {
            owner.ReduceMP(12);
            int mp = owner.GetMp();
            Use(cards[0], ElementType.Tu);
            Use(cards[1], ElementType.Jin, ElementType.Mu, ElementType.Shui, ElementType.Huo, ElementType.Tu);
            Check(owner.ShieldValue == 5 && owner.GetMp() == mp + 9 && owner.Backpack.HasteTicks == 10,
                "五气朝元付五色，一次回蓝、加速并触发五霞");
            Use(cards[2], ElementType.Tu, ElementType.Tu);
            Check(owner.ShieldValue == 21 && owner.ReadModifierAmount("Element_Debuff_Jin") == 2,
                "血肉为城得15盾及2层出血，五霞同色只加1盾");
            Check(cards[1].TryChargeMana(ElementType.Jin), "金已蓄入五气朝元");
            foreach (var color in new[] { ElementType.Mu, ElementType.Shui, ElementType.Huo, ElementType.Tu })
                owner.GenerateMana(color, 1);
            Use(cards[3], ElementType.Tu);
            Check(owner.GetManaCount(ElementType.Jin) == 1, "调和术只统计游离灵元，唯一缺金时必补金");
        });

        Sample(["ning_yan_shi", "fei_shi_hu_ti", "di_chen_quan"], (owner, enemy, cards) =>
        {
            const string stone = "Element_Debuff_Tu";
            var fist = cards[2];
            Use(cards[0], ElementType.Tu);
            Check(owner.ReadModifierAmount(stone) == 1, "凝岩矢射出后自身石化");
            owner.RemoveModifier(stone);
            owner.AddModifier(stone, 3);
            owner.RemoveModifier(stone);
            owner.AddModifier(virtue, 1);
            owner.RemoveModifier(virtue);
            enemy.AddModifier(stone, 1);
            enemy.RemoveModifier(stone);
            Use(cards[1], ElementType.Tu);
            Check(owner.ShieldValue == 4 && fist.GetStat("ContestValueAdd") == 4,
                "飞石护体给盾，另一张牌的发动不清掉涤尘拳的1+3点修正。增益、敌方减益均不计");
            Use(fist, ElementType.Tu);
            var strike = owner.TakePending();
            Check(strike.FinalValue == 6 && fist.GetStat("ContestValueAdd") == 0, "先锁定拼点再移除整份加成");
            owner.Straight(strike);
            Check(strike.Context.GetValue("DamageCount", 1) == 2, "涤尘拳直击仍连击两段");
            Use(fist, ElementType.Tu);
            Check(owner.TakePending().FinalValue == 2, "未再减少减益，下次打击回到基础值");
        });

        Sample(["fu_yue", "cui_ti"], (owner, _, cards) =>
        {
            Use(cards[0], ElementType.Tu, ElementType.Tu);
            var first = owner.TakePending();
            Check(first.FinalValue == 14, "覆岳本次攻击不受自身代价影响");
            owner.Straight(first);
            Use(cards[1], ElementType.Tu);
            var guard = owner.TakePending();
            Check(guard.FinalValue == 3, "格挡不消耗单次攻击弱化");
            owner.Straight(guard);
            Use(cards[0], ElementType.Tu, ElementType.Tu);
            Check(owner.TakePending().FinalValue == 9, "覆岳收招只弱化下一次攻击");
        });

        Sample(["zhen_yuan_yin", "di_mai_ling_shu"], (owner, _, cards) =>
        {
            Use(cards[0], ElementType.Tu);
            Use(cards[1], ElementType.Tu);
            owner.ReduceMP(owner.GetMp() - 14);
            owner.Scene.RefreshAuras();
            var seal = owner.GetAllModifiers().Single(mod => mod.SourceCard == cards[0]);
            Check(seal.HasHook("ModifyContest") && seal.StatModifiers.Single() is { StatId: "ManaDrawCost", Value: -1 },
                "镇元印在半蓝以下同挂强化和减抽");
            Check(owner.SlideStageCard(cards[1], StageCardSlideType.Right) && owner.GetMp() == 15,
                "地脉灵枢自身滑移多格只回复1点MP");
            owner.Scene.RefreshAuras();
            Check(owner.GetAllModifiers().All(mod => mod.SourceCard != cards[0]), "回到半蓝撤销整枚镇元印");
        });

        foreach (var (id, other) in new[] { ("ji_tu_zhi_jing", 10), ("wu_tu_zhi_jing", -10) })
            Sample([id], (owner, _, cards) =>
            {
                Check(owner.GetAllModifiers().Count(m => m.SourceCard == cards[0]) == 1, id + " 所有属性共用一枚光环");
                foreach (var stat in new[] { "AffinityJin", "AffinityMu", "AffinityShui", "AffinityHuo", "AffinityTu" })
                {
                    owner.Stats.SetBase(stat, 20);
                    int expected = 20 + (stat == "AffinityTu" ? 40 : other);
                    Check(owner.GetStat(stat) == expected && owner.Stats.Get(stat) == expected, id + stat);
                }
            });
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
            Check(owner.Stats.GetReadOnly("MpMax") == 38 && owner.Stats.Get("MpMax") == 38 &&
                owner.GetMpMax() == 38 && a.Stats.GetReadOnly("MpMax") == 30, "局内读取均包含光环，世界角色上限不变");
            Check(owner.GetMp() == 38 && owner.TryRecall(ring) && owner.GetMp() == 33, "上限参与开场并在离场时截断");
            Check(owner.Stats.GetReadOnly("MpMax") == 33 && owner.Stats.Get("MpMax") == 33, "离场后只保留感气环");
            Check(owner.TryDeploy(ring, new BackpackPosition(3, 2)) && owner.GetMp() == 33 && owner.GetCombatMpMax() == 38,
                "再次部署不送 MP");
            var pill = owner.GetField().Single(c => c.IsPill);
            Use(pill, ElementType.Shui);
            Check(owner.GetMp() == 36 && pill.ConsumeStack == 0, "回灵丹实际扣一份");
            var artifact = rival.GetField().Single(c => c.IsFaBao);
            void Lose()
            {
                var ctx = new APIContext { Caster = owner, Scene = scene };
                ctx.Set("ContestDataA", new ContestData { SourceCard = ring });
                ctx.Set("ContestDataB", new ContestData { SourceCard = artifact });
                ctx.Set("Winner", owner);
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

    private static void VerifyConditionalAura()
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        a.Stats.AddModifier("ManaDrawCost", StatModifier.Percent(1, "灵修"));
        BackpackModelTests.Place(a, "card_fabao_hou_dun", 1, 0);
        BackpackModelTests.Place(a, "card_item_chu_ling_jie", 4, 1);
        var scene = new CombatStage();
        using var lua = new NLua.Lua();
        lua["API"] = APIMgr.Instance;
        var scripts = Path.Combine(Path.GetDirectoryName(CardDefineMgr.Instance.DataDir)!, "LuaScripts");
        lua.DoString(File.ReadAllText(Path.Combine(scripts, "StageCard_Condition.lua")));
        lua.DoString(File.ReadAllText(Path.Combine(scripts, "StageCard_Action.lua")));
        // 借用局内法宝的形状与费用，验收牌效不写入正式卡池。
        using var script = (NLua.LuaTable)lua.DoString("""
            return {
                CheckAura = function(self, ctx)
                    return CheckResourceBelowHalf(ctx, self.m_Owner, "Self", "MP")
                end,
                BuildAura = function(self, ctx)
                    local modifier = CreateAuraModifier(ctx)
                    AddModifierStat(ctx, modifier, "ManaDrawCost", -1, "Flat")
                    AddModifierEffect(ctx, modifier, "Tu_Changed", 1)
                    ApplyAuraModifier(ctx, "Self", modifier)
                end,
                OnBaseManaDraw = function(self, ctx)
                    self.m_Owner:RecoverMP(5)
                end
            }
            """)[0];
        try
        {
            Check(scene.Init(1730, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)]).Success, "镇元印样本装配");
            scene.EnablePresentationRecording(true);
            scene.PreStart();
            var owner = scene.GetCombatants()[a.Id];
            var seal = owner.GetField().Single(c => c.IsFaBao);
            var ring = owner.GetField().Single(c => c.DefineId == "card_item_chu_ling_jie");
            seal.DisplayName = "镇元印";
            seal.env = script;
            script["m_Self"] = seal;
            script["m_Owner"] = owner;
            seal.ScanLuaHooks();
            scene.Start();

            StageNpcModifier Aura() => owner.GetAllModifiers().SingleOrDefault(m => m.SourceCard == seal);
            int Attack(ElementType element)
            {
                var hit = new ContestData { SourceCard = seal, ContestType = ContestType.Da, Element = element, ContestValue = 6 };
                var ctx = new APIContext { Caster = owner, Scene = scene, SourceCard = seal };
                ctx.Set("ContestData", hit);
                owner.ModifyHook("Contest", ctx);
                return hit.FinalValue;
            }

            Check(owner.TryRecall(ring) && owner.GetMpMax() == 30, "撤下储灵戒");
            owner.ReduceMP(owner.GetMp() - 14);
            scene.RefreshAuras();
            Check(Aura() == null && owner.GetStat("ManaDrawCost") == 6, "低蓝但未激活法宝");
            Use(seal, ElementType.Huo, ElementType.Mu);
            scene.RefreshAuras();
            var aura = Aura();
            Check(aura?.DisplayName == "镇元印" && aura.HasHook("ModifyContest") &&
                aura.StatModifiers.Single() is { StatId: "ManaDrawCost", Type: ModifierType.Flat, Value: -1 } &&
                owner.ReadModifierAmount("Tu_Changed") == 0 &&
                owner.GetStat("ManaDrawCost") == 4 && Attack(ElementType.Tu) == 7 && Attack(ElementType.Tu) == 7 &&
                Attack(ElementType.Huo) == 6, "镇元印只有一枚，同时提供基础减一与持续土系强化");
            owner.RemoveModifier(aura.DefineId);
            Check(Aura() == aura, "普通状态移除不剥离正在维持的光环");
            for (int i = 0; i < 2; i++)
            {
                Use(seal, ElementType.Huo, ElementType.Mu);
                scene.RefreshAuras();
                Check(Aura() == aura && owner.GetStat("ManaDrawCost") == 4, "法宝连续续期保留原实例");
            }
            owner.RecoverMP(1);
            scene.RefreshAuras();
            Check(owner.GetMp() == 15 && Aura() == null && owner.GetStat("ManaDrawCost") == 6 &&
                Attack(ElementType.Tu) == 6, "恰好半蓝时整枚消失");
            var changes = scene.ReadPresentationEvents().SelectMany(e => e.Changes).OfType<StageBuffChange>()
                .Where(change => (change.Before ?? change.After).ObservationId == aura.ObservationId).ToArray();
            Check(changes.Length == 2 && changes[0].Before == null && changes[0].After.SourceCardId == seal.Id &&
                changes[0].After.SourceCardDefineId == seal.DefineId && changes[0].After.Aura is
                {
                    RequiresActivation: true, BelowHalf: { Domain: "Self", Resource: "MP" },
                    Effects: [{ BuffId: "Tu_Changed", Name: "土系强化", Amount: 1 }],
                    Stats: [{ StatId: "ManaDrawCost", Type: ModifierType.Flat, Value: -1 }]
                } && changes[1].Before == changes[0].After && changes[1].After == null,
                "回放只记录整枚镇元印的出现和撤销，连续续期不重复登记");
            owner.RecoverMP(1);
            Check(owner.TryDeploy(ring, new BackpackPosition(5, 2)) && owner.GetMp() == 16 && owner.GetMpMax() == 35 &&
                Aura() is { } restarted && restarted != aura && restarted.HasHook("ModifyContest") &&
                Attack(ElementType.Tu) == 7, "仅提升上限也能跨过半蓝线，重新挂载时绑定新的拼点钩子");
            Check(owner.TryRecall(ring) && Aura() == null, "上限恢复后再次关闭");

            owner.ReduceMP(4);
            scene.RefreshAuras();
            Check(owner.GetMp() == 12 && Aura() != null, "补灵前镇元印生效");
            int count = owner.Backpack.Mana.Count;
            owner.DoManaDraw();
            Check(owner.Backpack.Mana.Count == count + 6 && owner.GetMp() == 11 && Aura() == null,
                "回复到 17 后本次抽六枚，实付跨过半蓝线不重算计划");
            scene.RefreshAuras();
            owner.AddModifier("Tu_Changed", 3);
            Check(Aura() != null && Attack(ElementType.Tu) == 10, "普通强化与来源强化并存");
            bool used = false;
            seal.ResolveScanEnd(ref used);
            scene.RefreshAuras();
            Check(Aura() == null && Attack(ElementType.Tu) == 9 && owner.GetStat("ManaDrawCost") == 6,
                "未付维持费后仅移除法宝自身的两项贡献");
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
            scene.RefreshAuras();
            Check(owner.GetAffinity().Huo == 16 && other.GetAffinity().Huo == 7, "锁印跟随当前对手");
            owner.AddModifier("All_ShieldGain_Changed_Once", 2);
            owner.ChangeShield(4);
            Check(owner.ShieldValue == 7, "卡和 Buff 各贡献一次");
            owner.ChangeShield(4);
            Check(owner.ShieldValue == 12 && owner.TryRecall(probe), "单次状态已消费，召回修正卡");
            owner.ChangeShield(4);
            Check(owner.ShieldValue == 16 && owner.GetTiPo() == 10, "召回后动作与属性修正都不生效");
            owner.AddModifier("Affinity_Huo_Up", 2);
            Check(owner.GetAffinity().Huo == 18 && owner.GetAllModifiers().Count(m => m.SourceCard != null) == 2,
                "两颗火灵珠分别持有实例，另有独立亲和状态");
            Check(owner.TryRecall(source) && owner.GetAffinity().Huo == 15 &&
                owner.GetAllModifiers().All(m => m.SourceCard != source), "只撤被召回的灵珠");
            Check(owner.TryDeploy(source, new BackpackPosition(2, 1)) && owner.GetAffinity().Huo == 18, "再次部署只恢复一次");
            owner.RemoveModifier("Affinity_Huo_Up");
            Check(owner.GetAffinity().Huo == 16, "清除普通状态保留两颗灵珠");
            enemy.Stats.AddModifier("SpMax", StatModifier.Override(0, "锁印来源败退"));
            Check(enemy.CheckDefeated(), "锁印持有者超出体量上限");
            scene.RefreshAuras();
            Check(other.GetAffinity().Huo == 10 && owner.GetAffinity().Huo == 16, "败退只撤销锁印来源");
            Check(a.GetAffinity().Huo == 10, "战外属性不受影响");
        }
        finally { scene.Cleanup(); }
    }
}
