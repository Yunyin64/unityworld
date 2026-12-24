using Godot;
using System;

namespace Xianxia.Client.UI;

public partial class RewardClaimEffect : Control
{
    [Export(PropertyHint.Range, "0.2,1.5,0.01")] public float FlightSeconds { get; set; } = .68f;
    [Export(PropertyHint.Range, "0,360,1")] public float ArcHeight { get; set; } = 155;
    [Export(PropertyHint.Range, "0.6,4,0.05")] public float HoldSeconds { get; set; } = 1.05f;
    [Export(PropertyHint.Range, "0.1,1,0.01")] public float FadeSeconds { get; set; } = .36f;
    [Export] public string PreviewName { get; set; } = "太乙御剑诀";
    private static readonly Color Gold = new("ffcf68"), Light = new("fff5c1");
    private Node2D orb = null!;
    private Vector2 start, end;
    private Func<Vector2>? destination;
    private float elapsed;
    private string title = "";

    public override void _Ready()
    {
        orb = GetNode<Node2D>("Orb");
        orb.Draw += DrawOrb;
        Stop();
        if (GetTree().CurrentScene == this)
            Play(Size * new Vector2(.77f, .56f), () => Size * new Vector2(.21f, .52f), PreviewName);
    }

    internal void Play(Vector2 from, Func<Vector2> target, string rewardName)
    {
        start = from;
        destination = target;
        title = rewardName;
        elapsed = 0;
        Show();
        SetProcess(true);
        _Process(0);
    }

    internal void Stop()
    {
        destination = null;
        Hide();
        SetProcess(false);
    }

    private Vector2 PathPoint(float t)
    {
        float lift = Mathf.Min(ArcHeight, Mathf.Max(0, Mathf.Min(start.Y, end.Y) - 30));
        return start.Lerp(end, t) + Vector2.Up * (4 * lift * t * (1 - t));
    }

    public override void _Process(double delta)
    {
        if (destination == null) return;
        elapsed += (float)delta;
        float fade = (elapsed - FlightSeconds - HoldSeconds) / FadeSeconds;
        if (fade >= 1) { Modulate = new Color(1, 1, 1, 0); Stop(); return; }
        Modulate = new Color(1, 1, 1, 1 - Mathf.Max(0, fade));
        end = destination();
        orb.Position = PathPoint(Mathf.Min(1, elapsed / FlightSeconds));
        orb.Visible = elapsed < FlightSeconds;
        QueueRedraw();
    }

    private void DrawOrb()
    {
        for (int i = 24; i > 0; i--)
            orb.DrawCircle(Vector2.Zero, 9 + i * 2, new Color(Gold, .065f * (1 - i / 26f)));
        orb.DrawCircle(Vector2.Zero, 13, Gold, true, -1, true);
        orb.DrawCircle(Vector2.Zero, 10, Light, true, -1, true);
        orb.DrawCircle(new(-2, -2), 6, Colors.White);
    }

    public override void _Draw()
    {
        if (destination == null) return;
        float since = elapsed - FlightSeconds;
        if (since < .18f)
        {
            var last = orb.Position;
            for (int i = 1; i <= 40; i++)
            {
                float t = (elapsed - .18f * i / 40) / FlightSeconds;
                if (t < 0) break;
                if (t >= 1) continue;
                float a = 1 - i / 41f;
                var p = PathPoint(t);
                DrawLine(last, p, new Color(Gold, a * .23f), 20 * a, true);
                DrawLine(last, p, new Color(Light, a), 6 * a, true);
                if (i % 3 == 0) DrawCircle(p + Vector2.Down * (17 * Mathf.Sin(i * 7 + elapsed * 13)), 2 * a, Gold);
                last = p;
            }
        }
        if (since >= 0 && since < .58f) Bloom(since / .58f);
        Banner(Mathf.SmoothStep(0, .18f, elapsed));
    }

    private void Bloom(float t)
    {
        float a = 1 - t, r = 18 + 85 * (1 - a * a * a);
        for (int i = 1; i <= 18; i++) DrawCircle(end, i * 4, new Color(Gold, .11f * a * a));
        DrawArc(end, r, 0, Mathf.Tau, 96, new Color(Gold, a), 2, true);
        DrawArc(end, r * .83f, 0, Mathf.Tau, 96, new Color(Light, a), 1, true);
        for (int i = 0; i < 24; i++)
        {
            var d = Vector2.FromAngle(i * Mathf.Tau / 24 + .2f * t);
            var tip = end + d * r * (1 + .25f * (i % 3));
            DrawLine(tip - d * 42 * a, tip, new Color(Gold, a), 2, true);
            DrawCircle(tip, 3 * a, new Color(Light, a));
        }
    }

    private void Banner(float a)
    {
        var font = GetThemeDefaultFont();
        float width = Mathf.Clamp(font.GetStringSize(title, fontSize: 34).X + 116, 360, Mathf.Max(360, Size.X - 60));
        var center = new Vector2(Size.X / 2, Mathf.Max(80, Size.Y * .23f) + 18 * (1 - a));
        DrawSetTransform(center);
        float x = width / 2;
        Vector2[] frame = [new(-x, 0), new(-x+34, -56), new(x-34, -56), new(x, 0), new(x-34, 56), new(-x+34, 56), new(-x, 0)];
        DrawColoredPolygon(frame[..6], new Color(.025f, .15f, .14f, .96f * a));
        DrawPolyline(frame, new Color(Gold, .9f * a), 2, true);
        foreach (int s in new[] { -1, 1 })
        {
            DrawLine(new(s * 65, -21), new(s * (x - 49), -21), new Color(Gold, .6f * a), 1, true);
            var p = Vector2.Right * (s * (x - 24));
            DrawColoredPolygon([p + new Vector2(-7,0), p + new Vector2(0,-13), p + new Vector2(7,0), p + new Vector2(0,13)], new Color(Gold, a));
        }
        DrawString(font, new(-x, -13), "已领取：", HorizontalAlignment.Center, width, 22, new Color(Light, a));
        int size = 34;
        while (size > 12 && font.GetStringSize(title, fontSize: size).X > width - 96) size--;
        DrawString(font, new(-x, 32), title, HorizontalAlignment.Center, width, size, new Color(Gold, a));
    }
}
