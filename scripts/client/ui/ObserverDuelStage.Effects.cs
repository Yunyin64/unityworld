using Godot;
using System;
using System.Linq;
using UnityWorld.Game.Domain;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

public partial class ObserverDuelStage
{
    private void DrawStageLight()
    {
        if (stageFocus <= 0) return;
        for (int index = 0; index < actors.Length; index++)
        {
            if (!IsFocused(index)) continue;
            var actor = actors[index];
            var ink = Ink[Facing(index) == 1 ? 0 : 1];
            float light = stageFocus * actor.Alpha;
            DrawSetTransform(actor.Foot + new Vector2(0, 3), 0, new Vector2(1, .24f));
            float radius = actor.Height * .30f;
            DrawCircle(Vector2.Zero, radius, new Color(ink, light * .10f), true, -1, true);
            DrawArc(Vector2.Zero, radius, 0, Mathf.Tau, 8, new Color(ink, light * .70f), 2.4f, true);
            DrawArc(Vector2.Zero, radius * .78f, 0, Mathf.Tau, 8, new Color(ink, light * .32f), 1.1f, true);
        }
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawCast(int side, float p, Color color)
    {
        var actor = actors[side];
        int direction = Facing(side);
        float alpha = Smooth(p, .03f, .22f) * (1 - Smooth(p, .53f, .94f)) * actor.Alpha;
        if (alpha <= 0) return;
        float spread = Smooth(p, CastRelease, .82f);
        var seal = new Vector2(direction * .24f, -.62f);
        var raisedHand = actor.Foot + seal.Lerp(ProjectionHand(direction), Smooth(p, .37f, CastRelease + .05f)) * actor.Height;
        bool exchanging = exchanges.Any(cue => cue.Exchange!.Involves(participants[side].Id));
        var hand = exchanging ? actor.Foot - new Vector2(0, actor.Height * .30f) : raisedHand;
        var light = color.Lerp(Colors.White, .59f);
        float gathering = Smooth(p, .03f, CastRelease);
        float radius = (Mathf.Lerp(32, 19, gathering) + 47 * spread) * _unit;
        DrawSetTransform(actor.Foot + new Vector2(0, 3), 0, new Vector2(_unit, _unit * .23f));
        DrawArc(Vector2.Zero, 23 + 39 * spread, 0, Mathf.Tau, 6, new Color(color, alpha * .50f), 1.7f, true);
        DrawSetTransform(hand, p * 1.9f, new Vector2(.67f, 1));
        var sealSize = Vector2.One * (radius + 9) * 2;
        DrawTextureRect(GameBootstrap.Assets.UiImage("effect.cast"), new Rect2(-sealSize / 2, sealSize), false,
            new Color(light, alpha));
        for (int i = 0; i < 6; i++)
        {
            var ray = Vector2.FromAngle(i * Mathf.Tau / 6);
            var mote = ray * (radius + (27 * (1 - gathering) + 28 * spread) * _unit);
            DrawLine(mote, mote + new Vector2(0, -9 - i % 3 * 4), new Color(light, alpha * .75f), 2, true);
        }
        DrawSetTransform(hand + new Vector2(direction * 34 * spread * _unit, 0), -direction * .14f);
        float release = Smooth(p, .37f, CastRelease) * (1 - Smooth(p, .46f, .67f));
        DrawTextureRect(GameBootstrap.Assets.UiImage("effect.spark"), new Rect2(-31, -24, 62, 48),
            false, new Color(light, release));
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawExchange(PresentationCue cue)
    {
        float progress = cue.Progress;
        float contact = cue.ContactProgress;
        var exchange = cue.Exchange!;
        int first = IndexOf(exchange.LeftNpcId), second = IndexOf(exchange.RightNpcId);
        if (first < 0 || second < 0) return;
        var point = ContactAt(cue);
        float sweep = Smooth(progress, contact - .10f, contact) * (1 - Smooth(progress, contact + .07f, contact + .21f));
        float impact = Smooth(progress, contact - .005f, contact + .01f) * (1 - Smooth(progress, contact + .03f, contact + .22f));
        if (cue.Event.Contest is { } contest)
        {
            bool evadeFirst = Evades(exchange, contest.Left);
            bool evadeSecond = Evades(exchange, contest.Right);
            DrawContestTechnique(contest.Left, first, point, progress, contact, sweep, evadeFirst);
            DrawContestTechnique(contest.Right, second, point, progress, contact, sweep, evadeSecond);
            if (!evadeFirst && !evadeSecond)
            {
                var winner = DuelExchange.Winner(contest);
                bool blocked = winner?.ContestType is "Block" or "Parry" ||
                    exchange.ContestImpact is { HpDamage: 0, ShieldAbsorbed: > 0 };
                var hue = blocked ? UiPalette.Get("battle.block") : ObserverArtCatalog.ElementColor(winner?.Element ?? contest.Left.Element);
                DrawImpact(point, hue, impact, 0);
            }
            if (cue.IsCloseUp)
                DrawContestVerdict(contest.Left.NpcId == playerId ? contest.Left : contest.Right, contest.WinnerNpcId, progress);
        }
        else if (cue.Event.Damage is { } damage)
        {
            var hue = ObserverArtCatalog.ElementColor(damage.Element);
            if (damage.DamageType == "SheJi") DrawShot(first, point, progress, contact, hue);
            else DrawTechnique(point, Facing(first), damage.DamageType, hue, sweep);
            if (damage.HpDamage > 0 || damage.ShieldAbsorbed > 0)
                DrawImpact(point, damage.HpDamage > 0 ? hue : UiPalette.Get("battle.block"), impact, Facing(first));
        }
        if (cue.Motion is { } motion && progress > contact)
        {
            DrawRetreat(motion.First, progress, contact);
            DrawRetreat(motion.Second, progress, contact);
        }
    }

    private void DrawContestTechnique(ContestSidePresentation action, int index, Vector2 point,
        float progress, float contact, float sweep, bool evades)
    {
        var color = ObserverArtCatalog.ElementColor(action.Element);
        if (action.ContestType == "SheJi")
        {
            DrawShot(index, point, progress, contact, color);
            return;
        }
        string kind = action.ContestType == "Dodge" && !evades ? "Parry" : action.ContestType;
        var at = evades ? actors[index].Foot - new Vector2(0, actors[index].Height * .42f) : point;
        DrawTechnique(at, Facing(index), kind, color, sweep);
    }

    private void DrawShot(int source, Vector2 point, float progress, float contact, Color color)
    {
        float flight = Smooth(progress, contact - .18f, contact);
        float alpha = Smooth(progress, contact - .18f, contact - .13f) * (1 - Smooth(progress, contact, contact + .16f));
        if (alpha <= 0) return;
        var caster = actors[source];
        var origin = caster.Foot + ProjectionHand(Facing(source)) * caster.Height;
        var at = origin.Lerp(point, flight);
        var trail = origin.Lerp(point, Math.Max(0, flight - .38f));
        DrawLine(trail, at, new Color(color, alpha * .34f), 12 * _unit, true);
        DrawLine(trail, at, new Color(color.Lerp(Colors.White, .67f), alpha), 2.7f * _unit, true);
        // 箭尖固定在本帧弹道终点，击中时与命中光核对齐。
        DrawSetTransform(at, (point - origin).Angle(), Vector2.One * _unit);
        DrawTextureRect(GameBootstrap.Assets.UiImage("effect.SheJi"), new Rect2(-78, -15, 80, 30),
            false, new Color(color.Lerp(Colors.White, .58f), alpha));
        DrawSetTransform(Vector2.Zero);
    }

    // 弹道从当前演员的出手位置飞向接触点。
    private static Vector2 ProjectionHand(int facing) => facing == 1 ? new(.38f, -.71f) : new(-.43f, -.65f);

    private void DrawTechnique(Vector2 point, int direction, string kind, Color hue, float strength)
    {
        if (strength <= 0) return;
        DrawSetTransform(point, 0, new Vector2(direction, 1) * _unit);
        // 每个切片以接触点对齐。位置、朝向、五行和出招时间仍由当前对招决定。
        string image = kind switch
        {
            "Ci" => "effect.Ci",
            "Da" => "effect.Da",
            "Block" => "effect.Block",
            "Parry" => "effect.Parry",
            "Dodge" => "effect.Dodge",
            "Zhan" => "effect.Zhan",
            _ => "effect.default"
        };
        var edge = new Color(hue.Lerp(Colors.White, .45f), strength);
        DrawTextureRect(GameBootstrap.Assets.UiImage(image), new Rect2(-156, -72, 192, 144), false, edge);
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawImpact(Vector2 point, Color color, float strength, int direction)
    {
        if (strength <= 0) return;
        float expansion = 1 - strength;
        DrawSetTransform(point, 0, Vector2.One * _unit);
        var size = Vector2.One * (84 + expansion * 75);
        DrawTextureRect(GameBootstrap.Assets.UiImage("effect.glow"), new Rect2(-size / 2, size), false,
            new Color(color, strength));
        DrawArc(Vector2.Zero, 22 + expansion * 72, 0, Mathf.Tau, 8, new Color(color, strength * .48f), 2.2f, true);
        DrawTextureRect(GameBootstrap.Assets.UiImage("effect.spark"), new Rect2(-23, -27, 46, 54),
            false, new Color(UiPalette.Get("battle.flash"), strength * .93f));
        for (int i = 0; i < 13; i++)
        {
            var ray = Vector2.FromAngle(i * Mathf.Tau / 13 + .22f);
            float reach = 28 + i % 5 * 10 + expansion * 55;
            var at = ray * (12 + expansion * 35) + new Vector2(direction * expansion * 26, 0);
            DrawLine(at, at + ray * reach, new Color(i % 3 == 0 ? Colors.White : color, strength * .78f), 1 + i % 3, true);
        }
        DrawSetTransform(Vector2.Zero);
    }

    private static bool Withdraws(BattleStageStep step) => step.Moves && step.Contact != step.Landing;

    private void DrawRetreat(BattleStageStep step, float progress, float contact)
    {
        if (!Withdraws(step)) return;
        int index = IndexOf(step.NpcId);
        if (index < 0) return;
        var ink = Ink[Facing(index) == 1 ? 0 : 1];
        var departure = Project(GroundAt(step.Contact));
        var landing = Project(GroundAt(step.Landing));
        // 遁光沿收招的实际脚步，符纹落在本次接触处和新落点。
        float leaving = Smooth(progress, contact + .05f, contact + .12f) * (1 - Smooth(progress, .79f, .93f));
        float trail = Smooth(progress, contact + .08f, contact + .17f) * (1 - Smooth(progress, .91f, .99f));
        float arriving = Smooth(progress, .85f, .96f) * (1 - Smooth(progress, .97f, 1));
        DrawRecallTrail(departure, actors[index].Foot, ink, trail);
        DrawReturn(departure, ink, leaving, false);
        DrawReturn(landing, ink, arriving, true);
    }

    private void DrawRecallTrail(Vector2 from, Vector2 foot, Color color, float strength)
    {
        if (strength <= 0 || from.DistanceSquaredTo(foot) < 24 * 24) return;
        var tip = foot + new Vector2(0, -23 * _unit);
        var ray = (foot - from).Normalized() * _unit;
        for (int i = 0; i < 4; i++)
        {
            var at = tip - ray * (i * 19) + new Vector2(0, i * 7 - 8) * _unit;
            DrawLine(at - ray * (56 - i * 8), at, new Color(color, strength * (.48f - .08f * i)), 3.6f * _unit, true);
        }
        DrawLine(tip - ray * 45, tip, new Color(color.Lerp(Colors.White, .70f), strength * .91f), 2 * _unit, true);
    }

    private void DrawReturn(Vector2 foot, Color color, float strength, bool landing)
    {
        if (strength <= 0) return;
        DrawSetTransform(foot, 0, new Vector2(_unit, _unit * .27f));
        float ring = (landing ? 51 : 43) + 16 * (1 - strength);
        DrawCircle(Vector2.Zero, ring * .77f, new Color(color, strength * .25f), true, -1, true);
        DrawArc(Vector2.Zero, ring, 0, Mathf.Tau, 6, new Color(color, strength * .89f), 3, true);
        DrawArc(Vector2.Zero, ring * .72f, 0, Mathf.Tau, 32, new Color(color, strength * .57f), 1.25f, true);
        DrawSetTransform(foot, 0, Vector2.One * _unit);
        if (landing)
            DrawTextureRect(GameBootstrap.Assets.UiImage("effect.landing"), new Rect2(-31, -98, 62, 98),
                false, new Color(color.Lerp(Colors.White, .69f), strength * .64f));
        for (int i = 0; i < 7; i++)
        {
            var tip = new Vector2((i - 3) * 17, -(i % 4 + 1) * 21 - (1 - strength) * 63);
            DrawLine(tip, tip + new Vector2(0, 7 + i % 3 * 5), new Color(color.Lerp(Colors.White, .48f), strength * .78f), 2, true);
        }
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawSkid(Vector2 foot, int direction, float skid)
    {
        if (skid <= 0) return;
        DrawSetTransform(foot, 0, new Vector2(direction, 1) * _unit);
        for (int i = 0; i < 6; i++)
        {
            var tip = new Vector2(14 - i * 13, -3 - i % 3 * 5);
            DrawLine(tip, tip - new Vector2(18 + i * 4, i % 3 * 6),
                new Color(UiPalette.Get("battle.skid"), skid * (.80f - i * .078f)), i % 2 + 1, true);
            if (i % 2 == 0) DrawCircle(tip + new Vector2(-15, -7), 1.6f, new Color(UiPalette.Get("battle.dust"), skid * .76f), true, -1, true);
        }
        DrawSetTransform(Vector2.Zero);
    }

    private void DrawDefeat(int side, float progress)
    {
        // 沿用原收势后半段的符光曲线，改由独立退场进度采样。
        float p = Mathf.Lerp(.68f, 1, progress);
        float collapse = Smooth(p, .68f, .85f);
        if (collapse <= .27f) return;
        var actor = actors[side];
        var ink = Ink[Facing(side) == 1 ? 0 : 1].Lerp(UiPalette.Get("battle.finish"), .68f);
        float tail = 1 - Smooth(p, .90f, .999f);
        float dissolve = Smooth(p, .80f, .99f);
        float glow = collapse * tail;
        DrawSetTransform(actor.Foot + new Vector2(0, 2), 0, new Vector2(_unit, _unit * .25f));
        DrawArc(Vector2.Zero, 34 + dissolve * 64, 0, Mathf.Tau, 6, new Color(ink, glow * .62f), 2.6f, true);
        DrawArc(Vector2.Zero, 29 + dissolve * 58, .15f, Mathf.Tau + .15f, 18, new Color(ink, glow * .33f), 1.6f, true);
        // 纸符碎片沿败者的落点散开。路径使用固定相位，逐帧抓取和回放一致。
        for (int i = 0; i < 14; i++)
        {
            float birth = .74f + .007f * (i % 6);
            float travel = Smooth(p, birth, .97f);
            float alpha = Smooth(p, birth, birth + .04f) * tail;
            float spread = (i % 7 - 3) * (8 + 21 * travel) * _unit;
            float rise = (28 + i % 5 * 17 + travel * (45 + i % 3 * 38)) * _unit;
            var at = actor.Foot + new Vector2(spread, -rise);
            DrawSetTransform(at, i * .81f + travel * 1.8f, Vector2.One * _unit);
            DrawRect(new Rect2(-2, -4, 4 + i % 4, 7 + i % 5), new Color(ink, alpha * .76f), true);
        }
        DrawSetTransform(Vector2.Zero);
        var font = GetThemeDefaultFont();
        int size = Math.Max(16, (int)(26 * _unit));
        const string label = "败退";
        float width = font.GetStringSize(label, fontSize: size).X;
        float x = Mathf.Clamp(actor.Foot.X, TextLimits.X + width / 2 + 6, TextLimits.Y - width / 2 - 6);
        float y = actor.Foot.Y - actor.Height - 15;
        var atLabel = new Vector2(x - width / 2, y);
        DrawStringOutline(font, atLabel, label, fontSize: size, size: 6, modulate: new Color(UiPalette.Get("surface.ink"), glow));
        DrawString(font, atLabel, label, fontSize: size, modulate: new Color(ink, glow));
    }

    private void DrawContestVerdict(ContestSidePresentation left, int? winner, float p)
    {
        if (p < BattlePresentationPlayer.ContestContact) return;
        float alpha = 1 - Smooth(p, .59f, .77f);
        if (alpha <= 0) return;
        var verdict = winner == null ? "平局" : winner == left.NpcId ? "我方胜招" : "敌方胜招";
        var font = GetThemeDefaultFont();
        int size = Math.Max(14, (int)(18 * _unit));
        var position = ContestReadoutAt + new Vector2(-font.GetStringSize(verdict, fontSize: size).X * .5f, size * .34f);
        DrawStringOutline(font, position, verdict, fontSize: size, size: 4, modulate: new Color(UiPalette.Get("surface.ink"), alpha));
        DrawString(font, position, verdict, fontSize: size, modulate: new Color(UiPalette.Get("text.gold"), alpha));
    }
}
