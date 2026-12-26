using System.Diagnostics;
using Flipside.Content;
using Flipside.Game;
using WindEngine.Audio;
using WindEngine.Audio.Playback;
using WindEngine;
using WindEngine.Resources;
using WindEngine.Resources.Loading;

namespace Flipside.Client.Presentation;

/// <summary>Named music and sound effects in the mounted game content catalog.</summary>
public sealed class AssetAudio : IDisposable
{
    private readonly ResourceManager resources;
    private readonly AudioService? service;
    private readonly Dictionary<ResourceId, ResourceLease<SoundClip>> sounds = [];
    private readonly List<SoundInstance> voices = [];
    private RacePreload? trackSounds;
    private ResourceLease<MusicTrack>? music;
    private ResourceId musicId;
    private bool musicLoops;
    private bool disposed;

    internal AssetAudio(ResourceManager resources, AudioService? service)
    {
        this.resources = resources;
        this.service = service;
    }

    public void SetSoundVolume(double volume)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (service is not null)
        {
            service.SoundVolume = Normalize(volume);
        }
    }

    public void SetMusicVolume(double volume)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (service is not null) service.MusicVolume = Normalize(volume);
    }

    private static readonly string[] StartCues = [nameof(FlipsideResources.SoundCountdown), nameof(FlipsideResources.SoundGo)];

    internal void PrepareOpening(RacePreload preload, bool enableMusic, bool enableSound)
    {
        if (service is null) return;
        if (enableMusic && resources.TryGet<MusicTrack>(AssetBank.Id(nameof(FlipsideResources.MusicRace)), out var track))
            preload.Add(track, ResourceLoadPriority.Normal);
        if (enableSound)
            foreach (var cue in StartCues)
                if (resources.TryGet<SoundClip>(AssetBank.Id(cue), out var clip))
                    preload.Add(clip, ResourceLoadPriority.Normal);
    }

    internal void KeepStartCues()
    {
        if (service is null) return;
        foreach (var cue in StartCues)
            if (resources.TryGet<SoundClip>(AssetBank.Id(cue), out var clip) && clip.CaptureResidency().IsLoaded)
                GetSound(clip.Id);
    }

    internal void BeginTrackSounds(RaceSession? session)
    {
        StopTrackSounds();
        if (service is null || session is not { InCountdown: true }) return;
        foreach (string cue in session.TrackSounds())
        {
            var id = AssetBank.Id(cue);
            if (sounds.ContainsKey(id) || !resources.TryGet<SoundClip>(id, out var clip)) continue;
            trackSounds ??= new RacePreload();
            trackSounds.Add(clip, ResourceLoadPriority.Background);
        }
    }

    internal void AdvanceTrackSounds(bool inCountdown)
    {
        if (trackSounds is null || trackSounds.IsComplete) return;
        if (!inCountdown)
        {
            // Over-budget preloads may have stayed paused for the whole countdown.
            StopTrackSounds();
            return;
        }
        try
        {
            // Keep the warm leases only for this race. Actual playback takes its
            // own lease through GetSound, as it would on a cold cache.
            trackSounds.Advance();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException)
        {
            Trace.TraceWarning("Skipping optional track audio preload. " + error.Message);
            StopTrackSounds();
        }
    }

    internal void StopTrackSounds()
    {
        var previous = trackSounds;
        trackSounds = null;
        previous?.Dispose();
    }

    private SoundClip? GetSound(ResourceId id)
    {
        if (!sounds.TryGetValue(id, out var clip))
        {
            if (!resources.TryGet<SoundClip>(id, out var resource)) return null;
            clip = resource.Load();
            sounds.Add(id, clip);
        }
        return clip.Value;
    }

    public bool PlaySound(string cue, double volume = 1)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (service is null || GetSound(AssetBank.Id(cue)) is not { } clip)
        {
            return false;
        }

        bool startCue = Array.IndexOf(StartCues, cue) >= 0;
        // Reserve ordinary voices up front. Only the mixer can choose a lower
        // priority, auto-releasing voice to replace when Play starts a cue.
        var voice = startCue ? clip.CreateReusableInstance() : clip.CreateInstance();
        voices.RemoveAll(static voice => voice.IsReleased());
        if (voice is null)
        {
            return false;
        }
        if (startCue)
            voice.Priority = 1;
        voice.SetVolume(Normalize(volume));
        if (!voice.Play(looping: false, autoRelease: true))
        {
            voice.Release();
            return false;
        }
        voices.Add(voice);
        return true;
    }

    /// <summary>Start a named track and keep an already playing track in sync with the scene.</summary>
    public bool PlayMusic(string cue, bool loop = true)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (service is null) return false;
        var id = AssetBank.Id(cue);
        if (music is not null && id == musicId)
        {
            if (musicLoops != loop || !(music.Value.IsPlaying || music.Value.IsPaused))
            {
                music.Value.Play(loop);
                musicLoops = loop;
            }
            return true;
        }

        if (!resources.TryGet<MusicTrack>(id, out var track)) return false;
        var next = track.Load();
        try
        {
            ReleaseMusic();
            next.Value.Play(loop);
        }
        catch (Exception error)
        {
            throw DisposalBatch.Preserve(error, next.Dispose);
        }
        music = next;
        musicId = id;
        musicLoops = loop;
        return true;
    }

    public void StopMusic()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ReleaseMusic();
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        var cleanup = new DisposalBatch();
        cleanup.Run(StopTrackSounds);
        cleanup.Run(ReleaseMusic);
        foreach (var voice in voices)
        {
            cleanup.Run(voice.Release);
        }
        voices.Clear();
        foreach (var sound in sounds.Values)
        {
            cleanup.Dispose(sound);
        }
        sounds.Clear();
        cleanup.ThrowIfFailed("Failed to release scene audio.");
    }

    private void ReleaseMusic()
    {
        var previous = music;
        music = null;
        if (previous is not null)
        {
            var cleanup = new DisposalBatch();
            cleanup.Run(() => previous.Value.Stop());
            cleanup.Dispose(previous);
            cleanup.ThrowIfFailed("Failed to stop scene music.");
        }
    }

    private static double Normalize(double volume) => double.IsNaN(volume) ? 0 : Math.Clamp(volume, 0, 1);
}
