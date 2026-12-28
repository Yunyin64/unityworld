using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xianxia.Client.Battle;
using static Xianxia.Client.UI.ObserverWidgets;

namespace Xianxia.Client.UI;

/// <summary>独立验收驱动：通过真实 GUI 命中路径操作，截图与连续帧不进入产品会话类。</summary>
internal sealed class ObserverVerificationDriver
{
    private readonly BattleObserverView _view;
    private readonly BattleObserverSession _session;
    private readonly BattlePresentationPlayer _player;
    private readonly ObserverBattleLayout _layout;
    private readonly ObserverSessionOutput _output;
    private bool _captureBusy, _finishedVerification, _capturedMotion;
    private int _verifyStage;
    private double _pauseWait;
    private readonly string _pauseSnapshot;
    private readonly HashSet<int> _captured = new();
    private readonly HashSet<string> _capturedEffects = new();
    private string _verifyDir => _output.VerifyDirectory;
    private string _verifyMode => _output.VerifyMode;
    private int _runIndex => _output.RunIndex;
    private int _restartCount => _output.Restarts;
    private Control _canvas => _layout.Canvas;
    private ObserverArtCatalog _art => _layout.Art;
    private ObserverBackpackView[] _packs => _layout.Packs;
    private Button _step => _layout.Step;
    private Button _play => _layout.Play;
    private Button _pause => _layout.Pause;
    private Button _restart => _layout.Restart;
    private Button _expandLog => _layout.Log.ExpandButton;
    private Button _closeLog => _layout.Log.CloseButton;

    public ObserverVerificationDriver(BattleObserverView view, BattleObserverSession session, BattlePresentationPlayer player, ObserverBattleLayout layout, ObserverSessionOutput output)
    {
        _view = view; _session = session; _player = player; _layout = layout; _output = output;
        _pauseSnapshot = BattleJson.SerializeSnapshot(session.CurrentSnapshot);
    }

    public void Update(double delta)
    {
        if (_verifyDir.Length == 0 || _captureBusy || _finishedVerification) return;
        if (_verifyStage > 0 && _runIndex == 0 && _verifyMode == "auto")
        {
            if (_player.ActiveCues.Any(c => c.DepartureId != null) && _capturedEffects.Add("FinalDefeat"))
            {
                _ = CapturePresentation("FinalDefeat", true);
                return;
            }
            var cue = _player.ActiveCues.FirstOrDefault(c => !_capturedEffects.Contains(c.Event.Kind.ToString()) ||
                BattlePresentationPlayer.IsDirectStrike(c.Event) && !_capturedEffects.Contains("DirectStrike"));
            if (cue != null)
            {
                string kind = cue.Event.Kind.ToString();
                bool firstOfKind = _capturedEffects.Add(kind);
                if (BattlePresentationPlayer.IsDirectStrike(cue.Event)) _capturedEffects.Add("DirectStrike");
                _ = CapturePresentation(firstOfKind ? kind : "DirectStrike", cue.Exchange != null);
                return;
            }
        }
        VerifyFrame(delta);
    }

