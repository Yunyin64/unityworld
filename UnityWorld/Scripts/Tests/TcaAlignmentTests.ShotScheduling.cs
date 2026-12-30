using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests;

public static partial class TcaAlignmentTests
{
    private static void VerifyShotScheduling(Lua lua)
    {
        CheckDoubleHit(lua, null, 7, 5);
        CheckDoubleHit(lua, ContestType.Block, 1, 0);
        CheckDoubleHit(lua, ContestType.Dodge, 5, 5);
        CheckMixedBatches(lua, cancel: false);
        CheckMixedBatches(lua, cancel: true);
        CheckLastRingShot();
        foreach (var type in new[] { ContestType.Parry, ContestType.Block, ContestType.Dodge })
        foreach (int value in new[] { 3, 5, 7 })
        {
            int expected = value >= 5 ? 0 : type == ContestType.Dodge ? 5 : 2;
            CheckShotExchange(lua, type, value, expected);
        }
        CheckShotExchange(lua, ContestType.Parry, 7, 0, deflection: 3);
        CheckShotExchange(lua, ContestType.Parry, 7, 5, deflection: 3, cancel: true);
        CheckShotExchange(lua, ContestType.Block, 3, 1, shield: 1);
        CheckShotExchange(lua, ContestType.Block, 7, 0, shield: 1);
        CheckShotExchange(lua, ContestType.Zhan, 7, 5);
        CheckShotExchange(lua, ContestType.SheJi, 5, 5);
        CheckShotExchange(lua, ContestType.Block, 7, 5, shotFirst: true);
        CheckShotExchange(lua, ContestType.Parry, 7, 0, recording: false);

        // 斩已待发。格先扫到时可以接箭，箭先扫到时只能由随后入槽的格接斩。
        // 另验上一批取消斩与格的配对，仍在队首的格应当能接下一批的箭。
        foreach (var (guardFirst, cancelMelee) in new[] { (false, false), (true, false), (true, true) })
        {
            var (first, second) = CreateScanPair();
            var (source, target) = guardFirst ? (second, first) : (first, second);
            var attack = BackpackModelTests.Place(source, "bp_attack", 1, 0);
            var arrow = BackpackModelTests.Place(source, "card_huo_shot", 1, 1);
            var guard = BackpackModelTests.Place(target, "bp_guard", 1, cancelMelee ? 0 : 1);
            var scene = StartContestScene(source, target);
            var shooter = scene.GetCombatants()[source.Id];
            var defender = scene.GetCombatants()[target.Id];
            var block = ConfigureContest(lua, defender, guard, ContestType.Parry, 7);
            int hp = defender.GetHp();
            string contested = null;
            var pre = new DelegateEventListener((_, _, payload) =>
            {
                var ctx = (APIContext)payload;
                if (cancelMelee && (ctx.GetStringValue("ContestTypeA") == "Zhan" ||
                    ctx.GetStringValue("ContestTypeB") == "Zhan")) ctx.CancelContest();
            });
            var result = new DelegateEventListener((_, _, payload) =>
                contested = ((APIContext)payload).GetStringValue("LoserTypeName"));
            EventMgr.Instance.RegisterEvent("shot-priority", "OnPreContest", ScopeKey.Global, pre);
            EventMgr.Instance.RegisterEvent("shot-priority", "OnContestOverflow", ScopeKey.Global, result);
            try
            {
                var slash = LightContest(shooter, attack);
                LightContest(shooter, arrow);
                LightContest(defender, guard);
                ScanContestRows(scene, shooter, defender);
                Check(shooter.PendingSlot?.SourceCard == slash && defender.PendingSlot?.SourceCard == (cancelMelee ? block : null),
                    "首批斩待发，取消过配对的格也留在队首");
                ScanContestRows(scene, shooter, defender);
                int bonus = defender.GetAllModifiers().Single(m => m.DefineId == "Attack_Changed_Once").CurrentStack;
                Check(block.ApplyCount == 1 && defender.GetHp() == hp - (guardFirst ? 0 : 5) &&
                    bonus == (guardFirst ? 2 : 1) && contested == (guardFirst ? "SheJi" : "Zhan") &&
                    shooter.PendingSlot?.SourceCard == (guardFirst ? slash : null),
                    "先格后箭时格接箭、旧斩保留，先箭后格时箭直击、格接旧斩");
                var facts = scene.ReadPresentationEvents();
                Check(facts.Count(f => f.Contest != null) == 1 &&
                    facts.All(f => f.Pending == null || f.Card.Id != arrow.Id),
                    "正式拼点记录只包含获准配对，射手从不伪造箭的入槽");
            }
            finally
            {
                EventMgr.Instance.RemoveEvent("OnPreContest", ScopeKey.Global, pre);
                EventMgr.Instance.RemoveEvent("OnContestOverflow", ScopeKey.Global, result);
                scene.Cleanup();
            }
        }
        CheckFollowupStraight(lua, guardOnLastRow: false);
        CheckFollowupStraight(lua, guardOnLastRow: true);
        CheckDefensiveFollowup(lua, enemyShot: false);
        CheckDefensiveFollowup(lua, enemyShot: true);
        CheckFollowupStraight(lua, guardOnLastRow: false, followupRow: 2);
        foreach (bool reverseSides in new[] { false, true })
        {
            CheckShotAndShield(reverseSides, shieldRow: 0);
            CheckShotAndShield(reverseSides, shieldRow: 1);
        }
        CheckAttemptRechecksTarget();
        CheckFollowupCancellation(lua);
        CheckTwoArrowsOneGuard(lua);
        CheckBowShots();
        CheckWeakShotTiming(lua, early: true);
        CheckWeakShotTiming(lua, early: false);
        CheckShotValueBuffs();
        Console.WriteLine("SHOT_CONTEST_SCHEDULING_OK");
    }

