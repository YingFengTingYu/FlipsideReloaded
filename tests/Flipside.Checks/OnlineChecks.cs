using WindEngine.Input;
using WindEngine.App.Storage;
using WindEngine.Graphics.Rendering;
using System.Diagnostics;
using System.Reflection;
using Flipside.Client;
using Flipside.Client.Presentation;
using Flipside.Game;
using Flipside.Network;
using Flipside.Server;
using WindEngine;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;
using WindEngine.UI.Scrolling;

internal static partial class OnlineChecks
{
    public static async Task Run()
    {
        await using var relay = RelayApplication.Build([
            "--urls",
            "http://127.0.0.1:0",
            "--Logging:LogLevel:Default",
            "Warning",
        ]);
        await relay.StartAsync();
        try
        {
            var address = new UriBuilder(relay.Urls.Single()) { Scheme = "ws", Path = "/race" }.Uri;
            using (var console = new Peer(1280, 720, gamepadRooms: true))
                console.CheckRoomPresets();
            using var host = new Peer(960, 540);
            using var guest = new Peer(368, 720);
            foreach (var peer in new[] { host, guest })
            {
                peer.Input.SupportsGamepadVibration = true;
                peer.Input.Gamepads = new(new InputGamePadState(11, InputGamePadButtons.None, default))
                    { [1] = new InputGamePadState(22, InputGamePadButtons.None, default) };
            }
            host.PrepareWide(address);
            guest.PreparePortrait(address);
            host.Connect(hosting: true);
            WaitFor(() => host.Connection?.State == LockstepState.WaitingForOpponent);
            var budget = host.App.Resources.PreloadFrameBudget;
            host.App.Resources.PreloadFrameBudget = TimeSpan.FromTicks(1);
            guest.Connect(hosting: false);
            bool Preloading() => host.App.Resources.CaptureResidency(AssetBank.PackageName).Any(r => r.PreloadLeaseCount > 0);
            WaitFor(() => Preloading() || host.Connection?.State == LockstepState.WaitingForReady);
            if (!Preloading() || host.Connection?.State != LockstepState.PreparingRace)
                throw new InvalidOperationException("Ready was sent before opening assets finished loading.");
            WaitFor(() => host.Status.Contains('%') || host.Connection?.State == LockstepState.WaitingForReady);
            if (!host.Status.Contains('%'))
                throw new InvalidOperationException("Missing asset progress in the online lobby.");
            host.App.Resources.PreloadFrameBudget = budget;
            // Hold the guest in the lobby until the host has finished local preparation.
            WaitFor(() => host.Connection?.State == LockstepState.WaitingForReady);
            if (Preloading() || host.Session is not null || host.Status != host.App.Localization.Translate("connection.waiting-for-ready"))
                throw new InvalidOperationException("Incorrect preload state while waiting for the other player.");
            var samples = new Dictionary<int, uint>[2] { [], [] };
            var timer = Stopwatch.StartNew();
            int matches = 0;
            while ((host.Session?.Frame ?? 0) < 220 || (guest.Session?.Frame ?? 0) < 220)
            {
                if (timer.Elapsed > TimeSpan.FromMinutes(4))
                    throw new TimeoutException("Racing clients stalled.");
                Advance(host, 0);
                if (matches % 3 == 0)
                    Thread.Sleep(2);
                Advance(guest, 1);
                Thread.Sleep(5);
            }
            if (matches < 40 || host.Session!.Track != 0 || guest.Session!.Track != 0 || host.Session.PlayerViews != 2)
                throw new InvalidOperationException(
                    $"Only {matches} frames compared or wrong track."
                );
            if (!guest.Input.Vibrations.Any(v => v.Device == 11 && v.Duration.TotalMilliseconds == 65) ||
                host.Input.Vibrations.Any(v => v.Duration.TotalMilliseconds == 65) ||
                host.Input.Vibrations.Concat(guest.Input.Vibrations).Any(v => v.Device == 22))
                throw new InvalidOperationException("Only the guest's first pad should feel the guest's jump.");
            guest.Input.Gamepads = default;
            guest.Step();
            if (guest.State != "race" || !LayoutChecks.FindMenuNode(guest.App, "notice").Node.Visible)
                throw new InvalidOperationException("An online controller disconnect must warn without pausing.");
            guest.Input.Gamepads = new(new InputGamePadState(11, InputGamePadButtons.None, default));
            guest.Step();
            if (LayoutChecks.FindMenuNode(guest.App, "notice").Node.Visible)
                throw new InvalidOperationException("Online controller warning survived reconnection.");
            guest.App.Dispose();
            WaitFor(() => host.State == "online" && host.Connection == null);
            Console.WriteLine(
                $"PASS {matches} matching two-client state hashes. Moved both cars through frame 220 and returned to the lobby after disconnect."
            );
            void Advance(Peer peer, int seat)
            {
                int frame = peer.Session?.Frame ?? 0;
                // Hold across the start even when a client catches up several ticks at once.
                bool jump = seat == 1 && frame is >= 110 and < 135;
                KeyCode steer =
                    (seat == 0 ? frame % 120 < 95 : frame % 92 >= 65)
                        ? KeyCode.Right
                        : KeyCode.Left;
                peer.Input.Enqueue(
                    InputEvent.Keyboard(
                        new InputKeyboardState(jump ? [steer, KeyCode.Up] : [steer])
                    )
                );
                peer.Step();
                if (peer.Connection?.State == LockstepState.Closed)
                    throw new Exception(peer.Connection.Error);
                if (
                    peer.State != "race"
                    || peer.Session is not { } session
                    || session.Frame == frame
                )
                    return;
                uint hash = session.Checksum();
                if (samples[1 - seat].TryGetValue(session.Frame, out uint other))
                {
                    if (hash != other)
                        throw new InvalidOperationException(
                            $"Peer disagreement at {session.Frame}: {hash:x8} / {other:x8}"
                        );
                    matches++;
                }
                samples[seat][session.Frame] = hash;
            }
            void WaitFor(Func<bool> condition)
            {
                var watch = Stopwatch.StartNew();
                while (!condition())
                {
                    if (watch.Elapsed > TimeSpan.FromSeconds(25))
                        throw new TimeoutException("Lobby timed out.");
                    host.Step();
                    Thread.Sleep(10);
                }
            }
        }
        finally
        {
            await relay.StopAsync();
        }
    }

