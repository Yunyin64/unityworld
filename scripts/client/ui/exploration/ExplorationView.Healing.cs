using Godot;
using System;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI.Exploration;

public partial class ExplorationView
{
    private void Heal(BehaviorCard card)
    {
        if (_session?.CurrentPlayer() is not { } actor || characterCell == null) return;
        // 按治疗前的实例和盘面播放。治疗腾出的格子可能在同一次提交中被另一张伤势占用。
        var layout = actor.GetBackpackSnapshot();
        var cards = actor.GetStageCardSnapshot();
        // 未落位的伤势不在出战快照里，只额外保留它们的卡面。
        var wounds = actor.GetAllCards().Where(c => c.IsWound)
            .ToDictionary(c => c.Id, c => (c.DefineId, c.DisplayName));
        // 耗周和移除伤势发生在播放前，从提交开始就不能插入保存。
        _submitting = true;
        Action? finish = null;
        try
        {
            var (id, issue) = _session.Heal(_session.Snapshot, card);
            GetNode<Label>("%Diagnostic").Hide();
            if (id == null)
            {
                _submitting = false;
                NewActorNotice().Open(issue, _map, characterCell);
                ShowPendingStory();
                return;
            }

            var wound = wounds[id.Value];
            Present(_session.Snapshot);
            var layer = new Control { Name = "Healing", MouseFilter = MouseFilterEnum.Stop, MouseForcePassScrollEvents = false,
                Modulate = Colors.Transparent };
            finish = () =>
            {
                layer.QueueFree();
                _submitting = false;
                characterCell.SetInteractive(_map.InCharacterCell);
                NewActorNotice().Open($"{wound.DisplayName}已被治疗", _map, characterCell);
                Callable.From(ShowPendingStory).CallDeferred();
            };
            AddChild(layer);
            layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            GetViewport().GuiReleaseFocus();
            characterCell.SetInteractive(false);
            foreach (var notice in GetNode<Control>("Hud").GetChildren().OfType<CombatNotice>()) notice.QueueFree();
            PlayHealing(layer, actor, cards, layout, id.Value, wound.DefineId, wound.DisplayName, finish);
        }
        catch
        {
            if (finish == null) _submitting = false;
            else finish();
            throw;
        }
    }

    private void PlayHealing(Control layer, Npc actor, NpcCardData cards, NpcBackpackData layout,
        int woundId, string defineId, string name, Action finish)
    {
        var figure = characterCell!.GetNode<TextureRect>("Seat/Character/Figure");
        bool close = _map.InCharacterCell;
        var initial = figure.Position;
        var foot = close ? figure.GlobalPosition + figure.Size * new Vector2(.5f, .88f) : _map.GetActorFootPoint();
        float radius = close ? figure.Size.X * .36f : _map.GetMapEdgeLength() * .58f;
        var art = new ObserverArtCatalog();
        var saved = PlayerLoadoutView.Read(actor, cards, layout, [], null, null);
        var field = saved.BoardField();
        var pieces = saved.BoardPieces(actor.Id, c => saved.Describe(c, layout, cards.MainGongFaLevel, art, false));
        var target = pieces.SingleOrDefault(p => p.Key == $"{actor.Id}/{woundId}");
        var cells = field.Concat(pieces.SelectMany(p => p.Cells)).ToArray();
        float side = Math.Min(Size.Y * .39f, Size.X * .31f);
        var center = close ? new Vector2(foot.X, Size.Y * .245f)
            : foot + new Vector2((foot.X < Size.X * .5f ? 1 : -1) * (side * .6f + radius), -radius);
        center = center.Clamp(Vector2.One * (side * .6f), Size - Vector2.One * (side * .6f));
        var board = GD.Load<PackedScene>("res://scenes/ui/Backpack.tscn").Instantiate<BackpackView>();
        layer.AddChild(board);
        board.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        board.Size = Vector2.One * side;
        board.Position = center - board.Size / 2;
        board.MouseFilter = MouseFilterEnum.Ignore;
        board.Configure(art, () => cells.Length == 0 ? default :
            BackpackHexGrid.FitCells(new Rect2(Vector2.Zero, board.Size), cells, side / 3, saved.MainOrigin.Y));
        if (target != null) target.Hidden = true;
        board.Present(field, pieces);

        // 待腾位伤势没有盘面坐标，单独画在盘边，空丹田时居中。
        var face = target?.Face ?? new BackpackFace(defineId, name, 0, []) { IsWound = true };
        var box = target == null ? new Rect2(center + Vector2.Right * (cells.Length == 0 ? 0 : side * .64f)
            - new Vector2(40, 46), new Vector2(80, 92)) : board.Grid.Box(target.Cells.Single());
        if (target != null) box.Position += board.Position;
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/presentation/wound_dissolve.gdshader") };
        var mark = new Control { Material = material, MouseFilter = MouseFilterEnum.Ignore };
        layer.AddChild(mark);
        mark.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        mark.Draw += () =>
        {
            ObserverCardPainter.Draw(mark, art, face, box, [box], saved.MainOrigin.Y, selected: true);
            if (target == null)
                mark.DrawString(mark.GetThemeDefaultFont(), box.GetCenter() + new Vector2(-60, 66),
                    "待腾位", HorizontalAlignment.Center, 120, 17, Colors.White);
        };

        float pulse = 0, dissolve = 0;
        var wisps = new Control { MouseFilter = MouseFilterEnum.Ignore };
        layer.AddChild(wisps);
        wisps.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        wisps.Draw += () =>
        {
            var jade = new Color(.59f, 1f, .83f, pulse);
            wisps.DrawSetTransform(foot, 0, new Vector2(1, .28f));
            wisps.DrawArc(Vector2.Zero, radius * (.76f + pulse * .32f), 0, Mathf.Tau, 64, jade, 2, true);
            wisps.DrawSetTransform(Vector2.Zero);
            for (int i = 0; i < 32; i++)
            {
                float t = (dissolve + i * .618f) % 1f;
                var local = new Vector2(Mathf.Sin(i * 2.4f + t) * .8f, -t * 1.7f);
                var point = i % 2 == 0 ? foot + local * radius : box.GetCenter() + local * box.Size.X * .65f;
                wisps.DrawCircle(point, 1 + i % 3, new Color(jade, pulse * Mathf.Sin(t * Mathf.Pi)));
            }
        };

        var tween = layer.CreateTween();
        tween.TweenMethod(Callable.From<float>(t =>
        {
            pulse = Mathf.Sin(Mathf.Pi * t);
            dissolve = Mathf.SmoothStep(.26f, .81f, t);
            material.SetShaderParameter("progress", dissolve);
            layer.Modulate = new Color(Colors.White, Mathf.SmoothStep(0, .14f, t) * (1 - Mathf.SmoothStep(.84f, 1, t)));
            if (close)
            {
                figure.Position = initial + Vector2.Up * (radius * .09f * pulse);
                figure.SelfModulate = Colors.White.Lerp(new Color(1.06f, 1.42f, 1.25f), pulse);
            }
            else _map.SetHealingPulse(pulse);
            wisps.QueueRedraw();
        }), 0f, 1f, 1.6);
        tween.TweenCallback(Callable.From(() =>
        {
            figure.Position = initial;
            figure.SelfModulate = Colors.White;
            _map.SetHealingPulse(0);
            finish();
        }));
    }
}
