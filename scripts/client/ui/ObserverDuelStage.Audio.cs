using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Domain;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

public partial class ObserverDuelStage
{
    /// <summary>舞台音效按挥击、射出、碰撞、格挡、命中、重击、闪避、结印、回场、败退排列。</summary>
    [Export] public AudioStream[] SoundEffects { get; set; } = Array.Empty<AudioStream>();

    private enum Sound { Sweep, Release, Clash, Block, Hit, Heavy, Evade, Seal, Return, Defeat }
    internal readonly record struct SoundStamp(long Sequence, string Name, float Progress, float Mark);
    private readonly AudioStreamPlayer[] _voices = new AudioStreamPlayer[4];
    private readonly Queue<SoundStamp> _soundHistory = new();
    private readonly Dictionary<PresentationCue, float> heard = new();
    private int _audioGeneration = -1;
    private int _voiceIndex;
    internal IEnumerable<SoundStamp> SoundHistory => _soundHistory;

    private void ConfigureAudio()
    {
        for (int index = 0; index < _voices.Length; index++)
        {
            var voice = new AudioStreamPlayer { VolumeDb = -8 };
            _voices[index] = voice;
            AddChild(voice);
        }
    }

    private void SyncAudio(int generation)
    {
        if (generation != _audioGeneration)
        {
            foreach (var voice in _voices) voice.Stop();
            _audioGeneration = generation;
            heard.Clear();
            _soundHistory.Clear();
        }
        var current = new HashSet<PresentationCue>(exchanges);
        foreach (var cue in exchanges)
        {
            var exchange = cue.Exchange!;
            var previous = heard.TryGetValue(cue, out float progress) ? (cue, progress) : default;
            var fact = cue.Event;
            float hitAt = cue.ContactProgress;
            bool ranged = fact.Damage?.DamageType == "SheJi" ||
                fact.Contest is { } contest && (contest.Left.ContestType == "SheJi" || contest.Right.ContestType == "SheJi");
            float windup = Math.Max(cue.ApproachProgress + .018f, hitAt - (ranged ? .10f : .155f));
            PlayCrossed(cue, previous, windup, ranged ? Sound.Release : Sound.Sweep);
            PlayCrossed(cue, previous, hitAt, ContactSound(fact, exchange));
            if (cue.Motion is { } motion && (Withdraws(motion.First) || Withdraws(motion.Second)))
                PlayCrossed(cue, previous, .93f, Sound.Return);
            heard[cue] = cue.Progress;
        }
        foreach (var cue in departures)
        {
            current.Add(cue);
            var previous = heard.TryGetValue(cue, out float progress) ? (cue, progress) : default;
            PlayCrossed(cue, previous, .32f, Sound.Defeat);
            heard[cue] = cue.Progress;
        }
        foreach (var entry in casts)
        {
            if (entry.Cue is not { } cast || !current.Add(cast)) continue;
            var previous = heard.TryGetValue(cast, out float progress) ? (cast, progress) : default;
            PlayCrossed(cast, previous, CastRelease, Sound.Seal);
            heard[cast] = cast.Progress;
        }
        foreach (var cue in heard.Keys.Where(cue => !current.Contains(cue)).ToArray()) heard.Remove(cue);
    }

    private static Sound ContactSound(StagePresentationEvent fact, DuelExchange exchange)
    {
        var hit = fact.Damage ?? exchange.ContestImpact;
        if (fact.Contest is { } contest)
        {
            if (Evades(exchange, contest.Left) || Evades(exchange, contest.Right)) return Sound.Evade;
            if (DuelExchange.Winner(contest)?.ContestType is "Block" or "Parry") return Sound.Block;
        }
        return hit switch
        {
            { HpDamage: 0, ShieldAbsorbed: > 0 } => Sound.Block,
            { HpDamage: > 0 } => HeavyHit(hit) ? Sound.Heavy : Sound.Hit,
            _ => Sound.Clash
        };
    }

    private void PlayCrossed(PresentationCue cue, (PresentationCue? Cue, float Progress) previous, float mark, Sound sound)
    {
        // 停帧不重复发声。快进跨过一整段时，只播距离当前画面足够近的音效。
        if (cue.Progress < mark || previous.Cue == cue && previous.Progress >= mark ||
            (cue.Progress - mark) * cue.Duration > .10) return;
        if (SoundEffects.ElementAtOrDefault((int)sound) is not { } stream) return;
        var voice = _voices[_voiceIndex];
        _voiceIndex = (_voiceIndex + 1) % _voices.Length;
        voice.Stream = stream;
        voice.Play();
        if (_soundHistory.Count >= 16) _soundHistory.Dequeue();
        _soundHistory.Enqueue(new SoundStamp(cue.Event.Sequence, sound.ToString(), cue.Progress, mark));
    }
}
