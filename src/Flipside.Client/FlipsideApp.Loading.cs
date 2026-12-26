using System.Diagnostics;
using Flipside.Client.Presentation;
using Flipside.Content;
using Flipside.Game;
using Flipside.Network;
using WindEngine.Graphics.Rendering;
using WindEngine.Resources;
using WindEngine.Resources.Loading;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    private RaceLoad? pendingRaceLoad;
    private Task? retiredRaceBuild;
    private RacePreload? raceOpening;

    private bool IsLoadingLocalRace => pendingRaceLoad is { Peer: null };

    private static ScreenItem? LocalLoadItem(string name) =>
        name is "single" or "double" or "paused" or "complete" or "failed" or "p1win" or "p2win"
            ? new ScreenItem("", 275, 200, Key: "race-loading", NativeLabel: true)
            : null;

    private void UpdateLoadProgress()
    {
        // Keep short local loads within the existing transition. The constructor
        // has no measurable work units, so only show a percentage for assets.
        if (pendingRaceLoad is not { } request || ++request.LoadTicks < LockstepClient.TickRate / 5)
            return;
        int percent = raceOpening?.Percent ?? -1;
        if (request.DisplayedPercent == percent) return;
        request.DisplayedPercent = percent;
        request.Label = percent < 0
            ? onlineStrings["connection.loading"]
            : onlineStrings.Format("connection.assets", percent);
        if (lobby.IsVisible)
            lobby.SetConnectionStatus(request.Label, busy: true);
        else
            menus.Refresh();
    }

    private void StartRace(
        int selected,
        bool multiplayer,
        uint seed = 1,
        int laps = DefaultLaps,
        bool resetScore = false
    )
    {
        CancelRaceLoad();
        assets.Audio.StopTrackSounds();
#if FLIPSIDE_SWITCH_REPLAY
        seed = 37; // Track 1 two-player fixture
#endif
        pendingRaceLoad = new RaceLoad(selected, multiplayer, seed, laps, resetScore);
    }

    private bool HandleLocalRaceLoadAction(string action)
    {
        bool loading = IsLoadingLocalRace;
        bool fadingToRace = transitionTarget is "next" or "restart"
            || transitionTarget?.StartsWith("level:", StringComparison.Ordinal) == true;
        if (!loading && !fadingToRace)
            return false;

        if (action is "back" or "title" or "end" or "levels" or "leave" or "exit" or "resume" or "pause")
        {
            CancelRaceLoad();
            transitionTarget = null;
            transitionFrame = -1;
            Activate(action);
            menus.Refresh();
            return true;
        }

        if (loading && (action is "music" or "sound"))
            Activate(action);
        return loading;
    }

    private void UpdateLocalRaceLoad()
    {
        if (pendingRaceLoad is not { Peer: null } request
            || !TryCompleteRaceLoad(request, out var ready, out var error))
            return;

        if (ready is null)
        {
            transitionFrame = -1;
            transitionTarget = null;
            menus.Refresh();
            _ = ReportRaceLoadErrorAsync(error!);
            return;
        }

        track = request.Track;
        localMultiplayer = request.Multiplayer;
        if (request.ResetScore)
            totalScore = 0;
        StopDemo();
        lobby.Hide();
        ReplaceRace(ready);
        ResetRaceInput();
        ShowScreen("race");
        PlayMusic(nameof(FlipsideResources.MusicRace));
    }

    private bool TryCompleteRaceLoad(RaceLoad request, out RaceSession? ready, out Exception? error)
    {
        ready = null;
        error = null;

        // A retired constructor cannot be interrupted. Wait without blocking the UI or spawning
        // another one, and coalesce intervening requests to the last one.
        if (retiredRaceBuild is { IsCompleted: false })
            return false;
        retiredRaceBuild = null;

        if (OperatingSystem.IsBrowser())
        {
            // Single-threaded Web still gets a paint with the current transition or lobby
            // before it has to run the constructor on the host thread.
            if (!request.BrowserFrameReached)
            {
                if (!request.BrowserFrameQueued)
                    request.BrowserFrameQueued = Loop.TryPost(() => request.BrowserFrameReached = true);
                return false;
            }
        }
        else
        {
            request.Worker ??= Task.Run(request.Construct);
            if (!request.Worker.IsCompleted)
                return false;
        }

        try
        {
            request.Worker ??= Task.FromResult(request.Construct());
            RaceSession session = request.Worker.GetAwaiter().GetResult();
            if (raceOpening is null)
            {
                raceOpening = new RacePreload();
                assets.Audio.PrepareOpening(raceOpening, musicEnabled, soundEnabled);
                if (EnableRaceGpuEffects && Render.SupportsRenderEffects && Render.RenderDevice.SupportsRenderEffects &&
                    Resources.TryGet<RenderEffectDefinition>(AssetBank.Id(nameof(FlipsideResources.RaceSpriteEffects)), out var effects))
                    raceOpening.Add(effects, ResourceLoadPriority.High);
            }
            if (request.PreparedViewport != viewport)
            {
                renderer.PrepareOpening(raceOpening, session, viewport);
                request.PreparedViewport = viewport;
            }
            if (!raceOpening.Advance())
                return false;

            // The first draw and PlayMusic take normal leases. Countdown cues
            // start later, so retain them in the ordinary sound cache now.
            assets.Audio.KeepStartCues();
            pendingRaceLoad = null;
            ready = session;
        }
        catch (Exception failure)
        {
            error = failure;
            CancelRaceLoad();
        }

        return true;
    }

    private void CancelRaceLoad()
    {
        ReleaseRaceOpening();
        var work = pendingRaceLoad?.Worker;
        pendingRaceLoad = null;
        if (work is null)
            return;

        retiredRaceBuild = work.ContinueWith(
            static completed =>
            {
                if (completed.IsCompletedSuccessfully)
                {
                    try
                    {
                        completed.Result.Dispose();
                    }
                    catch (Exception error)
                    {
                        Trace.TraceWarning("Could not release the canceled race. " + error);
                    }
                }
                else
                    _ = completed.Exception;
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    private void ReleaseRaceOpening()
    {
        var opening = raceOpening;
        raceOpening = null;
        opening?.Dispose();
    }

    private async Task ReportRaceLoadErrorAsync(Exception error)
    {
        Trace.TraceError("Could not load the race. " + error);
        try
        {
            await Interaction.ShowExceptionAsync("Could not load the race", error).ConfigureAwait(false);
        }
        catch (Exception presentationError)
        {
            Trace.TraceWarning("Could not display the race load error. " + presentationError);
        }
    }

    private sealed class RaceLoad(
        int track,
        bool multiplayer,
        uint seed,
        int laps,
        bool resetScore = false,
        LockstepClient? peer = null
    )
    {
        public int Track { get; } = track;
        public bool Multiplayer { get; } = multiplayer;
        public bool ResetScore { get; } = resetScore;
        public LockstepClient? Peer { get; } = peer;
        public Task<RaceSession>? Worker { get; set; }
        public GameViewport? PreparedViewport { get; set; }
        public int LoadTicks { get; set; }
        public int? DisplayedPercent { get; set; }
        public string? Label { get; set; }
        public bool BrowserFrameQueued { get; set; }
        public bool BrowserFrameReached { get; set; }

        public RaceSession Construct() => new(RaceSetup.TrackNumber(Track), Multiplayer, seed, laps: laps);
    }
}