    private sealed class Peer : IDisposable
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private const string RoomCode = "player-test";
        private int wheel;
        public readonly TestInput Input = new();
        public readonly FlipsideApp App;
        public RaceSession? Session => Field("race") as RaceSession;
        public LockstepClient? Connection => Field("connection") as LockstepClient;
        public string State => (string)Field("screen")!;
        public string Status => LobbyField<UiLabelNode>("status").Text;
        private UiRoot LobbyRoot => LobbyField<UiRoot>("root");
        private UiScrollViewNode Form => LobbyField<UiScrollViewNode>("scroll");

        private object? Field(string name) =>
            typeof(FlipsideApp).GetField(name, Private)!.GetValue(App);

        public Peer(int width, int height, bool gamepadRooms = false)
        {
            var storage = GameStorage.InDirectory(
                Path.Combine(
                    Path.GetTempPath(),
                    "Flipside-network-player",
                    Guid.NewGuid().ToString("N")
                )
            );
            var driver = new HeadlessGraphicsDriver(new TestDisplay(width, height));
            App = new FlipsideApp(
                new(driver, Input, new UserDataRegistry(storage.UserData), _ => { })
                {
                    Storage = storage,
                }
            ) { UseGamepadRoomCodes = gamepadRooms };
            Resize(550, 400);
            App.Initialize();
            Action("skip");
            Action("play");
            TestMenu.ClickMenu(App, Input, "online");
            Require(State == "online" && Field("demo") is true, "Online did not open over the menu race.");
        }

        public void CheckRoomPresets()
        {
            var room = LobbyField<UiTextInputNode>("room");
            Require(room.Text == "Flipside-01", "No default room for controller-only play.");
            Press(InputGamePadButtons.LeftShoulder);
            Press(InputGamePadButtons.LeftShoulder);
            Require(room.Text == "Flipside-99", "Held shoulder buttons must select one room and wrap.");
            Press(InputGamePadButtons.None);
            Press(InputGamePadButtons.RightShoulder);
            Require(room.Text == "Flipside-01", "Right shoulder did not return to the first room.");
            Console.WriteLine("PASS controller room presets, edge detection and wraparound.");

            void Press(InputGamePadButtons buttons)
            {
                Input.Gamepads = new InputGamePadFrame(new InputGamePadState(1, buttons, default));
                Step();
            }
        }

