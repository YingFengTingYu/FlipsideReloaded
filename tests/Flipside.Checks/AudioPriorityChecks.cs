using Flipside.Client.Presentation;
using WindEngine.Audio;
using WindEngine.Audio.Devices;
using WindEngine.Audio.Playback;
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
            Check(audio.PlayMusic("game"), "start preloaded race music");
        }
        var loaded = resources.CaptureResidency(AssetBank.PackageName);
        Check(loaded.Count(r => r.IsLoaded && r.Type == "wind.sound") == 2 &&
              loaded.Count(r => r.IsLoaded && r.Type == "wind.music") == 1 &&
              loaded.All(r => r.PreloadLeaseCount == 0), "retain two start cues and music after handoff");
        audio.StopMusic();

        foreach (string cue in new[] { "threetwoone", "go" })
        {
            Check(audio.PlaySound("laser", volume: 0), "fill the only channel with a silent effect");
            Check(!audio.PlaySound("accelerator"), "ordinary voices cannot replace peers");
            Check(audio.PlaySound(cue), cue + " must replace the low-priority effect");
            Check(!audio.PlaySound("laser") && !audio.PlaySound(cue), "protect active cue from lower or equal priorities");
            float[] samples = new float[44100 * 2 * 3];
            device.Direct!.MixInto(samples, samples.Length / 2);
            Check(samples.Any(sample => sample != 0), cue + " must reach the output");
        }

        var sound = loaded.First(r => r.IsLoaded && r.Type == "wind.sound");
        using var lease = resources.Get<SoundClip>(sound.Id).Load();
        using var protectedVoice = lease.Value.CreateReusableInstance();
        Check(protectedVoice.Play(looping: true, autoRelease: false), "reserve a non-releasing voice");
        Check(!audio.PlaySound("go") && protectedVoice.IsPlaying(), "keep non-releasing voices");
        protectedVoice.Release();
        Check(audio.PlaySound("go"), "play again after the channel becomes available");
        Console.WriteLine("PASS preloaded audio, countdown and go priority, equal and protected voices, PCM output and reuse.");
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