    // 同批按实例号升序扫描，与建角、分队、Charge 的调用顺序无关。
    private static (Npc First, Npc Second) CreateScanPair()
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        return a.Id < b.Id ? (a, b) : (b, a);
    }

    private static void CheckDoubleHit(Lua lua, ContestType? defense, int first, int second)
    {
        var (target, source) = CreateScanPair();
        var arrow = BackpackModelTests.Place(source, "card_huo_shot", 1, 0);
        var guard = BackpackModelTests.Place(target, "bp_guard", 1, 0);
        var scene = StartContestScene(source, target);
        var shooter = scene.GetCombatants()[source.Id];
        var defender = scene.GetCombatants()[target.Id];
        var shot = LightContest(shooter, arrow);
        shot.AddKeyword("LianJi");
        if (defense.HasValue)
        {
            ConfigureContest(lua, defender, guard, defense.Value, 4);
            LightContest(defender, guard);
        }
        else shooter.AddModifier("Huo_DamageOut_Changed_Once", 2);
        int damageEvents = 0;
        var listener = new DelegateEventListener((_, _, payload) =>
        {
            if (((APIContext)payload).Caster != defender) return;
            damageEvents++;
            if (defense == ContestType.Block) defender.ChangeShield(2);
        });
        EventMgr.Instance.RegisterEvent("double-hit", "OnDamage", ScopeKey.Global, listener);
        try
        {
            ScanContestRows(scene, shooter, defender);
            var hits = scene.ReadPresentationEvents().Where(e => e.Damage?.SourceCard?.Id == shot.Id)
                .Select(e => e.Damage!.HpDamage).ToArray();
            Check(hits.Length == 2 && hits[0] == first && hits[1] == second &&
                shot.UseCount == 1 && shot.ApplyCount == 1 && shot.LitCount == 0,
                $"连击只用卡一次，双方基础伤害修正后分两段入伤 {defense} {first}+{second}");
            Check(defense == ContestType.Block ? damageEvents == 1 && defender.ShieldValue == 1 : damageEvents == 2,
                "第一段受伤后的新灵盾能挡第二段，完全吸收不再触发受伤");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnDamage", ScopeKey.Global, listener);
            scene.Cleanup();
        }
    }

    // 40 Tick 是扩圈方末批，也是逐列方第 4 列。先处理旧斩与格，再交接新刺。
    private static void CheckMixedBatches(Lua lua, bool cancel)
    {
        var a = BackpackModelTests.CreateNpc(5, 5, mode: BackpackScanMode.Outward, mainCell: new(2, 2));
        var b = BackpackModelTests.CreateNpc(5, 5, mode: BackpackScanMode.LeftToRight, mainCell: new(2, 2));
        var slash = BackpackModelTests.Place(a, "bp_attack", 0, 1);
        var stab = BackpackModelTests.Place(a, "bp_attack", 0, 0);
        var guard = BackpackModelTests.Place(b, "bp_guard", 3, 0);
        var scene = StartContestScene(a, b);
        var attacker = scene.GetCombatants()[a.Id];
        var defender = scene.GetCombatants()[b.Id];
        int attempts = 0;
        var before = new DelegateEventListener((_, _, payload) =>
        {
            attempts++;
            if (cancel) ((APIContext)payload).CancelContest();
        });
        EventMgr.Instance.RegisterEvent("mixed-batches", "OnPreContest", ScopeKey.Global, before);
        try
        {
            var old = LightContest(attacker, slash);
            ConfigureContest(lua, attacker, stab, ContestType.Ci, 4);
            var next = LightContest(attacker, stab);
            ConfigureContest(lua, defender, guard, ContestType.Parry, 5);
            var block = LightContest(defender, guard);
            int hp = defender.GetHp();
            while (scene.CurrentTick < 39) scene.Tick();
            Check(attacker.PendingSlot?.SourceCard == old && defender.PendingSlot == null && next.UseCount == 0,
                "二圈旧斩等待，三圈刺与第四列格还未发动");
            scene.Tick();
            var hits = scene.ReadPresentationEvents().Where(e => e.Damage != null).ToArray();
            Check(attempts == 1 && hits.Length == 2 && hits.All(h => h.Tick == 40) &&
                hits[0].Damage!.SourceCard.Id == old.Id && hits[0].ContestId.HasValue == !cancel &&
                hits[1].Damage!.SourceCard.Id == next.Id && !hits[1].ContestId.HasValue &&
                old.ApplyCount == 1 && next.ApplyCount == 1 && defender.GetHp() == hp - (cancel ? 10 : 5),
                "配对只尝试一次，旧斩先结，新刺入槽后仅强制一次");
            Check(attacker.Backpack.Round == 2 && defender.Backpack.Round == 1 &&
                (defender.PendingSlot?.SourceCard == block) == cancel && block.ApplyCount == (cancel ? 0 : 1),
                "取消配对时防招留到所属方轮末");
            while (scene.CurrentTick < 50) scene.Tick();
            Check(defender.Backpack.Round == 2 && block.ApplyCount == 1 && defender.PendingSlot == null &&
                old.UseCount == 1 && next.UseCount == 1 && block.UseCount == 1 && attempts == 1,
                "第 50 Tick 只收尾逐列方，不重复支付或配对");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnPreContest", ScopeKey.Global, before);
            scene.Cleanup();
        }
    }

    private static void CheckLastRingShot()
    {
        var a = BackpackModelTests.CreateNpc(5, 5, mode: BackpackScanMode.Outward, mainCell: new(2, 2));
        var b = BackpackModelTests.CreateNpc(5, 5, mode: BackpackScanMode.LeftToRight, mainCell: new(2, 2));
        var arrow = BackpackModelTests.Place(a, "card_huo_shot", 0, 0);
        var guard = BackpackModelTests.Place(b, "bp_guard", 0, 1);
        var scene = StartContestScene(a, b);
        try
        {
            var shooter = scene.GetCombatants()[a.Id];
            var defender = scene.GetCombatants()[b.Id];
            var shot = LightContest(shooter, arrow);
            var block = LightContest(defender, guard);
            int hp = defender.GetHp();
            // 首次双方各扫一批，接着只有射手到期，留在槽中的防招仍能接箭。
            shooter.Backpack.Charge(39);
            defender.Backpack.Charge(9);
            scene.Tick();
            var events = scene.ReadPresentationEvents();
            Check(shooter.Backpack.Round == 2 && defender.Backpack.BatchIndex == 1 &&
                defender.GetHp() == hp - 1 && shot.UseCount == 1 && shot.ApplyCount == 1 && block.ApplyCount == 1 &&
                events.Count(e => e.Contest != null) == 1 && events.Count(e => e.Damage != null) == 1 &&
                !events.Any(e => e.Pending != null && e.Card.Id == shot.Id), "仅射手到期，末圈射击与已挂防招各结一次，射击不入槽");
        }
        finally { scene.Cleanup(); }
    }

    private static void CheckShotExchange(Lua lua, ContestType type, int value, int hpDamage,
        int deflection = 0, bool cancel = false, int shield = 0, bool shotFirst = false, bool recording = true)
    {
        var (first, second) = CreateScanPair();
        var (source, target) = shotFirst ? (first, second) : (second, first);
        var arrow = BackpackModelTests.Place(source, "card_huo_shot", 1, 0);
        var response = BackpackModelTests.Place(target, "bp_guard", 1, 0);
        var scene = StartContestScene(first, second, recording);
        var shooter = scene.GetCombatants()[source.Id];
        var defender = scene.GetCombatants()[target.Id];
        var responseCard = ConfigureContest(lua, defender, response, type, value);
        var shotCard = LightContest(shooter, arrow);
        LightContest(defender, response);
        if (deflection > 0) defender.AddModifier("Deflection", deflection);
        if (shield > 0) defender.ChangeShield(shield);
        bool candidate = !shotFirst && type is ContestType.Parry or ContestType.Block or ContestType.Dodge;
        bool paired = candidate && !cancel;
        bool intercepted = paired && value >= 5;
        if (intercepted) shooter.AddModifier("SheJi_DamageOut_Changed_Once", 3);
        int hp = defender.GetHp();
        int attempts = 0;
        int formal = 0;
        int attacks = 0;
        int defends = 0;
        var before = new DelegateEventListener((_, _, payload) =>
        {
            var context = (APIContext)payload;
            attempts++;
            Check(context.Get<StageCard>("ContestCardA") == shotCard ||
                context.Get<StageCard>("ContestCardB") == shotCard, "公开候选携带实际来源实例");
            if (cancel) context.CancelContest();
        });
        var after = new DelegateEventListener((_, _, payload) =>
        {
            formal++;
            var context = (APIContext)payload;
            if (deflection > 0) Check(context.GetValue("Overflow", -1) == 5, "卸力后胜差为 5");
        });
        var attack = new DelegateEventListener((_, _, payload) =>
        {
            if (((APIContext)payload).SourceCard == shotCard) attacks++;
        });
        var defend = new DelegateEventListener((_, _, _) => defends++);
        int straights = 0;
        var straight = new DelegateEventListener((_, _, payload) =>
        {
            if (((APIContext)payload).SourceCard == shotCard) straights++;
        });
        var listeners = new[] { ("OnPreContest", before), ("OnContestOverflow", after),
            ("OnAttack", attack), ("OnDefend", defend), ("OnStraight", straight) };
        foreach (var (name, listener) in listeners) EventMgr.Instance.RegisterEvent("shot-matrix", name, ScopeKey.Global, listener);
        try
        {
            ScanContestRows(scene, shooter, defender);
            bool draw = paired && value == 5;
            Check(straights == (paired ? 0 : 1), "只有未正式配对的射击触发一次直击");
            Check(attempts == (candidate ? 1 : 0) && formal == (paired ? 1 : 0) && attacks == (draw ? 0 : 1) &&
                defends == (paired && !draw ? 1 : 0), $"只对开火时的防招尝试配对，核对攻防广播 {type}/{value}/{cancel}/{shotFirst}");
            Check(defender.GetHp() == hp - hpDamage && shotCard.UseCount == 1 && shotCard.ApplyCount == 1,
                $"射击伤害与单次生效 {type}/{value}/{cancel}");
            bool stays = !paired && type != ContestType.SheJi;
            Check(defender.PendingSlot?.SourceCard == (stays ? responseCard : null) &&
                responseCard.ApplyCount == (stays ? 0 : 1) && shooter.PendingSlot == null,
                "取消配对、晚到的防招和已有攻击留在原处，互射不入槽");
            if (type == ContestType.Parry && value > 5 && paired)
                Check(defender.GetAllModifiers().Single(m => m.DefineId == "Attack_Changed_Once").CurrentStack ==
                    value - (5 - deflection), "格复用胜差强化");
            if (type == ContestType.Dodge && value > 5 && paired)
                Check(defender.Backpack.ScanProgress == 2, "闪胜出给予 2 基准 Tick");
            if (deflection > 0)
                Check(defender.GetAllModifiers().Any(m => m.DefineId == "Deflection") == cancel, "卸力仅由获准的正式拼点消费");
            if (shield > 0)
                Check(defender.ShieldValue == (intercepted ? shield : 0), "防招的漏伤再扣灵盾");
            if (intercepted)
                Check(shooter.GetAllModifiers().Any(m => m.DefineId == "SheJi_DamageOut_Changed_Once"),
                    "完全接住的箭保留伤害侧单次状态");
            if (type == ContestType.SheJi)
                Check(shooter.GetHp() == shooter.GetCombatHpMax() - value, "同批互射分别命中");
        }
        finally
        {
            foreach (var (name, listener) in listeners) EventMgr.Instance.RemoveEvent(name, ScopeKey.Global, listener);
            scene.Cleanup();
        }
    }

    private static void CheckFollowupStraight(Lua lua, bool guardOnLastRow, int followupRow = 4)
    {
        var first = BackpackModelTests.CreateNpc();
        var second = BackpackModelTests.CreateNpc();
        var opening = BackpackModelTests.Place(first, "bp_attack", 1, 0);
        var followup = BackpackModelTests.Place(first, "bp_attack", 1, followupRow);
        var guard = guardOnLastRow ? BackpackModelTests.Place(second, "bp_guard", 1, 4) : null;
        var scene = StartContestScene(first, second);
        try
        {
            var attacker = scene.GetCombatants()[first.Id];
            var defender = scene.GetCombatants()[second.Id];
            var oldCard = LightContest(attacker, opening);
            var nextCard = ConfigureContest(lua, attacker, followup, ContestType.Ci, 4);
            LightContest(attacker, followup);
            if (guard != null)
            {
                ConfigureContest(lua, defender, guard, ContestType.Parry, 5);
                LightContest(defender, guard);
            }
            int hp = defender.GetHp();
            for (int row = 0; row < 5; row++) ScanContestRows(scene, attacker, defender);
            var damage = scene.ReadPresentationEvents().Where(f => f.Damage != null).Select(f => (f.Tick, f.ContestId, Hit: f.Damage!)).ToArray();
            Check(defender.GetHp() == hp - (guardOnLastRow ? 5 : 10) && attacker.PendingSlot == null &&
                oldCard.UseCount == 1 && oldCard.ApplyCount == 1 && nextCard.UseCount == 1 && nextCard.ApplyCount == 1 &&
                damage.Length == 2 && damage[0].Hit.SourceCard.Id == oldCard.Id &&
                damage[1].Hit.SourceCard.Id == nextCard.Id && damage[0].ContestId.HasValue == guardOnLastRow &&
                !damage[1].ContestId.HasValue && damage[0].Tick == followupRow + 1 && damage[1].Tick == 5,
                "压线接招或催出，随后轮末直击，保留伤害时点和来源");
            Console.WriteLine($"STRAIGHT_ROW_TRACE seed=7453 guard={guardOnLastRow} followupRow={followupRow + 1} old={damage[0].Hit.HpDamage} next={damage[1].Hit.HpDamage}");
        }
        finally { scene.Cleanup(); }
    }

    private static void CheckDefensiveFollowup(Lua lua, bool enemyShot)
    {
        // 先把新格排在旧斩后面，敌箭不得越过队首找到这张格。
        var (first, second) = CreateScanPair();
        var attack = BackpackModelTests.Place(first, "bp_attack", 1, 0);
        var guard = BackpackModelTests.Place(first, "bp_guard", 1, 1);
        var enemy = BackpackModelTests.Place(second, enemyShot ? "card_huo_shot" : "bp_guard", 1, 1);
        var scene = StartContestScene(first, second);
        try
        {
            var attacker = scene.GetCombatants()[first.Id];
            var defender = scene.GetCombatants()[second.Id];
            var oldCard = LightContest(attacker, attack);
            var nextCard = ConfigureContest(lua, attacker, guard, ContestType.Parry, 7);
            if (!enemyShot) ConfigureContest(lua, defender, enemy, ContestType.Block, 5);
            LightContest(attacker, guard);
            var enemyCard = LightContest(defender, enemy);
            ScanContestRows(scene, attacker, defender);
            ScanContestRows(scene, attacker, defender);

            var facts = scene.ReadPresentationEvents();
            var hits = facts.Where(f => f.Damage is { HpDamage: > 0 }).Select(f => f.Damage!).ToArray();
            if (enemyShot)
            {
                Check(facts.All(f => f.Contest == null) && defender.PendingSlot == null && hits.Length == 2 &&
                    hits.Any(hit => hit.SourceCard.Id == enemyCard.Id && hit.HpDamage == 5) &&
                    hits.Any(hit => hit.SourceCard.Id == oldCard.Id && hit.HpDamage == 6),
                    "敌箭遇到旧斩时各自造成伤害，射手无待发，新格留给后续行");
            }
            else
            {
                var pair = facts.Single(f => f.Contest != null).Contest!;
                Check(new[] { pair.Left.Card.Id, pair.Right.Card.Id }.ToHashSet().SetEquals([oldCard.Id, enemyCard.Id])
                    && hits.Length == 1 && hits[0].HpDamage == 1 && hits[0].SourceCard.Id == oldCard.Id,
                    "防御后招仍让敌方压线防御先接旧斩，只造成 1 点");
            }
            Check(attacker.PendingSlot?.SourceCard == nextCard && nextCard.UseCount == 1 && nextCard.ApplyCount == 0,
                "自己的新格最后入槽，只结算一次发动费用");
        }
        finally { scene.Cleanup(); }
    }

    private static void CheckShotAndShield(bool reverseSides, int shieldRow)
    {
        var first = BackpackModelTests.CreateNpc();
        var second = BackpackModelTests.CreateNpc();
        var source = reverseSides ? second : first;
        var target = reverseSides ? first : second;
        var arrow = BackpackModelTests.Place(source, "card_huo_shot", 1, 0);
        var waterShield = BackpackModelTests.Place(target, "card_shui_shield", 1, shieldRow);
        waterShield.BaseData.Tags.Add("攻击");
        var stab = shieldRow == 0 ? BackpackModelTests.Place(source, "card_mu_stab", 1, 1) : null;
        var scene = StartContestScene(first, second);
        try
        {
            var shooter = scene.GetCombatants()[source.Id];
            var defender = scene.GetCombatants()[target.Id];
            LightContest(shooter, arrow);
            LightContest(defender, waterShield);
            int hp = defender.GetHp();
            ScanContestRows(scene, shooter, defender);
            if (shieldRow == 1) ScanContestRows(scene, shooter, defender);
            var hit = scene.ReadPresentationEvents().Single(f => f.Damage?.DamageType == "SheJi").Damage!;
            Check(hit.HpDamage == (shieldRow == 0 ? 0 : 5) &&
                hit.ShieldAbsorbed == (shieldRow == 0 ? 5 : 0) &&
                defender.GetHp() == hp - hit.HpDamage && defender.ShieldValue == (shieldRow == 0 ? 1 : 6),
                "同批水盾先吸收，晚一行开盾不会追溯吸收，换边一致");
            Console.WriteLine($"SHOT_ROW_TRACE seed=7453 swapped={reverseSides} shieldRow={shieldRow + 1} hpDamage={hit.HpDamage} absorbed={hit.ShieldAbsorbed}");
            if (stab != null)
            {
                LightContest(shooter, stab);
                for (int row = 1; row < 5; row++) ScanContestRows(scene, shooter, defender);
                var secondHit = scene.ReadPresentationEvents().Single(f => f.Damage?.SourceCard?.Id == stab.Id).Damage!;
                Check(secondHit.HpDamage == 3 && secondHit.ShieldAbsorbed == 1 && defender.ShieldValue == 0,
                    "6灵盾先吸收5射击，再吸收1点刺伤并扣3 HP");
            }
        }
        finally { scene.Cleanup(); }
    }

    private static void CheckAttemptRechecksTarget()
    {
        var first = BackpackModelTests.CreateNpc();
        var second = BackpackModelTests.CreateNpc();
        var attack = BackpackModelTests.Place(first, "bp_attack", 1, 0);
        var guard = BackpackModelTests.Place(second, "bp_guard", 1, 0);
        var scene = StartContestScene(first, second);
        var attacker = scene.GetCombatants()[first.Id];
        var defender = scene.GetCombatants()[second.Id];
        var pre = new DelegateEventListener((_, _, payload) =>
        {
            var ctx = (APIContext)payload;
            // 触发的后续事件在同一事件链排队，配对读取的是链结束后的战斗状态。
            scene.TriggerEvent("test_pair_retarget", new APIContext { Caster = ctx.Caster });
        });
        var change = new DelegateEventListener((_, _, payload) => ((APIContext)payload).Caster.ChangeTarget(null));
        EventMgr.Instance.RegisterEvent("contest-retarget", "OnPreContest", ScopeKey.Global, pre);
        EventMgr.Instance.RegisterEvent("contest-retarget", "test_pair_retarget", ScopeKey.Global, change);
        try
        {
            var old = LightContest(attacker, attack);
            var response = LightContest(defender, guard);
            ScanContestRows(scene, attacker, defender);
            Check(attacker.PendingSlot?.SourceCard == old && defender.PendingSlot?.SourceCard == response &&
                old.ApplyCount == 0 && response.ApplyCount == 0 && scene.ReadPresentationEvents().All(f => f.Contest == null),
                "配对监听的后续事件使候选失效，旧槽保留，反方向候选本批不重试");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnPreContest", ScopeKey.Global, pre);
            EventMgr.Instance.RemoveEvent("test_pair_retarget", ScopeKey.Global, change);
            scene.Cleanup();
        }
    }

    private static void CheckFollowupCancellation(Lua lua)
    {
        var first = BackpackModelTests.CreateNpc();
        var second = BackpackModelTests.CreateNpc();
        var oldAttack = BackpackModelTests.Place(first, "bp_attack", 1, 0);
        var nextAttack = BackpackModelTests.Place(first, "bp_attack", 1, 1);
        var contextCard = BackpackModelTests.Place(first, "bp_focus", 2, 1);
        var scene = StartContestScene(first, second);
        var attacker = scene.GetCombatants()[first.Id];
        var defender = scene.GetCombatants()[second.Id];
        var next = ConfigureContest(lua, attacker, nextAttack, ContestType.Ci, 4);
        var replacement = new ContestData { SourceCard = attacker.GetField().Single(c => c.Id == contextCard.Id),
            ContestType = ContestType.Parry, ContestValue = 1 };
        var listener = new DelegateEventListener((_, _, payload) =>
        {
            if (((APIContext)payload).SourceCard?.Id == oldAttack.Id) attacker.AddContestData(replacement);
        });
        EventMgr.Instance.RegisterEvent("shot-replacement", "OnStraight", ScopeKey.Global, listener);
        try
        {
            LightContest(attacker, oldAttack);
            LightContest(attacker, nextAttack);
            ScanContestRows(scene, attacker, defender);
            ScanContestRows(scene, attacker, defender);
            Check(ReferenceEquals(attacker.PendingSlot, replacement) && next.UseCount == 1 &&
                next.ApplyCount == 0 && next.Phase == StageCardPhase.Waiting,
                "回调写入新槽后取消已付后招，主词恢复蓄能并保留真实生效计数");
            LightContest(attacker, nextAttack);
            for (int row = 0; row < 5; row++) ScanContestRows(scene, attacker, defender);
            Check(attacker.PendingSlot?.SourceCard == next && next.UseCount == 2 && next.ApplyCount == 0 &&
                next.Phase == StageCardPhase.InPending, "取消的后招下一轮可以再次发动");
            for (int row = 2; row < 5; row++) ScanContestRows(scene, attacker, defender);
            Check(attacker.PendingSlot == null && next.UseCount == 2 && next.ApplyCount == 1,
                "重新发动的后招在轮末直击时正常生效");
            next.Apply();
            Check(next.ApplyCount == 1, "轮末直击后再次请求生效不会重复结算");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnStraight", ScopeKey.Global, listener);
            scene.Cleanup();
        }
    }

    private static void CheckTwoArrowsOneGuard(Lua lua)
    {
        var order = Enumerable.Range(0, 3).Select(_ => BackpackModelTests.CreateNpc()).OrderBy(npc => npc.Id).ToArray();
        var target = order[0];
        var first = order[1];
        var second = order[2];
        var firstShot = BackpackModelTests.Place(first, "card_huo_shot", 1, 0);
        var secondShot = BackpackModelTests.Place(second, "card_huo_shot", 1, 0);
        var defense = BackpackModelTests.Place(target, "bp_guard", 1, 0);
        foreach (var npc in order)
            npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "shot-scheduling-test"));
        var scene = new CombatStage();
        scene.Init(7453, [(first, CombatTeam.TeamA), (second, CombatTeam.TeamA), (target, CombatTeam.TeamB)], 100);
        scene.EnablePresentationRecording(true);
        try
        {
            scene.PreStart();
            scene.Start();
            var left = scene.GetCombatants()[first.Id];
            var right = scene.GetCombatants()[second.Id];
            var defender = scene.GetCombatants()[target.Id];
            var guard = ConfigureContest(lua, defender, defense, ContestType.Parry, 7);
            LightContest(left, firstShot);
            LightContest(right, secondShot);
            LightContest(defender, defense);
            int hp = defender.GetHp();
            ScanContestRows(scene, left, right, defender);
            var facts = scene.ReadPresentationEvents();
            Check(guard.ApplyCount == 1 && defender.GetHp() == hp - 5 &&
                facts.Count(f => f.Contest != null) == 1 &&
                facts.Single(f => f.Damage != null).Damage!.SourceCard.Id == secondShot.Id &&
                facts.Count(f => f.Pending?.Entered == false && f.Card.Id == guard.Id) == 1,
                "同批先格后两箭，首箭消耗防招，第二箭按全额入伤");
        }
        finally { scene.Cleanup(); }
    }

    private static void CheckBowShots()
    {
        var first = BackpackModelTests.CreateNpc();
        var second = BackpackModelTests.CreateNpc();
        var shortBow = first.GainEquip("card_fabao_jian", "short_bow");
        var longBow = first.GainEquip("card_fabao_jian", "long_bow");
        first.EquipFaBao(shortBow.Id);
        first.EquipFaBao(longBow.Id);
        shortBow.BaseData.ManaCost = new() { [ElementType.Mu] = 1 };
        longBow.BaseData.ManaCost = new() { [ElementType.Jin] = 1 };
        var shortShot = first.GetAllCards().Single(c => c.ParentCardId == shortBow.Id && c.DefineId == "card_form_she");
        var longShot = first.GetAllCards().Single(c => c.ParentCardId == longBow.Id && c.DefineId == "card_form_she");
        first.PlaceBackpackCardInternal(shortShot.Id, 1, 0);
        first.PlaceBackpackCardInternal(longShot.Id, 1, 1);
        var otherForms = first.GetAllCards().Where(c => (c.ParentCardId == shortBow.Id || c.ParentCardId == longBow.Id) &&
            c.Id != shortShot.Id && c.Id != longShot.Id).ToArray();
        var layout = first.GetBackpackSnapshot();
        foreach (var form in otherForms)
        {
            var occupied = first.GetBackpackPlacements().Values.SelectMany(cells => cells).ToHashSet();
            var at = BackpackCoordinates.FindPlacements(layout.Cells, form.BaseData.Shape,
                cell => cell.Y < 2 || occupied.Contains(cell), layout.MainOrigin).First();
            first.PlaceBackpackCard(form.Id, at.X, at.Y);
        }
        var scene = StartContestScene(first, second);
        try
        {
            var shooter = scene.GetCombatants()[first.Id];
            var defender = scene.GetCombatants()[second.Id];
            LightContest(shooter, shortShot);
            LightContest(shooter, longShot);
            ScanContestRows(scene, shooter, defender);
            ScanContestRows(scene, shooter, defender);
            var hits = scene.ReadPresentationEvents().Where(f => f.Damage?.DamageType == "SheJi")
                .Select(f => f.Damage!).ToArray();
            Check(hits.Length == 2 && hits[0].SourceCard.Id == shortShot.Id && hits[0].HpDamage == 3 &&
                hits[0].Element == "Mu" && hits[1].SourceCard.Id == longShot.Id && hits[1].HpDamage == 5 &&
                hits[1].Element == "Jin", "两把弓的同定义招式使用各自装备攻击与元素");
        }
        finally { scene.Cleanup(); }
    }

    private static void CheckWeakShotTiming(Lua lua, bool early)
    {
        // 防方始终在第一行先出闪，只调换攻方两张卡的位置。
        var (target, source) = CreateScanPair();
        var attack = BackpackModelTests.Place(source, "bp_attack", 1, early ? 1 : 0);
        var arrow = BackpackModelTests.Place(source, "card_huo_shot", 1, early ? 0 : 1);
        var dodge = BackpackModelTests.Place(target, "bp_guard", 1, 0);
        var scene = StartContestScene(source, target);
        try
        {
            var shooter = scene.GetCombatants()[source.Id];
            var defender = scene.GetCombatants()[target.Id];
            LightContest(shooter, attack);
            LightContest(shooter, arrow);
            ConfigureContest(lua, defender, dodge, ContestType.Dodge, 7);
            LightContest(defender, dodge);
            int hp = defender.GetHp();
            // 按真实时钟推进，闪获得的充能可实际改变扫描进度。
            while (scene.CurrentTick < 50) scene.Tick();
            var facts = scene.ReadPresentationEvents();
            var exchange = facts.Single(f => f.Contest != null).Contest!;
            Check(defender.GetHp() == hp - (early ? 6 : 5) &&
                new[] { exchange.Left, exchange.Right }.Any(side => side.ContestType == (early ? "SheJi" : "Zhan")),
                "先出弱箭可消耗闪再让斩直击，先出斩则由闪接斩、后箭直击");
            Console.WriteLine($"SHOT_PRIORITY_TRACE seed=7453 early={early} hpDamage={hp - defender.GetHp()}");
        }
        finally { scene.Cleanup(); }
    }

    private static void CheckShotValueBuffs()
    {
        var first = BackpackModelTests.CreateNpc();
        var second = BackpackModelTests.CreateNpc();
        var opening = BackpackModelTests.Place(first, "card_huo_shot", 1, 0);
        var followup = BackpackModelTests.Place(first, "card_huo_shot", 1, 1);
        var last = BackpackModelTests.Place(first, "card_huo_shot", 1, 2);
        var scene = StartContestScene(first, second);
        try
        {
            var shooter = scene.GetCombatants()[first.Id];
            var defender = scene.GetCombatants()[second.Id];
            LightContest(shooter, opening);
            LightContest(shooter, followup);
            LightContest(shooter, last);
            shooter.AddModifier("SheJi_Changed_Once", 2);
            shooter.AddModifier("Attack_Changed_Once", 2);
            shooter.AddModifier("Huo_Changed", 1);
            shooter.AddModifier("Mu_Changed_Once", -2);
            defender.ChangeShield(6);
            ScanContestRows(scene, shooter, defender);
            shooter.AddModifier("SheJi_DamageOut_Changed_Once", 2);
            defender.AddModifier("SheJi_DamageIn_Changed_Once", -2);
            ScanContestRows(scene, shooter, defender);
            Check(shooter.GetAllModifiers().All(m => m.DefineId != "SheJi_DamageOut_Changed_Once") &&
                defender.GetAllModifiers().All(m => m.DefineId != "SheJi_DamageIn_Changed_Once"), "正伤触发两侧修改并消费");
            shooter.AddModifier("SheJi_Changed_Once", -7);
            ScanContestRows(scene, shooter, defender);
            var hits = scene.ReadPresentationEvents().Where(f => f.Damage?.DamageType == "SheJi")
                .Select(f => f.Damage!).ToArray();
            Check(hits.Length == 3 && hits[0].HpDamage == 4 && hits[0].ShieldAbsorbed == 6 &&
                hits[1].HpDamage == 6 && hits[2].HpDamage == 0 &&
                shooter.GetAllModifiers().Any(m => m.DefineId == "Mu_Changed_Once"),
                "瞄、全攻击及匹配五行各算一次，负层可以压到零，错色状态保留");
        }
        finally { scene.Cleanup(); }
    }

    private static CombatStage StartContestScene(Npc first, Npc second, bool recording = true)
    {
        foreach (var npc in new[] { first, second })
            npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "shot-scheduling-test"));
        var scene = new CombatStage();
        scene.Init(7453, [(first, CombatTeam.TeamA), (second, CombatTeam.TeamB)], 100);
        scene.EnablePresentationRecording(recording);
        scene.PreStart();
        scene.Start();
        return scene;
    }

    private static StageCard ConfigureContest(Lua lua, StageNpc npc, Card fixture, ContestType type, int value)
    {
        var card = npc.GetField().Single(c => c.Id == fixture.Id);
        string action = type is ContestType.Parry or ContestType.Block or ContestType.Dodge
            ? $"Defend(ctx, '{type}', {value})" : $"Attack(ctx, 'Jin', '{type}', {value})";
        if (type is ContestType.Parry or ContestType.Dodge) card.AddKeyword(type.ToString());
        card.env = (LuaTable)lua.DoString($"return {{ Contest = function(self, ctx) {action} end }}")[0];
        card.ScanLuaHooks();
        return card;
    }

    private static StageCard LightContest(StageNpc npc, Card fixture)
    {
        var card = npc.GetField().Single(c => c.Id == fixture.Id);
        foreach (var (element, amount) in card.GetManaCost())
            for (int i = 0; i < amount; i++)
            {
                var cell = npc.Backpack.EmptyCells()[^1];
                npc.Backpack.PlaceMana(cell, element.Equals(ElementType.None) ? ElementType.Jin : element);
                Check(npc.Backpack.TryAssign(cell, card), $"点亮 {card.DefineId}");
            }
        return card;
    }

    private static void ScanContestRows(CombatStage scene, params StageNpc[] actors)
    {
        foreach (var actor in actors) actor.Backpack.Charge(9);
        scene.Tick();
    }
}