        public void PrepareWide(Uri endpoint)
        {
            Require(Absolute(Form) == new UiRect(32, 20, 486, 360), "The original lobby geometry changed.");
            UiRect create = Absolute(LobbyField<UiButtonNode>("createRoom"));
            UiRect join = Absolute(LobbyField<UiButtonNode>("joinRoom"));
            UiRect back = Absolute(LobbyField<UiButtonNode>("back"));
            Require(create.Right < join.Left && create.Top == join.Top && create.Width == join.Width &&
                back.Top > create.Bottom && back.Center.X == Absolute(Form).Center.X,
                "Room actions must share a row with Back centered underneath.");
            var room = FillFields(endpoint);
            Resize(960, 540, new UiThickness(40, 16, 114, 46));
            CheckCentered();
            FinishRoomCode(room);
            Click(LobbyField<UiButtonNode>("next"));
            Require(LobbyField<UiLabelNode>("track").Text == "Track 2", "Track selection did not respond after resizing.");
            Click(LobbyField<UiButtonNode>("previous"));
            Require(LobbyField<UiLabelNode>("track").Text == "Track 1", "The host did not return to the first track.");
            Click(LobbyField<UiButtonNode>("previous"));
            Require(LobbyField<UiLabelNode>("track").Text == "Track 0", "Track 0 must precede track 1.");
            Click(LobbyField<UiButtonNode>("previous"));
            Require(LobbyField<UiLabelNode>("track").Text == "Track 15", "Track 0 must wrap back to 15.");
            Click(LobbyField<UiButtonNode>("next"));
            Require(LobbyField<UiLabelNode>("track").Text == "Track 0", "Track 15 must wrap to 0.");
            AssertVisible(LobbyField<UiLabelNode>("heading"));
            AssertVisible(LobbyField<UiButtonNode>("createRoom"));
            AssertVisible(LobbyField<UiButtonNode>("joinRoom"));
            AssertVisible(LobbyField<UiButtonNode>("back"));
        }

        public void PreparePortrait(Uri endpoint)
        {
            Resize(368, 720, new UiThickness(22, 30, 18, 26));
            var room = FillFields(endpoint);
            App.SetSafeAreaInsets(new UiThickness(100, 221, 92, 220));
            Step();
            CheckCentered();
            FinishRoomCode(room);
            Require(LobbyField<UiLabelNode>("trackLabel").GetAbsoluteBounds().Top > room.GetAbsoluteBounds().Bottom,
                "Portrait track selection did not move below the room field.");
            AssertVisible(LobbyField<UiLabelNode>("heading"));
            AssertVisible(LobbyField<UiTextInputNode>("relay"));
            AssertVisible(room);
            Require(Form.ContentSize.Height > Form.ViewportSize.Height, "The portrait fixture did not exercise scrolling.");
            ScrollToActions();
            var create = LobbyField<UiButtonNode>("createRoom");
            var join = LobbyField<UiButtonNode>("joinRoom");
            Require(create.GetAbsoluteBounds().Bottom < join.GetAbsoluteBounds().Top, "The narrow actions did not stack.");
            AssertVisible(create);
            AssertVisible(join);
            Click(LobbyField<UiButtonNode>("back"));
            Require(State != "online", "Back could not be activated in the narrow safe area.");
            Action("online");
            Require(State == "online" && room.Text == RoomCode, "Lobby fields did not survive reopening.");
            ScrollToActions();
        }

        public void Connect(bool hosting)
        {
            Click(LobbyField<UiButtonNode>(hosting ? "createRoom" : "joinRoom"));
            Require(Connection is not null, "The lobby button did not start a relay connection.");
        }

        public void PrepareLatency(Uri address)
        {
            var room = FillFields(address);
            FinishRoomCode(room);
        }

        public void SetLatencyViewport() => Resize(275, 200);

        public RoomScore DisplayedRoomScore => (RoomScore)Field("onlineScore")!;
        public (int First, int Second) LocalWins => ((int)Field("playerOneWins")!, (int)Field("playerTwoWins")!);

        public void SetLocalWins(int first, int second)
        {
            typeof(FlipsideApp).GetField("playerOneWins", Private)!.SetValue(App, first);
            typeof(FlipsideApp).GetField("playerTwoWins", Private)!.SetValue(App, second);
        }

