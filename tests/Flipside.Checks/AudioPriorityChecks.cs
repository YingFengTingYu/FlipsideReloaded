using Flipside.Client.Presentation;
using Flipside.Game;
using WindEngine.Audio;
using WindEngine.Audio.Devices;
using WindEngine.Audio.Playback;
using WindEngine.Graphics.Rendering;
using WindEngine.Resources;
using WindEngine.Resources.Loaders;

internal static class AudioPriorityChecks
{
    public static void Run()
    {
        var device = new Output();
        using var service = new AudioService(device, voiceLimit: 1);
        using var resources = new ResourceManager();
        resources.Register(new BinaryResourceLoader());
        resources.Register(new SoundResourceLoader(service));
        resources.Register(new MusicResourceLoader(service));
        using var bank = AssetBank.Open(resources, service);
        var audio = bank.Audio;
        Check(!audio.PlaySound("MissingSound") && !audio.PlayMusic("MissingMusic"), "ignore unknown audio IDs");
        Check(audio.PlayMusic("MusicMenu"), "play menu music by catalog ID");
        audio.StopMusic();
        foreach (var name in new[] { "SoundMtvIntro", "SoundNitromeIntro" })
        {
            using var intro = resources.Get<SoundClip>(AssetBank.Id(name)).Load();
        }
        using (var preload = new RacePreload())
        {
            audio.PrepareOpening(preload, true, true);
            for (int i = 0; !preload.Advance(); i++)
            {
                if (i >= 500) throw new TimeoutException("Race audio preload stalled.");
                resources.BeginPreloadFrame();
                Thread.Sleep(1);
            }
            audio.KeepStartCues();
            Check(audio.PlayMusic("MusicRace"), "start preloaded race music");
        }
        var loaded = resources.CaptureResidency(AssetBank.PackageName);
        Check(loaded.Where(r => r.IsLoaded && r.Type is "wind.sound" or "wind.music")
                  .Select(r => r.Id.Name).ToHashSet().SetEquals(["SoundCountdown", "SoundGo", "MusicRace"]) &&
              loaded.All(r => r.PreloadLeaseCount == 0), "retain two start cues and music after handoff");
        audio.StopMusic();
        CheckTrackPreload(resources, audio);

        foreach (string cue in new[] { "SoundCountdown", "SoundGo" })
        {
            Check(audio.PlaySound("SoundLaser", volume: 0), "fill the only channel with a silent effect");
            Check(!audio.PlaySound("SoundAccelerator"), "ordinary voices cannot replace peers");
            Check(audio.PlaySound(cue), cue + " must replace the low-priority effect");
            Check(!audio.PlaySound("SoundLaser") && !audio.PlaySound(cue), "protect active cue from lower or equal priorities");
            float[] samples = new float[44100 * 2 * 3];
            device.Direct!.MixInto(samples, samples.Length / 2);
            Check(samples.Any(sample => sample != 0), cue + " must reach the output");
        }

        var sound = loaded.First(r => r.IsLoaded && r.Type == "wind.sound");
        using var lease = resources.Get<SoundClip>(sound.Id).Load();
        using var protectedVoice = lease.Value.CreateReusableInstance();
        Check(protectedVoice.Play(looping: true, autoRelease: false), "reserve a non-releasing voice");
        Check(!audio.PlaySound("SoundGo") && protectedVoice.IsPlaying(), "keep non-releasing voices");
        protectedVoice.Release();
        Check(audio.PlaySound("SoundGo"), "play again after the channel becomes available");
        Console.WriteLine("PASS preloaded audio, countdown and go priority, equal and protected voices, PCM output and reuse.");
    }

    private static void CheckTrackPreload(ResourceManager resources, AssetAudio audio)
    {
        using var clear = new RaceSession(1, false);
        using var buttons = new RaceSession(10, true);
        using var force = new RaceSession(3, false);
        Check(clear.TrackSounds().Count == 0 && force.TrackSounds().SetEquals(["SoundForceBlock"]) &&
            buttons.TrackSounds().SetEquals(["SoundAccelerator", "SoundLaser", "SoundButtonOn", "SoundButtonOff"]), "track-specific sounds");
        int Loaded() => resources.CaptureResidency(AssetBank.PackageName).Count(r => r.IsLoaded && r.Type == "wind.sound");
        void Step()
        {
            resources.BeginPreloadFrame();
            audio.AdvanceTrackSounds(inCountdown: true);
        }
        resources.SetMemoryPressure(GraphicsMemoryPressure.OverBudget);
        audio.BeginTrackSounds(buttons);
        Step();
        Check(Loaded() == 2, "background sounds must pause under pressure");
        resources.SetMemoryPressure(GraphicsMemoryPressure.Normal);
        resources.PreloadFrameBudget = TimeSpan.FromTicks(1);
        Step();
        Check(Loaded() == 3, "resume only one sound within the shared frame budget");
        audio.BeginTrackSounds(force);
        Check(Loaded() == 2, "drop partial background loads on restart");
        Step();
        Check(Loaded() == 3, "prepare only the new track's force block cue");
        audio.BeginTrackSounds(buttons);
        for (int i = 0; i < 4; i++) Step();
        audio.AdvanceTrackSounds(inCountdown: false);
        Check(Loaded() == 6, "keep the completed background loads during the race");
        audio.StopTrackSounds();
        Check(Loaded() == 2, "drop unused background sounds on exit");
        audio.BeginTrackSounds(buttons);
        Step();
        audio.AdvanceTrackSounds(inCountdown: false);
        Check(Loaded() == 2, "cancel unfinished loads when driving starts");
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    private sealed class Output : IAudioDevice
    {
        public IPcmSource? Direct { get; private set; }
        public AudioFormat MixFormat => new(44100, 2);
        public void RegisterSource(IPcmSource source, AudioBus bus)
        {
            if (bus == AudioBus.Direct) Direct = source;
        }
        public void UnregisterSource(IPcmSource source, AudioBus bus)
        {
            if (source == Direct) Direct = null;
        }
        public void WithAudioLock(AudioBus bus, Action action) => action();
        public bool TryWithAudioLock(AudioBus bus, Action action) { action(); return true; }
        public void DiscardBufferedAudio(AudioBus bus) { }
        public void PumpAudio() { }
    }
}
