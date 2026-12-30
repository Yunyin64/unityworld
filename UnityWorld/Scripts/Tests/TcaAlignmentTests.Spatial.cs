using NLua;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests;

public static partial class TcaAlignmentTests
{
    private static void VerifyHexDirections(Lua lua)
    {
        var a = BackpackModelTests.CreateNpc(5, 5, mainCell: new(2, 2));
        var sides = new[] { ("Right", 3, 2), ("DownRight", 2, 3), ("DownLeft", 1, 3),
            ("Left", 1, 2), ("UpLeft", 1, 1), ("UpRight", 2, 1) };
        foreach (var (_, x, y) in sides) BackpackModelTests.Place(a, "bp_attack", x, y);
        var b = BackpackModelTests.CreateNpc(mainCell: new(0, 3));
        var shape = CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "tca-L3", SizeShape = "L3", Keywords = ["Passive"] });
        b.GainCard(shape);
        b.PlaceBackpackCardInternal(shape.Id, 1, 1);
        var scene = new CombatStage();
        scene.Init(7333, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)]);
        try
        {
            scene.PreStart();
            scene.Start();
            var owner = scene.GetCombatants()[a.Id];
            var ctx = new APIContext { Caster = owner, SourceCard = owner.GetField().Single(c => c.IsMainCard()), Scene = scene };
            using var select = lua.GetFunction("SelectCards");
            using var has = lua.GetFunction("HasDirectionalCard");
            using var aura = lua.GetFunction("GrantFreezeImmunityAura");
            aura.Call(ctx, "UpRight", "FaShu");
            for (int i = 0; i < sides.Length; i++)
            {
                var (side, x, y) = sides[i];
                var card = ((List<StageCard>)select.Call(ctx, side)[0]).Single();
                var cell = new BackpackCell(x, y);
                Check(owner.Backpack.CardAt(cell) == card.Id && (bool)has.Call(ctx, side, "FaShu")[0] &&
                    !(bool)has.Call(new APIContext(), side, "Any")[0], side + " 单向选卡、关键词及无来源");
                Check(owner.SlideStageCard(card, Enum.Parse<StageCardSlideType>(side)) &&
                    owner.Backpack.CardAt(BackpackCoordinates.Neighbor(cell, i)) == card.Id, side + " 沿六边格线直滑");
                if (side == "UpRight") Check(card.Freeze() && card.Thaw(), "离开右上光环后能冻结");
                Check(owner.SlideStageCard(card, Enum.Parse<StageCardSlideType>(sides[(i + 3) % 6].Item1)) &&
                    owner.Backpack.CardAt(cell) == card.Id, side + " 反向滑回主功法旁");
                if (side == "UpRight") Check(!card.Freeze(), "滑回右上共边格后免冻");
            }
            Check(!(bool)has.Call(ctx, "Up", "Any")[0] && !(bool)has.Call(ctx, "Down", "Any")[0], "上下只接受显式滑移");

            // L3 从奇数行滑到偶数行，锚点 X 不变，底部两格却各左移一列。监听时它已再次滑离。
            var enemy = scene.GetCombatants()[b.Id];
            var actor = enemy.GetField().Single(c => c.Id == shape.Id);
            var reference = enemy.GetField().Single(c => c.IsMainCard());
            var moves = new List<APIContext>();
            var listener = new DelegateEventListener((_, _, args) =>
            {
                var moved = (APIContext)args;
                if (moved.SourceCard != actor) return;
                moves.Add(moved);
                if (moves.Count == 1) enemy.SlideStageCard(actor, StageCardSlideType.Right);
            });
            EventMgr.Instance.RegisterEvent("tca-hex-chain", "OnCardDisplaced", ScopeKey.Global, listener);
            try { enemy.SlideStageCard(actor, StageCardSlideType.DownLeft); }
            finally { EventMgr.Instance.RemoveEvent("OnCardDisplaced", ScopeKey.Global, listener); }
            using var entered = lua.GetFunction("WasCardMovedIntoSide");
            Check(moves.Count == 2 && moves[0].ChainId == moves[1].ChainId && moves[0].Caster == enemy &&
                moves[0].GetValue("OldX", 0) == 2 && moves[0].GetValue("OldY", 0) == 2 &&
                moves[0].GetValue("NewX", 0) == 2 && moves[0].GetValue("NewY", 0) == 3 &&
                moves[0].GetStringValue("Direction") == "DownLeft" && moves[1].GetStringValue("Direction") == "Right" &&
                moves[1].GetValue("NewX", 0) == 5, "连滑保留两次位移的主语、锚点和实际方向");
            Check((bool)entered.Call(moves[0], reference, "UpRight", "Any")[0] &&
                !(bool)entered.Call(moves[1], reference, "UpRight", "Any")[0] && moves[0].GetStringValue("Direction") == "DownLeft",
                "跨行异形卡只在第一次滑入右上格时入阵，查询不覆盖事件方向");
        }
        finally { scene.Cleanup(); }
    }

    private static void VerifyVerticalSlide()
    {
        var a = BackpackModelTests.CreateNpc();
        var b = BackpackModelTests.CreateNpc();
        var left = BackpackModelTests.Place(a, "bp_focus", 2, 0);
        var right = BackpackModelTests.Place(a, "bp_focus", 4, 0);
        var wide = BackpackModelTests.Place(a, "bp_soul_reserve_pair", 2, 4);
        var flow = BackpackModelTests.Place(a, "card_shui_displace", 4, 4);
        var target = BackpackModelTests.Place(b, "bp_focus", 2, 0);
        var grid = NpcMgr.Instance.BackpackSystem.GetData(a.Id).Cells;
        foreach (var gap in new[] { (2, 2), (3, 1), (4, 2), (2, 3) }) grid.Remove(gap);
        NpcMgr.Instance.BackpackSystem.GetData(b.Id).Cells.Remove((1, 1));
        var scene = new CombatStage();
        scene.Init(7334, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)]);
        var moves = new List<APIContext>();
        var listener = new DelegateEventListener((_, _, args) => moves.Add((APIContext)args));
        EventMgr.Instance.RegisterEvent("tca-vertical", "OnCardDisplaced", ScopeKey.Global, listener);
        try
        {
            scene.PreStart();
            scene.Start();
            var owner = scene.GetCombatants()[a.Id];
            StageCard Find(Card data) => owner.GetField().Single(c => c.Id == data.Id);
            Check(owner.SlideStageCard(Find(left), StageCardSlideType.Down) && owner.Backpack.CardAt(new(1, 1)) == left.Id &&
                owner.SlideStageCard(Find(right), StageCardSlideType.Down) && owner.Backpack.CardAt(new(4, 1)) == right.Id,
                "下滑先左后右，中线阻塞时停在第一层");
            Check(!owner.SlideStageCard(Find(wide), StageCardSlideType.Up) && moves.Count == 2 &&
                owner.Backpack.GetCardCells(wide.Id).SequenceEqual([new(2, 4), new(3, 4)]), "两侧都只能放半张牌，整张留在原位");
            Find(flow).CallLua("Apply");
            var enemy = scene.GetCombatants()[b.Id];
            Check(moves.Count == 3 && moves[^1].GetStringValue("Direction") == "Down" && moves[^1].Caster == enemy &&
                enemy.Backpack.CardAt(new(2, 4)) == target.Id, "流动实际下滑四层，绕右后回到中线，仅提交一次");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnCardDisplaced", ScopeKey.Global, listener);
            scene.Cleanup();
        }
    }

    private static void VerifySelectedSlideAndRecall(Lua lua)
    {
        // 中间是来源卡，左右各有一张横三格牌，外侧各留一格。右上另有一张单格牌。
        var owner = BackpackModelTests.CreateNpc(9, 5, mainCell: new(4, 2));
        var small = BackpackModelTests.Place(owner, "bp_attack", 4, 1);
        var leftCard = BackpackModelTests.Place(owner, "bp_charge", 2, 2);
        var rightCard = BackpackModelTests.Place(owner, "bp_charge", 6, 2);

        var scene = new CombatStage();
        scene.Init(7356, [(owner, CombatTeam.TeamA), (BackpackModelTests.CreateNpc(), CombatTeam.TeamB)]);
        try
        {
            scene.PreStart();
            scene.Start();
            var npc = scene.GetCombatants()[owner.Id];
            var source = npc.GetField().Single(card => card.IsMainCard());
            var ctx = new APIContext { Caster = npc, SourceCard = source, Scene = scene };
            using var select = lua.GetFunction("SelectDirectionalCards");
            using var all = lua.GetFunction("SelectCards");
            using var slide = lua.GetFunction("SlideCard");
            using var recall = lua.GetFunction("Recall");
            List<StageCard> Neighbors(string size) => (List<StageCard>)select.Call(ctx, "Adjacent", "Any", size)[0];

            Check(Neighbors("<3").Single().Id == small.Id && Neighbors("3").Count == 2, "按整牌占格区分小牌和三格牌");
            all.Call(ctx, "All");
            slide.Call(ctx, "Selected", "Outward", "RandomOne");
            Check(ctx.GetValue("MovedCount", -1) == 0, "全场选区不能沿用上次的相邻方位外移");

            var targets = Neighbors(">2");
            slide.Call(ctx, "Selected", "Outward", "RandomOne");
            var left = npc.Backpack.CardAt(new(0, 2));
            var right = npc.Backpack.CardAt(new(8, 2));
            Check(targets.Count == 2 && ctx.GetValue("MovedCount", 0) == 1 &&
                ((left == leftCard.Id && right == null) || (left == null && right == rightCard.Id)),
                "两张可走的相邻大牌只外移一张，左邻向左、右邻向右");
            var remaining = Neighbors(">2").Single();
            Check((bool)recall.Call(ctx, "Selected", "Any", source)[0] && npc.GetReserve().Contains(remaining) &&
                npc.GetField().Any(card => card.Id == small.Id) && npc.GetField().Any(card => card.Id == (left ?? right)),
                "召回只取本次选中的相邻大牌，保留小牌和已滑走的大牌");
        }
        finally
        {
            scene.Cleanup();
        }
    }

    private static void VerifySpatialEffects(Lua lua)
    {
        VerifySelectedSlideAndRecall(lua);
        var a = BackpackModelTests.CreateNpc();
        // 专用几何回归直接在实例上构造缺口，正式功法始终给完整矩形。
        NpcMgr.Instance.BackpackSystem.GetData(a.Id).Cells.Remove((0, 4));
        var b = BackpackModelTests.CreateNpc();
        a.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "tca-test"));
        b.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "tca-test"));
        a.Stats.SetBase("ShenShi", 11);

        Card PlaceWide(string label, int x, int y)
        {
            var wide = CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = label, SizeShape = "2", Keywords = ["Passive"] });
            a.GainCard(wide);
            a.PlaceBackpackCardInternal(wide.Id, x, y);
            return wide;
        }

        var anchor = PlaceWide("tca-grid-anchor", 1, 1);
        var above = PlaceWide("tca-grid-above", 1, 0);
        var right = CardMgr.Instance.InstantiateFromDefine(new CardDefine
        {
            ID = "bp_focus", SizeShape = "2", Keywords = ["Active", "FaShu"], ManaCost = new() { ["Jin"] = 2 }
        });
        a.GainCard(right);
        a.PlaceBackpackCardInternal(right.Id, 3, 1);
        var corner = BackpackModelTests.Place(a, "bp_attack", 3, 0);
        var slider = PlaceWide("tca-grid-slider", 0, 3);
        var blocker = BackpackModelTests.Place(a, "bp_attack", 5, 3);
        var enemySlider = BackpackModelTests.Place(b, "bp_focus", 0, 1);
        var scene = new CombatStage();
        scene.Init(7355, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 200);
        var movedEvents = new List<APIContext>();
        var listener = new DelegateEventListener((_, _, args) => movedEvents.Add((APIContext)args));
        EventMgr.Instance.RegisterEvent("tca-grid-move", "OnCardDisplaced", ScopeKey.Global, listener);
        var otherCardMoves = new List<APIContext>();
        var otherCardListener = new DelegateEventListener((_, _, args) => otherCardMoves.Add((APIContext)args));
        EventMgr.Instance.RegisterEvent("tca-grid-move-other", "OnDisplaceOtherCard", ScopeKey.Global, otherCardListener);
        try
        {
            scene.PreStart();
            scene.Start();
            var npc = scene.GetCombatants()[a.Id];
            StageCard CardInBattle(Card card) => npc.GetField().Single(current => current.Id == card.Id);
            var reference = CardInBattle(anchor);
            var source = CardInBattle(right);
            var wide = CardInBattle(slider);
            var stop = CardInBattle(blocker);
            var ctx = new APIContext { Caster = npc, SourceCard = reference, Scene = scene };
            using var select = lua.GetFunction("SelectDirectionalCards");
            using var selectByDomain = lua.GetFunction("SelectCards");
            Check(((List<StageCard>)selectByDomain.Call(ctx, "UpLeft")[0]).SequenceEqual([CardInBattle(above)]) &&
                ((List<StageCard>)selectByDomain.Call(ctx, "UpRight")[0]).SequenceEqual([CardInBattle(above), CardInBattle(corner)]) &&
                ((List<StageCard>)selectByDomain.Call(ctx, "Right")[0]).SequenceEqual([source]) &&
                ((List<StageCard>)selectByDomain.Call(ctx, "Adjacent")[0]).SequenceEqual([CardInBattle(above), CardInBattle(corner), source]),
                "奇数行右错半格，右上角实际共边。多边接触按实例去重并保持锚点顺序");
            using var count = lua.GetFunction("CountDirectionalCards");
            using var has = lua.GetFunction("HasDirectionalCard");
            using var slide = lua.GetFunction("SlideCard");
            using var wasMoved = lua.GetFunction("WasCardDisplaced");
            using var wasUsed = lua.GetFunction("WasCardUsedOnSide");
            Check(((List<StageCard>)select.Call(ctx, "UpLeft", "Any")[0]).SequenceEqual([CardInBattle(above)]),
                "多格卡的两条左上共边只选一次");
            Check(APIMgr.Instance.GetTargetCard("Selected", ctx).SequenceEqual([CardInBattle(above)]),
                "空间选中结果可交给现有动作使用");
            Check(System.Convert.ToInt32(count.Call(ctx, "Adjacent", "Any")[0]) == 3
                && (bool)has.Call(ctx, "Right", "FaShu")[0]
                && !(bool)has.Call(ctx, "Right", "FaBao")[0], "空间计数与存在复用方向及关键词条件");
            Check(System.Convert.ToInt32(count.Call(new APIContext(), "Adjacent", "Any")[0]) == 0, "无参照卡时空间条件为空");

            var sp = npc.GetSp();
            npc.Backpack.PlaceMana(new(2, 3), ElementType.Jin);
            npc.Backpack.PlaceMana(new(3, 3), ElementType.Mu);
            ctx.SourceCard = wide;
            slide.Call(ctx, "Self", "First");
            Check(!ctx.GetValue("Ret", true) && movedEvents.Count == 0 &&
                !npc.SlideStageCard(wide, StageCardSlideType.None), "旧列表位置和空方向都不会移动卡牌");
            slide.Call(ctx, "Self", StageCardSlideType.Right);
            Check(npc.Backpack.GetCardPosition(wide.Id) == new BackpackPosition(4, 4) &&
                npc.Backpack.Mana.ContainsKey(new(2, 3)) && !npc.Backpack.Mana.ContainsKey(new(3, 3)) &&
                npc.Backpack.GetCardCells(wide.Id).SequenceEqual([new BackpackCell(3, 3), new BackpackCell(4, 3)])
                && ctx.GetValue("MovedCount", 0) == 1 && npc.GetSp() == sp,
                "整体滑到阻挡前，经过的灵元保留、终点覆盖让位");
            var moved = movedEvents.Single();
            Check(moved.GetStringValue("Direction") == "Right" &&
                (bool)wasMoved.Call(moved, wide)[0] && !(bool)wasMoved.Call(moved, stop)[0]
                && moved.GetValue("OldX", 0) == 1 && moved.GetValue("NewX", 0) == 4, "成功事件提供被位移卡与实际坐标");
            Check(otherCardMoves.Count == 0, "移动自己的牌只发被位移事件");
            slide.Call(ctx, "Self", "Right");
            ctx.SourceCard = npc.GetField().Single(card => card.Id == npc.Backpack.MainCardId);
            slide.Call(ctx, "Self", "Right");
            npc.AddContestData(new ContestData { SourceCard = stop, ContestValue = 3 });
            ctx.SourceCard = stop;
            slide.Call(ctx, "Self", "Up");
            Check(movedEvents.Count == 1 && npc.PendingSlot?.SourceCard == stop && !ctx.GetValue("Ret", true),
                "有障碍、固定卡和待发卡不移动、不发事件，动作报告失败");

            // 使用的卡在自身 Apply 中离开右邻，OnUse 仍按提交时的关系筛选。
            source.env = (LuaTable)lua.DoString("return {Apply = function(self, ctx) SlideCard(ctx, 'Self', 'Right') end}")[0];
            source.ScanLuaHooks();
            reference.env = (LuaTable)lua.DoString("""
                return {OnUse = function(self, ctx)
                    if WasCardUsedOnSide(ctx, self.m_Self, 'Right', 'FaShu') then
                        GainShield(ctx, 'Self', 2)
                    end
                end}
                """)[0];
            reference.env["m_Self"] = reference;
            reference.ScanLuaHooks();
            var useChecks = new List<bool>();
            var usedItself = false;
            var onUse = new DelegateEventListener((_, _, args) =>
            {
                var context = (APIContext)args;
                if (context.SourceCard == source)
                {
                    useChecks.Add((bool)wasUsed.Call(context, reference, "Right", "FaShu")[0]);
                    usedItself = (bool)wasUsed.Call(context, source, "Right", "Any")[0];
                }
            });
            EventMgr.Instance.RegisterEvent("tca-grid-use", "OnUse", ScopeKey.Global, onUse);
            try
            {
                for (int i = 0; i < source.GetSize(); i++)
                {
                    var cell = npc.Backpack.EmptyCells()[0];
                    npc.Backpack.PlaceMana(cell, ElementType.Jin);
                    Check(npc.Backpack.TryAssign(cell, source), "点亮实测位置联动卡");
                }
                for (int i = 0; i < 20; i++) scene.Tick();
                Check(useChecks.SequenceEqual([true]) && npc.Backpack.GetCardPosition(source.Id) == new BackpackPosition(5, 2)
                    && movedEvents.Count == 2, "使用事件读原共边，位移事件只发生一次且无需追扫");
                Check(!usedItself, "横卡的内部共边不能把自己的使用算作邻卡");
                ctx.SourceCard = reference;
                Check(!(bool)has.Call(ctx, "Right", "Any")[0] && CardInBattle(corner).UseCount == 0,
                    "后续查询读提交后的布局，单纯位置变化不触发使用");
                Check(npc.ShieldValue == 2, "真实 Lua 组合右邻发动、相对方位条件和获得灵盾");
                for (int i = 20; i < 50; i++) scene.Tick();
                ctx.SourceCard = wide;
                Check(npc.SlideStageCard(wide, StageCardSlideType.Down), "C# 方向枚举立即提交背包滑移");
                slide.Call(ctx, "Self", "Left");
                Check(!npc.Backpack.IsValid(new(0, 4)) && npc.Backpack.GetCardPosition(wide.Id) == new BackpackPosition(2, 5),
                    "向下遇边界停住，向左滑到无效格之前");
                for (int i = 50; i < 60; i++) scene.Tick();
                ctx.SourceCard = source;
                slide.Call(ctx, "Self", "Up");
                Check(npc.Backpack.GetCardPosition(source.Id) == new BackpackPosition(5, 1) &&
                    !npc.Backpack.IsCardCompleteAt(source.Id, new(5, 0)) && source.UseCount == 1,
                    "向上进入已扫行，不补扫、也不能再次获得本轮发动");

                var enemy = scene.GetCombatants()[b.Id];
                var beforeRandom = movedEvents.Count;
                slide.Call(ctx, "TargetRandom", "Right");
                Check(ctx.GetValue("MovedCount", 0) == 1 && movedEvents.Count == beforeRandom + 1 &&
                    enemy.Backpack.GetCardPosition(enemySlider.Id) == new BackpackPosition(6, 2),
                    "随机滑移找到实际可移动目标，跳过敌方固定主功法");
                var displaced = movedEvents[^1];
                var displacedCard = enemy.GetField().Single(card => card.Id == enemySlider.Id);
                Check(displaced.Caster == enemy && displaced.SourceCard == displacedCard &&
                    displaced.Get<StageCard>("MovedCard") == displacedCard,
                    "跨阵营滑移的被位移事件报告被移动牌和它的主人");
                var displacedOther = otherCardMoves.Single();
                Check(displacedOther.Caster == npc && displacedOther.SourceCard == source &&
                    displacedOther.Get<StageCard>("MovedCard") == displacedCard &&
                    displacedOther.GetValue("NewX", 0) == displaced.GetValue("NewX", -1),
                    "移动他人卡牌事件报告位移发起者，同时保留相同的目标和位移坐标");
                using var gainShield = lua.GetFunction("GainShield");
                var ownShield = npc.ShieldValue;
                var enemyShield = enemy.ShieldValue;
                gainShield.Call(displaced, "Self", 2);
                Check(npc.ShieldValue == ownShield && enemy.ShieldValue == enemyShield + 2,
                    "被位移事件内的 Self 灵盾给被移动牌的主人");
                gainShield.Call(displacedOther, "Self", 1);
                Check(npc.ShieldValue == ownShield + 1 && enemy.ShieldValue == enemyShield + 2,
                    "移动他人卡牌事件内的 Self 灵盾给位移发起者");
                slide.Call(ctx, "TargetRandom", "Right");
                Check(ctx.GetValue("MovedCount", 1) == 0 && movedEvents.Count == beforeRandom + 1 && otherCardMoves.Count == 1,
                    "固定卡和贴边卡都不可滑时，随机滑移不产生任一位移事件");
                slide.Call(ctx, "TargetRandom", "Random");
                Check(ctx.GetValue("MovedCount", 0) == 1 && movedEvents.Count == beforeRandom + 2 && otherCardMoves.Count == 2 &&
                    movedEvents[^1].GetStringValue("Direction") is "UpLeft" or "DownLeft" or "Left" &&
                    movedEvents[^1].GetStringValue("Direction") == otherCardMoves[^1].GetStringValue("Direction"),
                    "随机敌牌与随机方向可组合，双方事件携带同一个实际方向");
            }
            finally
            {
                EventMgr.Instance.RemoveEvent("OnUse", ScopeKey.Global, onUse);
            }
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnCardDisplaced", ScopeKey.Global, listener);
            EventMgr.Instance.RemoveEvent("OnDisplaceOtherCard", ScopeKey.Global, otherCardListener);
            scene.Cleanup();
        }
    }

    private static void VerifyRandomSlide(Lua lua)
    {
        // 左侧是主功法，左下有缺口。逐一移除右侧和右下方的挡牌。
        var owner = BackpackModelTests.CreateNpc();
        var wide = CardMgr.Instance.InstantiateFromDefine(new CardDefine
        {
            ID = "tca-random-slide-wide", SizeShape = "2", Keywords = ["Passive"]
        });
        owner.GainCard(wide);
        owner.PlaceBackpackCardInternal(wide.Id, 1, 0);
        var rightBlock = BackpackModelTests.Place(owner, "bp_focus", 3, 0);
        NpcMgr.Instance.BackpackSystem.GetData(owner.Id).Cells.Remove((0, 1));
        var downBlock = BackpackModelTests.Place(owner, "bp_focus", 1, 1);
        var movable = BackpackModelTests.Place(owner, "bp_focus", 2, 2);
        var enemy = BackpackModelTests.CreateNpc();
        var enemyWound = BackpackModelTests.Place(enemy, "bp_wound_wide", 1, 0);
        var enemyMovable = BackpackModelTests.Place(enemy, "bp_focus", 1, 1);
        var scene = new CombatStage();
        scene.Init(7355, [(owner, CombatTeam.TeamA), (enemy, CombatTeam.TeamB)]);
        var moves = new List<APIContext>();
        var listener = new DelegateEventListener((_, _, args) => moves.Add((APIContext)args));
        EventMgr.Instance.RegisterEvent("tca-random-slide", "OnCardDisplaced", ScopeKey.Global, listener);
        try
        {
            scene.PreStart();
            scene.Start();
            var npc = scene.GetCombatants()[owner.Id];
            StageCard Find(Card card) => npc.GetField().Single(c => c.Id == card.Id);
            var card = Find(wide);
            var ctx = new APIContext { Caster = npc, SourceCard = card, Scene = scene };
            using var slide = lua.GetFunction("SlideCard");
            slide.Call(ctx, "Self", "Random");
            Check(!ctx.GetValue("Ret", true) && moves.Count == 0 &&
                npc.Backpack.GetCardPosition(card.Id) == new BackpackPosition(2, 1), "整张横卡六向受阻时随机滑移失败且不发事件");
            var otherPosition = npc.Backpack.GetCardPosition(movable.Id);
            ctx.CardTargets = [card];
            slide.Call(ctx, "Selected", "Left");
            Check(!ctx.GetValue("Ret", true) && moves.Count == 0 && npc.Backpack.GetCardPosition(movable.Id) == otherPosition,
                "点名的卡受阻时，Selected 只尝试该卡");

            npc.RemoveStageCard(Find(rightBlock));
            npc.DealFieldChange();
            slide.Call(ctx, "Self", "Random");
            Check(ctx.GetValue("MovedCount", 0) == 1 && moves.Single().GetStringValue("Direction") == "Right" &&
                npc.Backpack.GetCardPosition(card.Id) == new BackpackPosition(5, 1), "只有右方可走时一定向右滑到头");
            npc.SlideStageCard(card, StageCardSlideType.Left);

            npc.RemoveStageCard(Find(downBlock));
            npc.DealFieldChange();
            var directions = new HashSet<string>();
            for (int i = 0; i < 24; i++)
            {
                moves.Clear();
                slide.Call(ctx, "Self", "Random");
                var direction = moves.Single().GetStringValue("Direction");
                var position = npc.Backpack.GetCardPosition(card.Id);
                Check((direction == "Right" && position == new BackpackPosition(5, 1)) ||
                    (direction == "DownRight" && position == new BackpackPosition(2, 2)), "随机滑移的事件方向和完整卡形终点一致");
                directions.Add(direction);
                npc.SlideStageCard(card, direction == "Right" ? StageCardSlideType.Left : StageCardSlideType.UpLeft);
            }
            Check(directions.SetEquals(["Right", "DownRight"]), "固定种子下既能抽到三格的右方，也能抽到一格的右下方");

            card.AddKeyword("Fixed");
            npc.GetField().Single(candidate => candidate.Id == npc.Backpack.MainCardId).AddKeyword("Fixed");
            moves.Clear();
            slide.Call(ctx, "Random", "Right");
            Check(moves.Count == 1 && npc.Backpack.GetCardPosition(movable.Id) == new BackpackPosition(6, 3) &&
                npc.Backpack.GetCardPosition(card.Id) == new BackpackPosition(2, 1), "己方随机先排除固定候选");
            moves.Clear();
            slide.Call(ctx, "All", "Left");
            Check(moves.Count == 1 && npc.Backpack.GetCardPosition(movable.Id) == new BackpackPosition(1, 3) &&
                npc.Backpack.GetCardPosition(card.Id) == new BackpackPosition(2, 1), "全体位移跳过固定横卡");
            Find(movable).AddKeyword("Fixed");
            moves.Clear();
            slide.Call(ctx, "Random", "Right");
            Check(moves.Count == 0 && !ctx.GetValue("Ret", true), "全固定候选不产生位移事件");

            var rival = scene.GetCombatants()[enemy.Id];
            slide.Call(ctx, "TargetRandom", "Right");
            Check(moves.Count == 1 && rival.Backpack.GetCardPosition(enemyMovable.Id) == new BackpackPosition(6, 2) &&
                rival.Backpack.GetCardPosition(enemyWound.Id) == new BackpackPosition(2, 1), "对手随机位移保留固定重伤位置");
        }
        finally
        {
            EventMgr.Instance.RemoveEvent("OnCardDisplaced", ScopeKey.Global, listener);
            scene.Cleanup();
        }
    }
}