    private SceneTree GetTree() => _view.GetTree();
    private Viewport GetViewport() => _view.GetViewport();
    private SignalAwaiter ToSignal(GodotObject source, StringName signal) => _view.ToSignal(source, signal);
    private async void VerifyFrame(double delta)
    {
        try
        {
            if (_session.Diagnostic != null) throw new InvalidOperationException(_session.Diagnostic);
            if (_verifyMode == "speed")
            {
                _finishedVerification = true;
                string result = await VerifyPlaybackSpeeds(_layout, _session, () => _player.PresentationSeconds);
                await Capture("speed");
                File.WriteAllText(Path.Combine(_verifyDir, "speed-result.txt"), result);
                GD.Print(result);
                _view.StopForVerification();
                GetTree().Quit();
                return;
            }
            if (_verifyStage == 0)
            {
                _pauseWait += delta;
                if (_pauseWait < 1) return;
                if (_pauseSnapshot != BattleJson.SerializeSnapshot(_session.CurrentSnapshot)) throw new InvalidOperationException("暂停等待时状态发生变化。");
                await Capture("initial");
                Click(_expandLog);
                if (!_layout.Log.IsExpanded) throw new InvalidOperationException("展开战报按钮未命中。");
                await Capture("expanded-log");
                Click(_closeLog);
                if (_layout.Log.IsExpanded || _pauseSnapshot != BattleJson.SerializeSnapshot(_session.CurrentSnapshot))
                    throw new InvalidOperationException("战报收起失败或展开过程改变战斗状态。");
                Click(_step);
                if (_session.CurrentSnapshot.Tick != 1 || _session.IsPlaying) throw new InvalidOperationException("单步按钮未恰好推进一个 Tick。");
                Click(_play);
                Click(_pause);
                if (_session.IsPlaying) throw new InvalidOperationException("暂停按钮未停止播放。");
                File.WriteAllText(Path.Combine(_verifyDir, $"controls-{_verifyMode}-{_runIndex}.txt"), "PASS: paused 1s, world/battle unchanged; viewport mouse press/release hit testing: expanded log opens/closes without state changes; Step +1 Tick; Play/Pause works. Input is synthetic, routed through Godot GUI (not direct Pressed signal).\n");
                _verifyStage = 1;
                if (_verifyMode == "auto") Click(_play);
                return;
            }
            int tick = _session.CurrentSnapshot.Tick;
            if (_verifyMode == "scan")
            {
                // 真实按钮逐步走到选定的批中与轮界，暂停时等光线抵达已提交进度。
                if (tick is 5 or 10 or 15 or 19 or 20 or 21 or 25 or 29 or 30 or 35 or 40 or 45 or 55 or 60)
                {
                    _captureBusy = true;
                    var frozen = _session.CurrentSnapshot;
                    await ToSignal(GetTree().CreateTimer(.15), SceneTreeTimer.SignalName.Timeout);
                    while (!_player.IsIdle)
                    {
                        if (_player.IsHoldingImpact && _captured.Add(tick))
                        {
                            await Capture($"action-{tick}");
                            _captureBusy = true;
                        }
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    }
                    if (_session.CurrentSnapshot != frozen || _session.IsPlaying)
                        throw new InvalidOperationException("暂停期间逻辑时钟发生变化。");
                    foreach (var pack in _packs.Where(p => p.NpcId.HasValue))
                    {
                        var clock = frozen.Participants.Single(p => p.Id == pack.NpcId).Backpack;
                        float expected = (clock.BatchIndex + (float)(clock.ScanProgress / frozen.TicksPerBatch)) / clock.BatchCount;
                        if (Math.Abs(pack.ScanLineFraction - expected) > .0001f)
                            throw new InvalidOperationException($"Tick {tick} 的扫光偏离已提交批次。");
                    }
                    await Capture($"tick-{tick:D4}");
                }
                if (tick >= 60 || _session.CurrentSnapshot.IsFinished)
                {
                    _finishedVerification = true;
                    _output.Flush();
                    GD.Print($"OBSERVER_SCAN_OK ticks={tick} viewport={GetViewport().GetVisibleRect().Size}");
                    _view.StopForVerification();
                    GetTree().Quit();
                }
                else Click(_step);
                return;
            }
            if (_session.CurrentSnapshot.IsFinished && _player.IsIdle)
            {
                if (!_layout.Log.VisibleRecords.SequenceEqual(_session.Records))
                    throw new InvalidOperationException("独立窗口收尾后战报有遗漏或乱序。");
                _finishedVerification = true;
                await Capture("result");
                if (_runIndex == 0) await CaptureAssetGallery();
                File.WriteAllText(Path.Combine(_verifyDir, $"godot-{_verifyMode}-{_runIndex}.result.json"), BattleJson.SerializeSnapshot(_session.CurrentSnapshot));
                _output.Flush();
                GD.Print($"OBSERVER_VERIFY_OK mode={_verifyMode} run={_runIndex} ticks={tick}");
                if (_restartCount > 0) { _view.RestartObserver(true); }
                else { _view.StopForVerification(); GetTree().Quit(); }
                return;
            }
            if (_runIndex == 0 && _verifyMode == "auto" && tick >= 71 && !_capturedMotion)
            {
                _capturedMotion = true;
                await CaptureMotion();
            }
            if (_runIndex == 0 && new[] { 9, 10, 11, 29, 30, 31, 40, 60, 70, 71, 100, 315, 400, 500 }.Contains(tick) && _captured.Add(tick))
                await Capture("tick-" + tick.ToString("D4"));
            if (_verifyMode == "step" && _player.IsIdle) Click(_step);
        }
        catch (Exception exception)
        {
            _finishedVerification = true;
            _view.ShowFailure(exception);
            File.WriteAllText(Path.Combine(_verifyDir, $"failure-{_verifyMode}-{_runIndex}.txt"), exception.ToString());
            GetTree().Quit(1);
        }
    }

