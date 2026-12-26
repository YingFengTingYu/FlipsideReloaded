using WindEngine.Input;
using System.Diagnostics;
using System.Reflection;
using Flipside.Game;
using Flipside.Network;
using Flipside.Server;
using WindEngine;

internal static partial class OnlineChecks
{
    internal static async Task CheckResults()
    {
        await using var relay = RelayApplication.Build(["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"]);
        await relay.StartAsync();
        try
        {
            var endpoint = new UriBuilder(relay.Urls.Single()) { Scheme = "ws", Path = "/race" }.Uri;
            byte[] inputs = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "track1-dual.inputs"));
            using var guest = new Peer(275, 200);
            guest.SetLatencyViewport();
            guest.PrepareLatency(endpoint);
            guest.SetLocalWins(4, 2);
            var settings = new RaceSetup(37, 0, 1);
            using var host = LockstepClient.Connect(endpoint, "player-test", settings);
            Wait(() => host.State == LockstepState.WaitingForOpponent, guest, "host room");
            guest.Connect(hosting: false);
            var first = PlayRound(host, guest, inputs);
            Require(first.PlayerOneWins + first.PlayerTwoWins == 1, "The first result did not add exactly one win.");
            Require(!LayoutChecks.FindMenuNode(guest.App, "caption.advance").Node.Visible,
                "Local continue hint overlaps the online rematch button.");
            var rematch = LayoutChecks.FindMenuNode(guest.App, "online-rematch");
            var back = LayoutChecks.FindMenuNode(guest.App, "levels");
            Require(rematch.Bounds.Bottom < back.Bounds.Top && back.Bounds.Bottom < 308 &&
                rematch.Node.AccessibleName == guest.App.Localization.Translate("result.rematch"),
                "Rematch must sit above Back inside the result panel.");

            guest.ClickResult("online-rematch");
            Require(guest.Connection?.RematchRequested == true && host.State == LockstepState.Finished,
                "The actual rematch button did not submit exactly one vote.");
            Require(host.TrySendRematch(), "The other player could not accept the rematch.");
            Wait(() => host.State == LockstepState.PreparingRace, guest, "rematch negotiation");
            Wait(() => guest.Connection?.State == LockstepState.WaitingForReady, guest, "guest preparation");
            var waiting = LayoutChecks.FindMenuNode(guest.App, "rematch-status").Node;
            Require(!rematch.Node.Enabled && !rematch.Node.Visible && waiting.Visible &&
                waiting.AccessibleName == guest.App.Localization.Translate("result.waiting-ready"),
                "Rematch did not switch from loading to waiting for the opponent.");
            var second = PlayRound(host, guest, inputs);
            Require(second.PlayerOneWins + second.PlayerTwoWins == 2, "The second result did not preserve and increment the room score.");

            guest.ClickResult("levels");
            Wait(() => guest.State == "online" && host.State == LockstepState.Closed, guest, "room exit");
            Require(guest.DisplayedRoomScore == default && guest.LocalWins == (4, 2), "Leaving a room changed local wins or retained the room score.");
            using var newHost = LockstepClient.Connect(endpoint, "player-test", settings);
            Wait(() => newHost.State == LockstepState.WaitingForOpponent, guest, "recreated room");
            guest.Connect(hosting: false);
            Wait(() => guest.Connection?.State is LockstepState.PreparingRace or LockstepState.WaitingForReady, guest, "new room join");
            Require(guest.DisplayedRoomScore == default && newHost.Score == default && guest.LocalWins == (4, 2),
                "A new room reused the previous result or modified local wins.");
            Console.WriteLine($"PASS verified two complete one-lap races, room scores {first} then {second}, actual rematch and exit buttons, and 0–0 on rejoining the recreated room.");
        }
        finally
        {
            await relay.StopAsync();
        }
    }

    private static RoomScore PlayRound(LockstepClient host, Peer guest, byte[] inputs)
    {
        Wait(() => host.State == LockstepState.PreparingRace, guest, "round preparation");
        RaceSetup setup = host.Setup;
        using var race = new RaceSession(RaceSetup.TrackNumber(setup.Track), true, setup.Seed, laps: setup.Laps);
        Require(host.TrySendReady(), "The host could not report ready.");
        Wait(() => host.State == LockstepState.Racing && guest.State == "race", guest, "round start");

        var cursor = typeof(LockstepClient).GetField("nextInput", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var timeout = Stopwatch.StartNew();
        int sent = 0;
        int confirmed = 0;
        while (guest.State is not ("p1win" or "p2win"))
        {
            if (timeout.Elapsed > TimeSpan.FromSeconds(100) || host.State == LockstepState.Closed || guest.Connection is null)
                throw new InvalidOperationException($"The live round did not finish at frame {confirmed}: {host.Error ?? guest.Connection?.Error}.");

            while (!race.Finished && sent - confirmed < 3 && sent < inputs.Length / 2 && host.TrySendInput(inputs[2 * sent]))
                sent++;

            int guestTick = (int)cursor.GetValue(guest.Connection)!;
            if (guestTick < inputs.Length / 2)
            {
                byte input = inputs[2 * guestTick + 1];
                guest.Input.Enqueue(InputEvent.Keyboard(new InputKeyboardState(
                    input == 0 ? [] : [(input & 2) != 0 ? KeyCode.Right : KeyCode.Left])));
            }
            guest.Step();

            while (!race.Finished && host.TryReadFrame(out ConfirmedFrame frame))
            {
                race.Tick(frame.PlayerOneInput, frame.PlayerTwoInput);
                confirmed++;
                if (confirmed % LockstepClient.TickRate == 0)
                    Require(host.TrySendChecksum(frame.Tick, race.Checksum()), "The host could not send a checkpoint.");
                if (race.Finished)
                    Require(host.TrySendResult(frame.Tick, race.Checksum(), race.Winner), "The host could not send its actual result.");
            }
            Thread.Sleep(5);
        }
        Wait(() => host.State == LockstepState.Finished, guest, "shared result");
        Require(race.Finished && guest.Session?.Checksum() == race.Checksum() && guest.Session?.Winner == race.Winner,
            "The completed simulations disagreed.");
        Require(guest.DisplayedRoomScore == host.Score && guest.LocalWins == (4, 2), "The displayed room score differed or changed local wins.");
        return host.Score;
    }

    private static void Wait(Func<bool> condition, Peer guest, string phase)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(25))
                throw new TimeoutException($"Timed out waiting for {phase}.");
            guest.Step();
            Thread.Sleep(5);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
