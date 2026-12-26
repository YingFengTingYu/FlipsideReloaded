using WindEngine.App;
using WindEngine.App.Storage;
using System.Buffers.Binary;
using System.Reflection;
using System.Text;
using Flipside.Client;
using Flipside.Client.Presentation;
using Flipside.Game;
using Flipside.Network;
using WindEngine;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;

internal static class ScoresChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Preferences = "flipside.bin";
    private const string Layout = "touch-layout.bin";
    private const string Board = "scores.txt";

    public static void Run()
    {
        using (var fresh = CreateApp(new ScoresStorage()))
        {
            Check(Get<bool>(fresh, "smoothRendering"), "new players start with smooth display enabled");
            Actions(fresh)("title");
            Check(!Item(fresh, "notice").Visible, "first launch is not a recovery");
            CheckTrackSelection(fresh);
        }
        CheckNotices();

        var data = new ScoresStorage { FailBoardRead = true };
        var legacy = new byte[3 + 15 * sizeof(int)];
        legacy[0] = 1;
        legacy[1] = 6;
        legacy[2] = 2;
        const int legacyBest = 1680;
        const int migratedBest = 1520;
        BinaryPrimitives.WriteInt32LittleEndian(legacy.AsSpan(3), legacyBest);
        var priorBoard = Encoding.UTF8.GetBytes("FIRST\t100");
        data.Files.Add(Preferences, legacy);
        data.Files.Add(Board, priorBoard);

        int latestBest = migratedBest;
        using (var app = CreateApp(data))
        {
            byte[] migrated = data.Files[Preferences];
            Check(data.Files[Preferences + ".bak"].AsSpan().SequenceEqual(legacy), "migration backs up v1");
            Check(migrated[0] == 3 && migrated[1] == RaceSetup.TrackCount && migrated[2] == 6,
                "migration opens all tracks, preserves audio flags and enables smoothing");
            Check(BinaryPrimitives.ReadInt32LittleEndian(migrated.AsSpan(3)) == migratedBest,
                "migration converts completion tick to HUD time");
            Check(BinaryPrimitives.ReadInt32LittleEndian(migrated.AsSpan(7)) == 0, "migration preserves unset time");
            var activate = Actions(app);
            Check(Get<bool>(app, "smoothRendering"), "legacy preferences use the new smoothing default");
            activate("smooth");
            Check(data.Files[Preferences][2] == 2, "turning off smoothing preserves audio flags");
            CheckTrackSelection(app);
            Check(Item(app, "score:1") is { Visible: true, AccessibleName: "1:00.80" },
                "HUD time appears on narrow single-player selection");
            Check(!Item(app, "score:2").Visible, "unset time leaves the slot empty");

            activate("submit");
            activate("letter:A");
            Set(app, "totalScore", 123);
            activate("save-score");
            VerifyFailure(app, data, priorBoard, "reading existing scores failed");
            Check(data.BoardWriteAttempts == 0, "unread board remains intact");

            data.FailBoardRead = false;
            data.BoardWriteError = new UnauthorizedAccessException("test write permission failure");
            activate("save-score");
            VerifyFailure(app, data, priorBoard, "permission denied");
            data.BoardWriteError = new IOException("test temporary write failure");
            activate("save-score");
            VerifyFailure(app, data, priorBoard, "I/O failure");

            data.BoardWriteError = null;
            activate("save-score");
            Check(Get<string>(app, "screen") == "scores", "returns to board after successful write");
            Check(Encoding.UTF8.GetString(data.Files[Board]) == "A\t123\nFIRST\t100", "one row saved with previous scores");
            activate("save-score");
            Check(data.BoardWriteAttempts == 3, "stale submit does not write again");

            FinishChecks.Run(dual: false, laps: 1, recordInputs: null, verify: race =>
            {
                latestBest = race.View(0).TimeFrames;
                Check(race.PlayerWon && latestBest > 0 && latestBest < migratedBest, "fixture improves the best record");
                Set(app, "track", (int)RaceSetup.TrackIndex(race.Track));
                Set(app, "race", race);
                try
                {
                    typeof(FlipsideApp).GetMethod("FinishRace", Private)!.Invoke(app, null);
                    Check(BinaryPrimitives.ReadInt32LittleEndian(data.Files[Preferences].AsSpan(3)) == latestBest,
                        "new best persists the actual finish HUD time");
                }
                finally
                {
                    Set<RaceSession?>(app, "race", null);
                }
            });
        }

        Check(data.Files[Board + ".bak"].AsSpan().SequenceEqual(priorBoard), "backup preserves previous board");
        data.Files[Board] = "damaged"u8.ToArray();
        using (var reloaded = CreateApp(data))
        {
            typeof(FlipsideApp).GetMethod("LoadBoard", Private)!.Invoke(reloaded, null);
            Check(Get<List<(string Name, int Points)>>(reloaded, "board").SequenceEqual([("FIRST", 100)]),
                "recovers the last readable board");
            Check(Get<int[]>(reloaded, "bestFrames")[0] == latestBest, "current time is not migrated again");
            Check(!Get<bool>(reloaded, "smoothRendering"), "disabled smoothing preference survives reload");
        }
        CheckSaveRecovery(data.Files[Preferences], latestBest);
        CheckTitleCircuit(data, latestBest);
        Console.WriteLine("Scores, progress and touch layout migration, recovery and write protection passed.");
    }

    private static void CheckTitleCircuit(ScoresStorage data, int firstBest)
    {
        int titleBest;
        using (var app = CreateApp(data))
        {
            var activate = Actions(app);
            activate("single");
            activate("level:0");
            var race = WaitForRace(0);
            FinishChecks.Drive(race);
            app.Tick(TimeSpan.FromMilliseconds(40));
            titleBest = race.View(0).TimeFrames;
            Check(Get<string>(app, "screen") == "complete" && titleBest > 0 && race.LevelScore > 0,
                "a player can win and score on the title circuit");
            activate("next");
            WaitForRace(1);

            RaceSession WaitForRace(int number)
            {
                for (int i = 0; i < 500; i++)
                {
                    app.Tick(TimeSpan.FromMilliseconds(40));
                    if (Get<RaceSession?>(app, "race") is { Demo: false } current && current.Track == number)
                        return current;
                    Thread.Sleep(1);
                }
                throw new TimeoutException($"Did not enter track {number}.");
            }
        }
        using var reloaded = CreateApp(data);
        Actions(reloaded)("single");
        var times = Get<int[]>(reloaded, "bestFrames");
        Check(times[0] == firstBest && times[^1] == titleBest && Item(reloaded, "score:0").Visible,
            "the title circuit and first track retain independent times");
    }

    private static void CheckTrackSelection(FlipsideApp app)
    {
        var activate = Actions(app);
        foreach (string mode in new[] { "double", "single" })
        {
            activate(mode);
            for (int i = 0; i < RaceSetup.TrackCount; i++)
            {
                var card = Item(app, $"level:{i}");
                Check(card.Visible && card.Enabled && card.AccessibleName == i.ToString(),
                    $"{mode} track {i} is numbered and playable");
            }
        }
    }

    private static void CheckNotices()
    {
        var data = new ScoresStorage();
        data.Files[Preferences] = [2];
        data.Files[Board] = [0];
        data.Files[Board + ".bak"] = Encoding.UTF8.GetBytes("FIRST\t10");
        using var app = CreateApp(data);
        var activate = Actions(app);
        activate("title");
        var notice = Item(app, "notice");
        Check(notice.Visible && notice.AccessibleName.Contains("damaged"), "corruption without a backup");
        for (int i = 0; i < 126; i++) app.Tick(TimeSpan.FromMilliseconds(40));
        Check(notice.Visible && notice.AccessibleName == "Local scores restored from a backup.",
            "other restored files get their own notice");
        data.FailWrite = Preferences;
        activate("smooth");
        Check(notice.Visible && notice.AccessibleName.Contains("could not be saved"), "surface failed progress writes");
        data.FailWrite = null;
        activate("smooth");
        Check(!notice.AccessibleName.Contains("could not be saved"), "retries clear write failure");
        for (int i = 0; i < 130; i++) app.Tick(TimeSpan.FromMilliseconds(40));
        Check(!notice.Visible, "notices expire without user input");
    }

    private static void CheckSaveRecovery(byte[] preferences, int best)
    {
        var data = new ScoresStorage();
        byte[] version2 = preferences[..^sizeof(int)];
        version2[0] = 2;
        version2[1] = 1; // Existing v2 profile with only the first track unlocked.
        BinaryPrimitives.WriteInt32LittleEndian(version2.AsSpan(^sizeof(int)), 1500);
        data.Files[Preferences] = version2;
        data.Files[Layout] = new byte[1 + 3 * 4 * sizeof(float)];
        data.Files[Layout][0] = 1;
        using (var app = CreateApp(data))
        {
            var activate = Actions(app);
            CheckTrackSelection(app);
            Check(!Item(app, "score:0").Visible && Item(app, "score:15").AccessibleName == "1:00.00",
                "v2 keeps the last track's record and starts track zero empty");
            Check(!Get<bool>(app, "smoothRendering"), "v2 keeps disabled smoothing");
            activate("smooth");
            Check(data.Files[Preferences][1] == RaceSetup.TrackCount, "saving a setting records all tracks as available");
            activate("settings");
            activate("touch-layout");
            activate("touch-larger");
            activate("touch-save");
            Check(data.Files[Layout + ".bak"][0] == 1 && data.Files[Layout][17] == 110,
                "legacy touches default to 100% and retain their prior file");
            activate("touch-layout");
            activate("touch-smaller");
            activate("touch-save");
        }
        data.Files[Preferences] = [2];
        BinaryPrimitives.WriteSingleLittleEndian(data.Files[Layout].AsSpan(1), float.NaN);
        using (var app = CreateApp(data))
        {
            Check(Get<int[]>(app, "bestFrames")[0] == best, "truncated progress recovers times");
            CheckTrackSelection(app);
            var activate = Actions(app);
            activate("title");
            Check(Item(app, "notice").AccessibleName.Contains("restored from a backup"), "recovered progress notice");
            activate("smooth");
            activate("settings");
            activate("touch-layout");
            data.FailWrite = Layout;
            activate("touch-save");
            Check(Get<bool>(app, "touchLayoutSaveFailed"), "failed layout write remains editable");
            data.FailWrite = null;
            activate("touch-save");
            Check(data.Files[Layout][17] == 110, "invalid coordinate recovers the previous layout");
            foreach (string file in new[] { Preferences, Layout })
                Check(data.Files.Keys.Any(key => key.StartsWith(file + ".corrupt-", StringComparison.Ordinal)),
                    "preserves invalid " + file);
        }
        using (var app = CreateApp(data))
            Check(Get<int[]>(app, "bestFrames")[0] == best,
                "a new setting does not erase recovered progress");

        foreach (bool future in new[] { true, false })
        {
            data.Files[Preferences] = future ? [99] : preferences;
            data.Files[Layout] = future ? [99] : data.Files[Layout + ".bak"];
            byte[] oldSave = data.Files[Preferences], oldLayout = data.Files[Layout];
            data.FailProfileReads = !future;
            using var app = CreateApp(data);
            data.FailProfileReads = false;
            var activate = Actions(app);
            activate("title");
            Check(Item(app, "notice").AccessibleName.Contains("Saving disabled"), "protected progress notice");
            activate("smooth");
            activate("settings");
            activate("touch-layout");
            activate("touch-save");
            Check(data.Files[Preferences] == oldSave && data.Files[Layout] == oldLayout
                && Get<bool>(app, "touchLayoutSaveFailed"), "protect newer or unreadable files");
        }
    }

    private static Action<string> Actions(FlipsideApp app) =>
        typeof(FlipsideApp).GetMethod("Activate", Private)!.CreateDelegate<Action<string>>(app);

    private static void VerifyFailure(FlipsideApp app, ScoresStorage data, byte[] priorBoard, string reason)
    {
        Check(Get<string>(app, "screen") == "submit" && Get<string>(app, "scoreName") == "A", reason + " preserves entry");
        Check(Item(app, "score-save-status") is { Visible: true, AccessibleName: "Could not save. Try again." },
            reason + " reports failure");
        Check(data.Files[Board].AsSpan().SequenceEqual(priorBoard), reason + " preserves the persisted board");
        Check(Get<List<(string Name, int Points)>>(app, "board").All(row => row.Name != "A"),
            reason + " does not publish a pending score");
    }

    private static FlipsideApp CreateApp(ScoresStorage data)
    {
        const int width = 390, height = 844;
        string temp = Path.Combine(Path.GetTempPath(), "Flipside.ScoresChecks");
        var storage = new GameStorage(data, Path.Combine(temp, "cache"), Path.Combine(temp, "content"));
        var driver = new HeadlessGraphicsDriver(new TestDisplay(width, height));
        var app = new FlipsideApp(new AppHostServices(
            driver, new TestInput(), new UserDataRegistry(data), _ => { })
        {
            Storage = storage,
        });
        app.Resize(width, height, FlipsideApp.Width, FlipsideApp.Height, new UiThickness(8, 24, 8, 12));
        app.Initialize();
        return app;
    }

    private static UiNode Item(FlipsideApp app, string key)
    {
        var menu = Get<ScreenLayer>(app, "menus");
        var handle = (UiRootHandle)typeof(ScreenLayer).GetField("handle", Private)!.GetValue(menu)!;
        return handle.RootNode.Children.Single(node => node.DebugName == key);
    }

    private static T Get<T>(FlipsideApp app, string name) =>
        (T)typeof(FlipsideApp).GetField(name, Private)!.GetValue(app)!;

    private static void Set<T>(FlipsideApp app, string name, T value) =>
        typeof(FlipsideApp).GetField(name, Private)!.SetValue(app, value);

    private static void Check(bool condition, string description)
    {
        if (!condition)
            throw new InvalidOperationException(description);
    }

    private sealed class ScoresStorage : GameUserData
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public bool FailBoardRead;
        public bool FailProfileReads;
        public string? FailWrite;
        public Exception? BoardWriteError;
        public int BoardWriteAttempts;

        public override byte[] Read(string name) =>
            (name == Board && FailBoardRead) || (FailProfileReads && name is Preferences or Layout)
                ? throw new UnauthorizedAccessException("test read permission failure")
                : Files.GetValueOrDefault(name)!;

        public override void Write(string name, ReadOnlySpan<byte> bytes)
        {
            if (name == FailWrite)
                throw new IOException("test profile write failure");
            if (name == Board)
            {
                BoardWriteAttempts++;
                if (BoardWriteError is { } error)
                    throw error;
            }
            Files[name] = bytes.ToArray();
        }
    }
}