    /// <summary>通过同一套 Godot 按钮验收独立会话和当前窗口后台的播放倍率。</summary>
    internal static async Task<string> VerifyPlaybackSpeeds(ObserverBattleLayout layout, IBattleObserverState session,
        Func<double> presentationSeconds)
    {
        var tree = layout.Canvas.GetTree();
        async Task WaitFor(Func<bool> condition)
        {
            ulong deadline = Time.GetTicksMsec() + 5000;
            while (!condition())
            {
                if (session.Diagnostic != null || Time.GetTicksMsec() >= deadline)
                    throw new InvalidOperationException(session.Diagnostic ?? "等待倍率验收的播放状态超时。");
                await layout.Canvas.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }
        }

        const double duration = .60;
        if (layout.PlaybackSpeed != 1 || session.IsPlaying)
            throw new InvalidOperationException("新观察窗口应暂停在默认 ×1。");
        string input = session.Case.ToJson();
        int stopped = session.CurrentSnapshot.Tick;
        Click(layout.Slower);
        var presentation = new List<double>();
        foreach (double speed in BattleObserverSession.PlaybackSpeeds)
        {
            if (layout.PlaybackSpeed != speed || layout.Slower.Disabled != (speed == .5) ||
                layout.Faster.Disabled != (speed == 3))
                throw new InvalidOperationException("倍率按钮未切换到预期档位。");
            double before = presentationSeconds();
            await layout.Canvas.ToSignal(tree.CreateTimer(duration), SceneTreeTimer.SignalName.Timeout);
            double change = presentationSeconds() - before;
            if (session.CurrentSnapshot.Tick != stopped || Math.Abs(change - duration * speed) > .18 * speed)
                throw new InvalidOperationException($"倍率 {speed} 的表现时钟不符。实际 {change:0.000} 秒。");
            presentation.Add(change);
            if (!layout.Faster.Disabled) Click(layout.Faster);
        }

        // 先测空闲表现时钟，再实际播放各档，避免验收时被事件积压的追赶速率影响。
        for (int index = BattleObserverSession.PlaybackSpeeds.Count - 1; index > 0; index--)
            Click(layout.Slower);
        var ticks = new List<int>();
        foreach (double speed in BattleObserverSession.PlaybackSpeeds)
        {
            Click(layout.Play);
            await WaitFor(() => session.IsPlaying && session.CanAdvance);
            int before = session.CurrentSnapshot.Tick;
            // 倍率按正常播放的时间验收。遇到特写，另查整个等待期间有没有多走一步。
            double running = 0;
            while (running < duration || session.WaitingForCloseUp)
            {
                if (session.WaitingForCloseUp)
                {
                    int held = session.CurrentSnapshot.Tick;
                    await WaitFor(() => !session.WaitingForCloseUp);
                    if (session.CurrentSnapshot.Tick != held)
                        throw new InvalidOperationException($"特写期间越过了 Tick {held}。");
                    continue;
                }
                await layout.Canvas.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                running += layout.Canvas.GetProcessDeltaTime();
            }
            Click(layout.Pause);
            await WaitFor(() => !session.IsPlaying && session.CanAdvance);
            int change = session.CurrentSnapshot.Tick - before;
            if (Math.Abs(change - running * speed * BattleObserverSession.TicksPerSecond) > 2 ||
                ticks.Count > 0 && change <= ticks[^1])
                throw new InvalidOperationException($"倍率 {speed} 的逻辑推进不符。实际推进 {change} Tick。");
            ticks.Add(change);
            if (!layout.Faster.Disabled) Click(layout.Faster);
        }

        int beforeStep = session.CurrentSnapshot.Tick;
        Click(layout.Step);
        await WaitFor(() => session.CurrentSnapshot.Tick > beforeStep && session.CanAdvance);
        if (session.CurrentSnapshot.Tick != beforeStep + 1 || session.IsPlaying || session.Case.ToJson() != input)
            throw new InvalidOperationException("×3 单步应只推进一个 Tick，回放输入应保持一致。");
        return $"BATTLE_SPEED_OK default=1 rates=0.5,1,2,3 ticks={string.Join(",", ticks)} " +
            $"presentationSeconds={string.Join(",", presentation.Select(seconds => seconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)))} step=1";
    }

