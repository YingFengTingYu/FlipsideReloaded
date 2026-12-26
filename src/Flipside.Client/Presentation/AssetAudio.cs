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
    private readonly IReadOnlyDictionary<string, ResourceId> soundCues;
    private readonly IReadOnlyDictionary<string, ResourceId> musicCues;
    private readonly Dictionary<ResourceId, ResourceLease<SoundClip>> sounds = [];
    private readonly List<SoundInstance> voices = [];
    private ResourceLease<MusicTrack>? music;
    private ResourceId musicId;
    private bool musicLoops;
    private bool disposed;

    internal AssetAudio(ResourceManager resources, AudioService? service,
        IReadOnlyDictionary<string, ResourceId> soundCues, IReadOnlyDictionary<string, ResourceId> musicCues)
    {
        this.resources = resources;
        this.service = service;
        this.soundCues = soundCues;
        this.musicCues = musicCues;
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

    private static readonly string[] StartCues = ["threetwoone", "go"];

    internal void PrepareOpening(RacePreload preload, bool enableMusic, bool enableSound)
    {
        if (service is null) return;
        if (enableMusic && musicCues.TryGetValue("game", out var track))
            preload.Add(resources.Get<MusicTrack>(track), ResourceLoadPriority.Normal);
        if (enableSound)
            foreach (var cue in StartCues)
                if (soundCues.TryGetValue(cue, out var id))
                    preload.Add(resources.Get<SoundClip>(id), ResourceLoadPriority.Normal);
    }

    internal void KeepStartCues()
    {
        if (service is null) return;
        foreach (var cue in StartCues)
            if (soundCues.TryGetValue(cue, out var id) && resources.Get<SoundClip>(id).CaptureResidency().IsLoaded)
                GetSound(id);
    }

    private SoundClip GetSound(ResourceId id)
    {
        if (!sounds.TryGetValue(id, out var clip))
        {
            clip = resources.Get<SoundClip>(id).Load();
            sounds.Add(id, clip);
        }
        return clip.Value;
    }

    public bool PlaySound(string cue, double volume = 1)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (service is null || !soundCues.TryGetValue(cue, out var id))
        {
            return false;
        }

        var clip = GetSound(id);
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
        if (service is null || !musicCues.TryGetValue(cue, out var id))
        {
            return false;
        }
        if (music is not null && id == musicId)
        {
            if (musicLoops != loop || !(music.Value.IsPlaying || music.Value.IsPaused))
            {
                music.Value.Play(loop);
                musicLoops = loop;
            }
            return true;
        }

        var next = resources.Get<MusicTrack>(id).Load();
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