        public void ClickResult(string action)
        {
            object layer = Field("menus")!;
            var handle = (UiRootHandle)layer.GetType().GetField("handle", Private)!.GetValue(layer)!;
            var button = handle.Root.RootNode.Children.Single(node => node.DebugName == action);
            UiRect bounds = button.GetAbsoluteBounds();
            Rect root = handle.Root.WidgetBounds;
            var scales = App.Viewport.Transform;
            var center = new InputPoint(scales.LogicalToPixels(bounds.Center.X + root.X, bounds.Center.Y + root.Y));
            Input.Enqueue(InputEvent.Mouse(new(center, InputButtonState.Pressed, InputButtonState.Released, wheel)));
            Input.Enqueue(InputEvent.Mouse(new(center, InputButtonState.Released, InputButtonState.Released, wheel)));
            Step();
        }

        private UiTextInputNode FillFields(Uri endpoint)
        {
            var relay = LobbyField<UiTextInputNode>("relay");
            Click(relay);
            relay.SetSelection(0, relay.Text.Length);
            Type(endpoint.ToString());
            Require(relay.Text == endpoint.ToString(), "The relay address was not entered.");
            var room = LobbyField<UiTextInputNode>("room");
            Click(room);
            Type("player-");
            return room;
        }

        private void FinishRoomCode(UiTextInputNode room)
        {
            Require(ReferenceEquals(LobbyRoot.InputRouter.FocusedNode, room) && room.Text == "player-" && room.CursorIndex == 7,
                "Responsive layout changed room text, caret, or focus.");
            Type("test");
            Require(room.Text == RoomCode, "The resized room field did not accept text.");
        }

        private void Type(string text)
        {
            foreach (char character in text)
                Require(App.UI.HandleKeyChar(new TextCharacter(character)), "The lobby did not capture a text character.");
        }

        private void Resize(int width, int height, UiThickness insets = default) =>
            App.Resize(width, height, FlipsideApp.Width, FlipsideApp.Height, insets);

        private void CheckCentered()
        {
            AssertVisible(Form);
            UiRect box = Absolute(Form);
            UiRect safe = App.SafeAreaBounds;
            Require(Math.Abs(box.X + box.Width / 2 - safe.X - safe.Width / 2) <= 1 &&
                Math.Abs(box.Y + box.Height / 2 - safe.Y - safe.Height / 2) <= 1, "The lobby was not centered in the safe area.");
        }

        private void ScrollToActions()
        {
            wheel -= 5 * InputMouseState.WheelDeltaPerStep;
            Input.Enqueue(InputEvent.Mouse(new(Center(Form), InputButtonState.Released, InputButtonState.Released, wheel)));
            Step();
            Require(Form.ScrollY > 0, "The bottom actions were not reachable by scrolling.");
        }

        private void Click(UiNode node)
        {
            AssertVisible(node);
            InputPoint position = Center(node);
            Input.Enqueue(InputEvent.Mouse(new(position, InputButtonState.Pressed, InputButtonState.Released, wheel)));
            Input.Enqueue(InputEvent.Mouse(new(position, InputButtonState.Released, InputButtonState.Released, wheel)));
            Step();
        }

        private void AssertVisible(UiNode node)
        {
            UiRect box = Absolute(node);
            UiRect safe = App.SafeAreaBounds;
            UiRect form = Absolute(Form);
            Require(box.Width > 0 && box.Height > 0 && box.Left >= safe.Left - 1 && box.Right <= safe.Right + 1 &&
                box.Top >= form.Top - 1 && box.Bottom <= form.Bottom + 1 && box.Top >= safe.Top - 1 && box.Bottom <= safe.Bottom + 1,
                $"{node.AccessibleName ?? node.GetType().Name} was clipped. Bounds {box}, safe area {safe}, form {form}.");
        }

        private UiRect Absolute(UiNode node)
        {
            UiRect local = node.GetAbsoluteBounds();
            Rect viewport = LobbyRoot.WidgetBounds;
            return new UiRect(local.X + viewport.X, local.Y + viewport.Y, local.Width, local.Height);
        }

        private InputPoint Center(UiNode node)
        {
            UiRect box = Absolute(node);
            var scales = App.Viewport.Transform;
            return new InputPoint(scales.LogicalToPixels(box.X + box.Width / 2, box.Y + box.Height / 2));
        }

        private T LobbyField<T>(string name) where T : class
        {
            object lobby = Field("lobby")!;
            return (T)lobby.GetType().GetField(name, Private)!.GetValue(lobby)!;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private void Action(string action)
        {
            typeof(FlipsideApp).GetMethod("QueueAction", Private)!.Invoke(App, [action]);
            for (int i = 0; i < 24; i++)
                Step();
        }

        public void Step() => App.Tick(TimeSpan.FromMilliseconds(40));

        public void Dispose() => App.Dispose();
    }
}
