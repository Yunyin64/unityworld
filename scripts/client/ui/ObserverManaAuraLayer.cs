using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>背包格与前景图标之间的雾光层，只使用已提交的观察快照。</summary>
public partial class ObserverManaAuraLayer : Control
{
    /// <summary>同一份 shader 由当前可见的灵元共用，每枚各自持有材质参数。</summary>
    [Export] public Shader AuraShader { get; set; } = null!;

    private readonly Dictionary<ManaSnapshot, ColorRect> lights = new();
    private IReadOnlyList<ManaSnapshot>? shown;
    private int clockTick = -1;
    private float fraction;
    private bool playing;
    private double playbackSpeed = 1;

    /// <summary>同步真实格上灵元；持续留格的灵元保留其材质和表现种子。</summary>
    internal void Submit(NpcSnapshot npc, ObserverArtCatalog art, int battleSeed, int tick, bool isPlaying, double speed)
    {
        playing = isPlaying;
        playbackSpeed = speed;
        var pack = npc.Backpack;
        if (clockTick == tick && ReferenceEquals(shown, pack.Mana)) return;
        if (clockTick != tick)
        {
            clockTick = tick;
            fraction = 0;
        }
        if (!ReferenceEquals(shown, pack.Mana))
        {
            shown = pack.Mana;
            foreach (var gone in lights.Keys.Except(pack.Mana).ToArray())
            {
                lights[gone].Hide();
                lights[gone].QueueFree();
                lights.Remove(gone);
            }
            foreach (var mana in pack.Mana)
            {
                if (lights.ContainsKey(mana)) continue;
                // 混合本场、主人、格子和首次出现的 Tick，重绘不重新取样，也不动战斗 Rng。
                var seed = unchecked(battleSeed * 48611 ^ npc.Id * 104729 ^ mana.X * 73856093 ^ mana.Y * 19349663 ^ tick * 83492791);
                var material = new ShaderMaterial { Shader = AuraShader };
                material.SetShaderParameter("aura_seed", (float)(seed & 65535));
                material.SetShaderParameter("tint", art.ManaColor(mana.Element));
                var light = new ColorRect { Material = material, MouseFilter = MouseFilterEnum.Ignore };
                AddChild(light);
                lights.Add(mana, light);
            }
            Align(GetParent<ObserverBackpackView>().Grid);
        }
        SetPhase();
    }

    // 格心图标和底下的雾光共用本方当前批的受光强度，不从全局行号推断。
    internal void SetScanLight(ManaSnapshot mana, float glow) =>
        ((ShaderMaterial)lights[mana].Material).SetShaderParameter("scan_light", glow);

    internal void Align(BackpackHexGrid grid)
    {
        foreach (var (mana, light) in lights)
        {
            var box = grid.Box(new(mana.X, mana.Y));
            light.Position = box.Position;
            light.Size = box.Size;
        }
    }

    /// <summary>切换主人时释放旧灵元的材质与显示相位。</summary>
    internal void Clear()
    {
        foreach (var light in lights.Values)
        {
            light.Hide();
            light.QueueFree();
        }
        lights.Clear();
        shown = null;
        clockTick = -1;
        fraction = 0;
        playing = false;
    }

    /// <summary>在连续两次逻辑提交之间平滑插值；暂停保留当前相位。</summary>
    public override void _Process(double delta)
    {
        if (!playing || fraction >= 1) return;
        fraction = Math.Min(1, fraction + (float)(delta * BattleObserverSession.TicksPerSecond * playbackSpeed));
        SetPhase();
    }

    private void SetPhase()
    {
        float seconds = (float)((clockTick + fraction) / BattleObserverSession.TicksPerSecond);
        foreach (var light in lights.Values)
            ((ShaderMaterial)light.Material).SetShaderParameter("playback_seconds", seconds);
    }
}