    private async Task Capture(string name)
    {
        _captureBusy = true;
        try
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            string path = Path.Combine(_verifyDir, $"{_verifyMode}-{_runIndex}-{name}.png");
            var error = GetViewport().GetTexture().GetImage().SavePng(path);
            if (error != Error.Ok) throw new IOException($"截图失败：{error} {path}");
        }
        finally { _captureBusy = false; }
    }

    private async Task CaptureMotion()
    {
        _captureBusy = true;
        try
        {
            var images = new List<Godot.Image>();
            var metadata = new List<string>();
            for (int frame = 0; frame < 18; frame++)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                images.Add(GetViewport().GetTexture().GetImage());
                metadata.Add(JsonSerializer.Serialize(new { frame, tick = _session.CurrentSnapshot.Tick, left = _packs[0].ScanLineFraction, right = _packs[1].ScanLineFraction, playing = _session.IsPlaying }));
            }
            Click(_pause);
            var frozen = BattleJson.SerializeSnapshot(_session.CurrentSnapshot);
            while (!_player.IsIdle) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            for (int settle = 0; settle < 12; settle++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            float left = _packs[0].ScanLineFraction, right = _packs[1].ScanLineFraction;
            // 播放时只取帧；暂停后压缩 PNG，避免截图编码拖慢被验收的动画。
            for (int frame = 0; frame < images.Count; frame++)
            {
                var error = images[frame].SavePng(Path.Combine(_verifyDir, $"scan-motion-{frame:D2}.png"));
                images[frame].Dispose();
                if (error != Error.Ok) throw new IOException("扫描连续帧保存失败：" + error);
            }
            File.WriteAllLines(Path.Combine(_verifyDir, "scan-motion.jsonl"), metadata);
            for (int frame = 0; frame < 8; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (frozen != BattleJson.SerializeSnapshot(_session.CurrentSnapshot) || left != _packs[0].ScanLineFraction || right != _packs[1].ScanLineFraction)
                throw new InvalidOperationException("播放后暂停未冻结快照/光线。");
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(_verifyDir, "scan-paused.png"));
            Click(_play);
        }
        finally { _captureBusy = false; }
    }

    private async Task CaptureAssetGallery()
    {
        var gallery = new Control { Position = new Vector2(70, 110), Size = new Vector2(1460, 740) };
        _canvas.AddChild(gallery);
        Panel(gallery, new Rect2(0, 0, 1460, 740), GameBootstrap.Assets.UiStyle("panel"));
        Text(gallery, "素材核验 · 静态容器预览（非战斗实例）", new Rect2(28, 16, 1400, 40), 26, Ink);
        // 使用实际卡图映射，项目和发布包都能检查同一批外部资源。
        using var manifest = JsonDocument.Parse(Godot.FileAccess.GetFileAsString("res://assets/presentation/card_visuals.json"));
        var items = manifest.RootElement.GetProperty("cards").EnumerateObject();
        int index = 0;
        foreach (var item in items)
        {
            string id = item.Name;
            var definition = UnityWorld.Game.Data.CardDefineMgr.Instance.Get(id);
            int cells = Math.Max(1, definition?.GetShape().Count ?? 1);
            var origin = new Vector2(30 + (index % 6) * 237, 80 + (index / 6) * 210);
            var size = new Vector2(86 * Math.Min(cells, 2), 86);
            Panel(gallery, new Rect2(origin, size), GameBootstrap.Assets.UiStyle("workspace"));
            var image = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Texture = _art.Card(id), Position = origin + new Vector2(5, 5), Size = size - new Vector2(10, 10), StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore };
            gallery.AddChild(image);
            Text(gallery, ObserverArtCatalog.CardName(definition?.DisplayName, id) + $" · {cells} 格", new Rect2(origin + new Vector2(0, 94), new Vector2(230, 28)), 18, Ink);
            Text(gallery, id, new Rect2(origin + new Vector2(0, 125), new Vector2(230, 25)), 14, Muted);
            index++;
        }
        index = 0;
        foreach (string element in new[] { "Jin", "Mu", "Shui", "Huo", "Tu" })
        {
            var origin = new Vector2(70 + index++ * 275, 560);
            gallery.AddChild(new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Texture = _art.Mana(element), Position = origin, Size = new Vector2(90, 90), StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
            Text(gallery, ObserverArtCatalog.ElementName(element) + "灵元", new Rect2(origin + new Vector2(0, 96), new Vector2(200, 30)), 18, Ink);
        }
        await Capture("asset-gallery");
        gallery.QueueFree();
    }

    internal static void Click(Button button)
    {
        // 使用 Godot 真实 GUI 命中路径，避免直接发 Pressed 绕过遮挡与坐标检查。
        var viewport = button.GetViewport();
        var point = button.GetGlobalRect().GetCenter();
        viewport.PushInput(new InputEventMouseMotion { Position = point, GlobalPosition = point }, true);
        viewport.PushInput(new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left, Pressed = true }, true);
        viewport.PushInput(new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left, Pressed = false }, true);
    }

    private async Task CapturePresentation(string kind, bool followStage)
    {
        _captureBusy = true;
        var images = new List<Godot.Image>();
        bool wasPlaying = false;
        using var capture = followStage ? new AudioEffectCapture { BufferLength = .5f } : null;
        var audio = new List<Vector2>();
        int bus = AudioServer.GetBusIndex("Master");
        int effectIndex = capture != null && bus >= 0 ? AudioServer.GetBusEffectCount(bus) : -1;
        try
        {
            if (effectIndex >= 0) AudioServer.AddBusEffect(bus, capture!, effectIndex);
            var metadata = new List<string>();
            var stage = _layout.Stage;
            var arena = _canvas.GetNode<TextureRect>("Arena");
            ulong started = Time.GetTicksUsec(), nextSample = started;
            long? previousShot = null;
            while (images.Count < (followStage ? 120 : 24))
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                int available = capture?.GetFramesAvailable() ?? 0;
                if (available > 0) audio.AddRange(capture!.GetBuffer(available));
                var shot = followStage ? _player.ActiveCues.FirstOrDefault(c => c.IsCloseUp) ??
                    _player.ActiveCues.FirstOrDefault(c => c.Exchange != null) : null;
                bool sceneEnded = followStage && (shot == null ||
                    previousShot.HasValue && previousShot != shot.Event.Sequence && !shot.StartsOnStage);
                ulong now = Time.GetTicksUsec();
                if (followStage && !sceneEnded && now < nextSample) continue;
                // 连续采样到交手收招落稳，以便对照实际站位和技能提示。
                nextSample = Math.Max(nextSample + 33_333, now);
                if (shot != null) previousShot = shot.Event.Sequence;
                int frame = images.Count;
                images.Add(GetViewport().GetTexture().GetImage());
                metadata.Add(JsonSerializer.Serialize(new
                {
                    frame, elapsedMs = (now - started) / 1000.0, tick = _session.CurrentSnapshot.Tick, displayTick = _player.DisplaySnapshot.Tick,
                    playing = _session.IsPlaying,
                    scan = _packs.Select((pack, i) => new { side = i, pack.NpcId, line = pack.ScanLineFraction,
                        core = _session.CurrentSnapshot.Participants.FirstOrDefault(npc => npc.Id == pack.NpcId)?.Backpack }),
                    active = _player.ActiveCues.Select(c => new { c.Event.Sequence, kind = c.Event.Kind.ToString(), c.Progress,
                        c.StartsOnStage, c.ContinuesOnStage, c.IsCloseUp, c.Event }),
                    stage = new { zoom = arena.Scale.X, sceneEnded, holding = _player.IsHoldingApproach, holdingImpact = _player.IsHoldingImpact,
                        backpackOpacity = stage.BackpackOpacity, cardOpacity = stage.ContestCardsOpacity, readoutY = stage.ContestReadoutAt.Y,
                        sounds = stage.SoundHistory, centerLine = stage.CenterLine, focusOpponent = stage.FocusOpponentId,
                        actors = _player.DisplaySnapshot.Participants.Where(npc => stage.IndexOf(npc.Id) >= 0).Select(npc =>
                    {
                        int side = stage.IndexOf(npc.Id);
                        var foot = stage.FootAt(side);
                        var ground = stage.GroundFeet?.GetValueOrDefault(npc.Id);
                        return new { npc.Id, npc.Team, npc.Status, x = foot.X, y = foot.Y, groundX = ground?.X, groundY = ground?.Y, pose = stage.PoseAt(side),
                            alpha = stage.AlphaAt(side), height = stage.HeightAt(side) };
                    }) },
                    pending = Enumerable.Range(0, 2).Select(side => new
                    {
                        card = _layout.Pending.Card(side),
                        flight = _layout.Pending.Flight(side)?.Progress,
                        readyAt = stage.ReadyCardBounds(side).GetCenter().X
                    }),
                    display = _player.DisplaySnapshot
                }, BattleJson.Options));
                if (sceneEnded) break;
            }
            wasPlaying = _session.IsPlaying;
            _session.Pause();
            for (int frame = 0; frame < images.Count; frame++)
            {
                var error = images[frame].SavePng(Path.Combine(_verifyDir, $"presentation-{kind}-{frame:D2}.png"));
                if (error != Error.Ok) throw new IOException("战斗连续帧保存失败：" + error);
            }
            File.WriteAllLines(Path.Combine(_verifyDir, $"presentation-{kind}.jsonl"), metadata);
            if (audio.Count > 0)
                SavePresentationAudio(audio, Path.Combine(_verifyDir, $"presentation-{kind}.wav"));
        }
        catch (Exception exception)
        {
            _finishedVerification = true;
            _view.ShowFailure(exception);
            GetTree().Quit(1);
        }
        finally
        {
            if (effectIndex >= 0) AudioServer.RemoveBusEffect(bus, effectIndex);
            foreach (var image in images) image.Dispose();
            if (wasPlaying && !_finishedVerification) _session.Play();
            _captureBusy = false;
        }
    }

    private static void SavePresentationAudio(IReadOnlyList<Vector2> samples, string path)
    {
        var data = new byte[samples.Count * 4];
        for (int frame = 0; frame < samples.Count; frame++)
        {
            var sample = samples[frame];
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(frame * 4, 2),
                (short)(Mathf.Clamp(sample.X, -1, 1) * short.MaxValue));
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(frame * 4 + 2, 2),
                (short)(Mathf.Clamp(sample.Y, -1, 1) * short.MaxValue));
        }
        using var audio = new AudioStreamWav
        {
            Data = data,
            Stereo = true,
            MixRate = (int)AudioServer.GetMixRate(),
            Format = AudioStreamWav.FormatEnum.Format16Bits
        };
        var error = audio.SaveToWav(path);
        if (error != Error.Ok) throw new IOException($"战斗混音保存失败：{error}");
    }

    public static async Task CaptureFailure(BattleObserverView view, ObserverBattleLayout layout, string path, string message)
    {
        for (int i = 0; i < 30; i++) await view.ToSignal(view.GetTree(), SceneTree.SignalName.ProcessFrame);
        await view.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var error = view.GetViewport().GetTexture().GetImage().SavePng(path);
        File.WriteAllText(path + ".json", JsonSerializer.Serialize(new { error = message, displayed = layout.Status.Text,
            playDisabled = layout.Play.Disabled, stepDisabled = layout.Step.Disabled, capture = error.ToString() }));
        view.GetTree().Quit(error == Error.Ok && layout.Play.Disabled && layout.Step.Disabled && layout.Status.Text.StartsWith("观察器初始化/运行失败") ? 0 : 1);
    }
}
