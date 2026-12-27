using Godot;
using System;
using System.Collections.Generic;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>跟随灵力条显示每笔补灵扣费，暂停和跳过均由回放时钟控制。</summary>
public partial class ObserverManaDrawText : Control
{
    private readonly List<PresentationCue> _payments = new();

    internal void Submit(int? npcId, IReadOnlyList<PresentationCue> cues)
    {
        bool wasVisible = _payments.Count > 0;
        _payments.Clear();
        for (int i = 0; i < cues.Count; i++)
        {
            var cue = cues[i];
            if (cue.Event.NpcId == npcId && cue.Event.ManaDrawMp > 0) _payments.Add(cue);
        }
        if (wasVisible || _payments.Count > 0) QueueRedraw();
    }

    /// <summary>新扣费贴着蓝条出现，仍在上飘的上一笔向上让出一行。</summary>
    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        float nextY = Size.Y / 2;
        for (int i = _payments.Count - 1; i >= 0; i--)
        {
            var cue = _payments[i];
            string text = $"MP-{cue.Event.ManaDrawMp}";
            float p = cue.Progress;
            float alpha = 1 - Mathf.SmoothStep(.62f, 1, p);
            float y = Math.Min(nextY, Size.Y / 2 - 36 * p);
            nextY = y - 28;
            int size = UiPalette.FontSize("subtitle");
            float width = font.GetStringSize(text, fontSize: size).X;
            if (width > Size.X) size = (int)(size * Size.X / width);
            var at = new Vector2(0, y + (font.GetAscent(size) - font.GetDescent(size)) / 2);
            DrawStringOutline(font, at, text, fontSize: size, size: 4, modulate: new Color(UiPalette.Get("battle.outline"), alpha));
            DrawString(font, at, text, fontSize: size, modulate: new Color(UiPalette.Get("state.mana"), alpha));
        }
    }
}
