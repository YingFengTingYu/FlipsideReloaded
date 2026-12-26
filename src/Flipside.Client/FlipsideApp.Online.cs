using Flipside.Client.Presentation;
using Flipside.Content;
using Flipside.Game;
using Flipside.Network;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    private LockstepClient? connection;
    private OnlineRaceRequest? pendingConnection;
    private string roomCode = "";
    private RaceSession? preparedOnlineRace;
    private bool onlineResultShown;
    private RoomScore onlineScore;
    private (int Tick, uint Value)? pendingChecksum;
    private (int Tick, uint Value, int Winner)? pendingResult;

    private void QueueConnection(OnlineRaceRequest request) => pendingConnection = request;

    private void OpenLobby()
    {
        Disconnect();
        ReplaceRace(null);
        PrepareDemo();
        demo = true;
        menus.Hide();
        screen = "online";
        lobby.Show(track);
        PlayMusic(nameof(FlipsideResources.MusicMenu));
    }

    private void Connect(OnlineRaceRequest request)
    {
        Disconnect();
        try
        {
            RaceSetup? setup = request.HostTrack is byte chosen
                ? new RaceSetup((uint)Random.Shared.NextInt64((long)uint.MaxValue + 1), chosen, DefaultLaps)
                : null;
            if (setup is { ValidationError: not LockstepErrorCode.None } invalid)
            {
                lobby.SetConnectionStatus(onlineStrings[$"error.{invalid.ValidationError}"]);
                return;
            }
            connection = LockstepClient.Connect(request.Endpoint, request.RoomCode, setup);
            roomCode = request.RoomCode;
            RunWhenInactive = true;
        }
        catch (Exception error) when (error is ArgumentException or PlatformNotSupportedException)
        {
            lobby.SetConnectionStatus(onlineStrings.Format("connection.start-failed", error.Message));
        }
    }

    private bool UpdateOnline()
    {
        if (connection is not { } active) return false;
        switch (active.State)
        {
            case LockstepState.WaitingForOpponent:
                lobby.SetConnectionStatus(onlineStrings.Format("connection.waiting-for-opponent", roomCode), busy: true);
                break;
            case LockstepState.PreparingRace:
                if (onlineResultShown)
                {
                    onlineResultShown = false;
                    menus.Refresh();
                }
                PrepareOnlineRace(active);
                break;
            case LockstepState.Racing:
                if (preparedOnlineRace is { } prepared)
                {
                    preparedOnlineRace = null;
                    ReplaceRace(prepared);
                    ShowOnlineRace(active.Setup);
                }
                else if (screen == "online")
                {
                    ShowOnlineError(onlineStrings["connection.race-unavailable"]);
                    break;
                }
                UpdateOnlineRace(active);
                break;
            case LockstepState.Finished:
                if (!onlineResultShown)
                {
                    onlineResultShown = true;
                    onlineScore = active.Score;
                    FinishRace();
                }
                break;
            case LockstepState.Closed:
                var reason = active.ErrorCode == LockstepErrorCode.None ? LockstepErrorCode.RelayClosed : active.ErrorCode;
                ShowOnlineError(onlineStrings.Format($"error.{reason}", active.ErrorTick));
                break;
        }

        return true;
    }

    private void PrepareOnlineRace(LockstepClient active)
    {
        if (preparedOnlineRace is null)
        {
            if (pendingRaceLoad is null)
            {
                RaceSetup setup = active.Setup;
                pendingRaceLoad = new RaceLoad(setup.Track, true, setup.Seed, setup.Laps, peer: active);
                lobby.SetConnectionStatus(onlineStrings["connection.loading"], busy: true);
            }

            if (pendingRaceLoad.Peer != active
                || !TryCompleteRaceLoad(pendingRaceLoad, out var ready, out var error))
                return;

            if (active.State != LockstepState.PreparingRace)
            {
                ready?.Dispose();
                return;
            }

            if (ready is null)
            {
                ShowOnlineError(onlineStrings.Format("connection.track-load-failed", error!.Message));
                return;
            }

            preparedOnlineRace = ready;
        }

        if (active.TrySendReady())
        {
            if (lobby.IsVisible)
                lobby.SetConnectionStatus(onlineStrings["connection.waiting-for-ready"], busy: true);
            else
                menus.Refresh();
        }
    }

    private static ScreenItem[] OnlineResultItems(ScreenItem[] items)
    {
        // Insert both rows at the original Back button's depth, below the transition.
        int back = Array.FindIndex(items, item => item.Action == "levels");
        return [
            .. items.AsSpan(0, back),
            new ScreenItem("#180", 275, 240, Action: "online-rematch", Over: 10, Width: 288, Height: 36, LabelY: -1),
            new ScreenItem("", 275, 240, Key: "rematch-status", NativeLabel: true),
            items[back] with { Y = 280 },
            .. items.AsSpan(back + 1)
        ];
    }

    private ScreenItemOverride? CustomizeOnlineResult(ScreenItem item)
    {
        if (item.Key == "caption.advance" && connection is not null)
            return new(Visible: false);
        if ((item.Action != "online-rematch" && item.Key != "rematch-status") || connection is not { } active)
            return null;
        bool finished = active.State == LockstepState.Finished;
        bool waiting = !finished || active.RematchRequested;
        if (item.Action == "online-rematch")
            return new(Label: onlineStrings["result.rematch"], Visible: !waiting, Disabled: waiting);
        string status = finished ? onlineStrings["result.waiting-rematch"]
            : preparedOnlineRace is not null ? onlineStrings["result.waiting-ready"]
            : pendingRaceLoad?.Label ?? onlineStrings["connection.loading"];
        return new(Label: status, Visible: waiting);
    }

    private void RequestOnlineRematch()
    {
        if (connection?.TrySendRematch() == true)
            menus.Refresh();
    }

    private void ShowOnlineRace(RaceSetup setup)
    {
        StopDemo();
        track = setup.Track;
        localMultiplayer = true;
        lobby.Hide();
        ResetRaceInput();
        ShowScreen("race");
        PlayMusic(nameof(FlipsideResources.MusicRace));
    }

    private void UpdateOnlineRace(LockstepClient active)
    {
        RaceSession currentRace = race!;
        if (!SendPendingReports(active) || currentRace.Finished) return;

        // Sample once per fixed update so startup inputs do not queue behind identical prefilled inputs.
        (byte local, _) = ReadLocalControls(split: false);
        int localSeat = active.LocalSeat;
        if (active.TrySendInput(local))
            ClearJumpEdges();

        long catchUpStart = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int caughtUp = 0; caughtUp < 8 && active.TryReadFrame(out ConfirmedFrame frame); caughtUp++)
        {
            currentRace.Tick(frame.PlayerOneInput, frame.PlayerTwoInput);
            PlayGamepadFeedback(currentRace, localSeat);
            currentRace.DrainAudio(playRaceAudio);
#if FLIPSIDE_PS4_ONLINE_TEST
            CheckOnlineFrame(active, frame);
#endif
            bool checkpoint = frame.Tick % LockstepClient.TickRate == LockstepClient.TickRate - 1;
            if (checkpoint || currentRace.Finished)
            {
                uint checksum = currentRace.Checksum();
                if (checkpoint) pendingChecksum = (frame.Tick, checksum);
                if (currentRace.Finished) pendingResult = (frame.Tick, checksum, currentRace.Winner);
                if (!SendPendingReports(active) || currentRace.Finished) break;
            }
            // Preserve every confirmed tick; give the host a draw between expensive catch-up batches.
            if (caughtUp > 0 && System.Diagnostics.Stopwatch.GetElapsedTime(catchUpStart).TotalMilliseconds >= 20)
                break;
        }
    }

    private bool SendPendingReports(LockstepClient active)
    {
        if (pendingChecksum is { } checksum)
        {
            if (!active.TrySendChecksum(checksum.Tick, checksum.Value)) return false;
            pendingChecksum = null;
        }
        if (pendingResult is { } result)
        {
            if (!active.TrySendResult(result.Tick, result.Value, result.Winner)) return false;
            pendingResult = null;
        }
        return true;
    }

    private void ShowOnlineError(string message)
    {
        OpenLobby();
        lobby.SetConnectionStatus(message);
    }

    private void Disconnect()
    {
        RunWhenInactive = FrameLimit > 0;
        ReleaseConnection();
    }

    private void ReleaseConnection()
    {
        LockstepClient? active = connection;
        connection = null;
        CancelRaceLoad();
        var prepared = preparedOnlineRace;
        preparedOnlineRace = null;
        roomCode = "";
        onlineResultShown = false;
        onlineScore = default;
        pendingChecksum = null;
        pendingResult = null;
        try { active?.Dispose(); }
        finally { prepared?.Dispose(); }
    }
}
