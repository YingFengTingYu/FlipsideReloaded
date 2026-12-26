using WindEngine.App;
using WindEngine.Graphics.Drawing;
using System.Buffers.Binary;
using System.Diagnostics;
using Flipside.Client.Presentation;
using Flipside.Content;
using Flipside.Game;
using Flipside.Network;
using WindEngine;
using WindEngine.Fonts;

namespace Flipside.Client;

public sealed partial class FlipsideApp : Application
{
    public const int Width = 550;
    public const int Height = 400;
    private const int TrackCount = RaceSetup.TrackCount;
    private const int DefaultLaps = 3;
    private const string SaveName = "flipside.bin";
    private const byte PreferencesVersion = 3;
    private const int OriginalTrackCount = 15;
    private const int LegacyBestTimeOffset = 160;
    private const byte SmoothRenderingFlag = 4;
    private const byte FixedStickFlag = 8;
    private static readonly Uri ProjectRepository = new("https://github.com/YingFengTingYu/FlipsideReloaded");
    private readonly int[] bestFrames = new int[TrackCount];
    private readonly Action<string> playRaceAudio;
    private readonly string? versionLabel;
    private AssetBank assets = null!;
    private ScreenLayer menus = null!;
    private GameViewport viewport = GameViewport.Original;
    private RaceRenderer renderer = null!;
    private OnlineLobby lobby = null!;
    private OnlineStrings onlineStrings = null!;
    private Font uiFont = null!;
    private Font? menuFont;
    private RaceSession? race;
    private string screen = "";
    private string informationReturn = "title";
    private string? pendingAction;
    private int track; // Save and network slot. RaceSession.Track is the displayed track number.
    private int drawnFrames;
    private bool localMultiplayer;
    private bool demo;
    private bool musicEnabled = true;
    private bool soundEnabled = true;
    private bool smoothRendering = true;
    private bool interpolateLastTick;
    private int introFrame,
        helpFrame,
        transitionFrame = -1;
    private string? transitionTarget;
    private int totalScore,
        levelScore,
        playerOneWins,
        playerTwoWins;

    public FlipsideApp(AppHostServices services, string? displayVersion = null)
        : base(services, frameSchedule: new FrameScheduleOptions
        {
            UpdatesPerSecond = LockstepClient.TickRate,
            // Give input and drawing a turn after each simulation tick, including after loading or a stall.
            MaxUpdatesPerFrame = 1,
        })
    {
        playRaceAudio = PlayRaceAudio;
        versionLabel = string.IsNullOrEmpty(displayVersion) ? null : "v" + displayVersion;
    }

    public int FrameLimit { get; init; }
    public OnlineRaceRequest? StartOnline { get; init; }
    public bool UseGamepadRoomCodes { get; init; }
    public bool ShowTouchControls { get; init; } = true;
    public bool EnableRaceGpuEffects { get; init; } = true;
    public bool RequireRaceGpuEffects { get; init; }

    protected override void OnInitialize()
    {
        RunWhenInactive = FrameLimit > 0;
        Resources.PreloadFrameBudget = TimeSpan.FromMilliseconds(3);
        LoadFrameRate();
        LoadGamepadSettings();
        LoadPreferences();
        LoadTouchLayouts();
        LoadTouchDisplay();
        LoadLanguage();
        string culture = ResolveLanguage(language);
        Localization.SetCulture(culture);
        assets = AssetBank.Open(Resources, Audio);
        onlineStrings = new OnlineStrings(Localization, culture);
        uiFont = Fonts.Create(14);
        TrackContent.Load(Resources);
        renderer = new RaceRenderer(assets) { EnableGpuEffects = EnableRaceGpuEffects, RequireGpuEffects = RequireRaceGpuEffects };
        menus = CreateMenuLayer();
        lobby = new OnlineLobby(UI, onlineStrings, () => menus, uiFont, UseGamepadRoomCodes, QueueConnection, () =>
            QueueAction("cancel-online")
        );
        ApplyViewport();
        Input.EventReceived += ReceiveInput;
        Input.GamepadsPolled += ReceiveGamepads;
        UpdateAudioVolumes();
        LoadBoard();
        if (StartOnline is { } request)
        {
            OpenLobby();
            lobby.Start(request);
            return;
        }
        ShowScreen("mtv");
        PrepareDemo();
    }

    protected override void OnUpdate(TimeSpan elapsed)
    {
        RaceSession? previous = race;
        int previousFrame = previous?.Frame ?? -1;
        UpdateGame();
        UpdateLoadProgress();
        UpdateSaveNotice();
        if (screen == "race" && race is not null)
            assets.Audio.AdvanceTrackSounds(race.InCountdown);
        // Online races keep advancing behind menus. A local pause or a missing network tick holds the pose.
        interpolateLastTick = race is { Finished: false } && race == previous && race.Frame > previousFrame;
    }

    private void UpdateGame()
    {
        if (screen == "settings" && displayedRateState != Presentation.Status.State)
            menus.Refresh();
        string? action = pendingAction;
        pendingAction = null;
        if (action is not null && !HandleLocalRaceLoadAction(action))
        {
            if (screen is "mtv" or "nitrome")
            {
                transitionFrame = -1;
                OpenTitle();
            }
            else if (
                transitionFrame < 0
                && (
                    action
                        is "play"
                            or "single"
                            or "double"
                            or "help"
                            or "credits"
                            or "scores"
                            or "end"
                            or "next"
                            or "restart"
                            or "submit"
                            or "levels"
                    || action.StartsWith("level:", StringComparison.Ordinal)
                )
            )
            {
                transitionFrame = 0;
                transitionTarget = action;
            }
            else if (transitionFrame < 0)
                Activate(action);
        }

        if (transitionFrame >= 0 && !(transitionFrame == 12 && IsLoadingLocalRace))
        {
            transitionFrame++;
            if (transitionFrame == 12 && transitionTarget is { } target)
            {
                transitionTarget = null;
                Activate(target);
            }
            if (transitionFrame >= 23)
                transitionFrame = -1;
            menus.Refresh();
        }
        if (screen is "mtv" or "nitrome")
        {
            introFrame++;
            if (screen == "mtv" && introFrame == 32 || screen == "nitrome" && introFrame == 59)
                PlayRaceAudio(screen == "mtv"
                    ? nameof(FlipsideResources.SoundMtvIntro) : nameof(FlipsideResources.SoundNitromeIntro));
            if (screen == "mtv" && introFrame >= 89)
            {
                introFrame = 0;
                ShowScreen("nitrome");
            }
            else if (screen == "nitrome" && introFrame >= 106)
                OpenTitle();
            else
                menus.Refresh();
            return;
        }

        if (pendingConnection is { } request)
        {
            pendingConnection = null;
            if (lobby.IsVisible)
                Connect(request);
        }
        if (screen == "help")
        {
            helpFrame++;
            menus.Refresh();
        }

        bool online = UpdateOnline();
        if (!online)
            UpdateLocalRaceLoad();
        if (demo)
        {
            titleDemo!.TryAdvance();
            return;
        }

        if (online || race is null || screen != "race")
            return;
#if FLIPSIDE_SWITCH_REPLAY
        (byte first, byte second) = ReplayInput(race.Frame);
#else
        (byte first, byte second) = ReadLocalControls(localMultiplayer);
#endif
        race.Tick(first, second);
        PlayGamepadFeedback(race);
        ClearJumpEdges();
        race.DrainAudio(playRaceAudio);
        if (race.Finished)
            FinishRace();
    }

    protected override void OnDraw(DrawingContext graphics, double interpolation)
    {
        assets.BeginSpriteFrame(screen is "mtv" or "nitrome" ? screen : race is null ? "menu" : "race", race?.Track);
        graphics.Clear(new Color(16, 20, 32));
        if (demo && titleDemo is not null)
        {
            Rect bounds = viewport.RaceBounds;
            float alpha = smoothRendering ? (float)interpolation : 1;
            renderer.DrawTitle(graphics, titleDemo.CommandsFor(bounds.Width, bounds.Height, alpha), bounds);
        }
        else if (race is not null)
        {
            renderer.Draw(graphics, race, viewport, interpolateLastTick ? (float)interpolation : 1);
            // A rematch can still draw the previous race while waiting for the peer.
            if (raceOpening is not null && pendingRaceLoad is null && preparedOnlineRace is null)
                ReleaseRaceOpening();
        }
        if (screen == "race" && ShowTouchControls && touchDisplay != TouchDisplay.Hidden)
            DrawTouchControls(graphics);
#if FLIPSIDE_SWITCH_REPLAY
        ReplayAfterDraw(graphics);
#endif
        if (FrameLimit > 0 && ++drawnFrames >= FrameLimit)
            RequestExit();
    }

    protected override void OnResize() => ApplyViewport();

    protected override void OnSafeAreaChanged() => ApplyViewport();

    private void ApplyViewport()
    {
        ClearTouchControls();
        ClearJumpEdges();
        touchEditor?.CancelDrag();
        viewport = GameViewport.From(UI.Services);
        ArrangeTouchControls();
        menus?.SetViewport(viewport);
        lobby?.SetViewport(viewport);
    }

    protected override void OnDispose()
    {
        Input.EventReceived -= ReceiveInput;
        Input.GamepadsPolled -= ReceiveGamepads;
        var cleanup = new DisposalBatch();
        cleanup.Run(StopDemo);
        cleanup.Run(ReleaseConnection);
        cleanup.Dispose(lobby);
        cleanup.Dispose(menus);
        cleanup.Dispose(menuFont);
        cleanup.Dispose(race);
        cleanup.Dispose(renderer);
        cleanup.Dispose(Localization);
        cleanup.Dispose(assets);
        cleanup.Dispose(uiFont);
        cleanup.ThrowIfFailed("Failed to dispose the Flipside player.");
    }

    private void QueueAction(string action) => pendingAction ??= action;

    private void Activate(string action)
    {
        switch (action)
        {
            case "play":
                OpenMenu("mode");
                break;
            case "single":
            case "double":
                OpenSelection(action == "double");
                break;
            case "online":
                OpenLobby();
                break;
            case "cancel-online":
                OpenMenu("mode");
                break;
            case "online-rematch":
                RequestOnlineRematch();
                break;
            case "end":
                if (connection is null)
                    OpenTitle();
                else
                    OpenLobby();
                break;
            case "submit":
                informationReturn = screen;
                scoreName = "";
                scoreSaveFailed = false;
                ShowScreen("submit");
                break;
            case "clear-name":
                scoreName = "";
                menus.Refresh();
                break;
            case "save-score":
                if (screen == "submit" && scoreName.Length > 0)
                {
                    if (TrySaveLocalScore())
                    {
                        informationReturn = "title";
                        ShowScreen("scores");
                    }
                    else
                    {
                        menus.Refresh();
                    }
                }
                break;
            case "score-prev":
            case "score-next":
                scorePage = Math.Clamp(
                    scorePage + (action == "score-next" ? 1 : -1),
                    0,
                    Math.Max(0, (board.Count - 1) / 10)
                );
                menus.Refresh();
                break;
            case "title":
                OpenTitle();
                break;
            case "project-repository" when screen == "credits":
                _ = OpenProjectRepositoryAsync();
                break;
            case "help":
            case "credits":
            case "scores":
                informationReturn = screen;
                scorePage = 0;
                ShowScreen(action);
                break;
            case "back":
                Back();
                break;
            case "settings":
                settingsReturn = screen;
                ShowScreen("settings");
                break;
            case "language" when screen == "settings":
                ShowScreen("language");
                break;
            case "language:system" or "language:zh-Hans" or "language:en" when screen == "language":
                SelectLanguage(action["language:".Length..]);
                break;
            case "touch-layout":
                touchLayoutSaveFailed = false;
                touchEditor = new(touchLayouts, uiFont, onlineStrings, split: race is not null && localMultiplayer, menus.Refresh);
                ShowScreen("touch-layout");
                break;
            case "stick-position":
                fixedStick = !fixedStick;
                SavePreferences();
                menus.Refresh();
                break;
            case "touch-display":
                CycleTouchDisplay();
                break;
            case "touch-preview" when touchEditor is { } preview:
                preview.ToggleSplit();
                menus.Refresh();
                break;
            case "touch-reset" when touchEditor is { } reset:
                reset.ResetLayout();
                menus.Refresh();
                break;
            case "touch-smaller" or "touch-larger" when touchEditor is { } resize:
                resize.ResizeSelected(action == "touch-smaller" ? -TouchSizeStep : TouchSizeStep);
                menus.Refresh();
                break;
            case "touch-save" when touchEditor is { } editor:
                if (SaveTouchLayouts(editor.Layouts))
                {
                    touchLayouts = editor.Layouts;
                    ArrangeTouchControls();
                    Back();
                }
                else
                {
                    touchLayoutSaveFailed = true;
                    menus.Refresh();
                }
                break;
            case "pause":
                if (screen == "race")
                    ShowScreen(connection is null ? "paused" : "onlinepause");
                break;
            case "resume":
                if (race is not null && !race.Finished)
                    ShowScreen("race");
                break;
            case "leave":
            case "exit":
                if (connection is not null)
                    OpenLobby();
                else
                    OpenSelection(localMultiplayer);
                break;
            case "levels":
                if (connection is not null)
                    OpenLobby();
                else
                    OpenSelection(localMultiplayer);
                break;
            case "restart":
                if (connection is null && race is not null && !demo)
                    StartRace(track, localMultiplayer);
                break;
            case "next":
                if (screen != "complete")
                    break;
                int nextNumber = RaceSetup.TrackNumber(track) + 1;
                if (nextNumber == TrackCount)
                    OpenMenu("congrats");
                else
                    StartRace(RaceSetup.TrackIndex(nextNumber), localMultiplayer);
                break;
            case "music":
                musicEnabled = !musicEnabled;
                UpdateAudioVolumes();
                SavePreferences();
                menus.Refresh();
                break;
            case "frame-rate":
                CycleFrameRate();
                break;
            case "gamepad-deadzone":
            case "gamepad-vibration":
                ChangeGamepadSetting(action);
                break;
            case "smooth":
                smoothRendering = !smoothRendering;
                if (race is not null)
                    race.SmoothMotion = smoothRendering;
                SavePreferences();
                menus.Refresh();
                break;
            case "sound":
                soundEnabled = !soundEnabled;
                UpdateAudioVolumes();
                assets.Audio.BeginTrackSounds(soundEnabled && !IsLoadingLocalRace ? race : null);
                SavePreferences();
                menus.Refresh();
                break;
            default:
                if (
                    screen == "submit"
                    && action.StartsWith("letter:", StringComparison.Ordinal)
                    && action.Length == 8
                    && scoreName.Length < 12
                )
                {
                    scoreName += action[^1];
                    menus.Refresh();
                    break;
                }
                if (screen is "single" or "double" && TryNumberedItem(action, "level:", out int selected))
                {
                    StartRace(selected, localMultiplayer, resetScore: true);
                }
                break;
        }
    }

    private async Task OpenProjectRepositoryAsync()
    {
        try
        {
            await Interaction.OpenUrlAsync(ProjectRepository);
        }
        catch (Exception error)
        {
            Trace.TraceWarning("Could not open the project repository. " + error.Message);
        }
    }

    private void Back()
    {
        switch (screen)
        {
            case "title":
                break;
            case "mode":
                OpenTitle();
                break;
            case "help":
            case "credits":
            case "scores":
            case "submit":
                ShowScreen(informationReturn);
                break;
            case "settings":
                ShowScreen(settingsReturn);
                break;
            case "language":
            case "touch-layout":
                ShowScreen("settings");
                break;
            case "paused":
            case "onlinepause":
                ShowScreen("race");
                break;
            case "complete":
            case "failed":
            case "congrats":
            case "p1win":
            case "p2win":
                if (connection is not null)
                    OpenLobby();
                else
                    OpenSelection(localMultiplayer);
                break;
            default:
                OpenMenu("mode");
                break;
        }
    }

    private void OpenTitle()
    {
        Disconnect();
        lobby.Hide();
        ReplaceRace(null);
        PrepareDemo();
        demo = true;
        ShowScreen("title");
        PlayMusic(nameof(FlipsideResources.MusicMenu));
    }

    private void OpenMenu(string next)
    {
        Disconnect();
        lobby.Hide();
        ReplaceRace(null);
        PrepareDemo();
        demo = true;
        ShowScreen(next);
        PlayMusic(nameof(FlipsideResources.MusicMenu));
    }

    private void OpenSelection(bool multiplayer)
    {
        localMultiplayer = multiplayer;
        OpenMenu(multiplayer ? "double" : "single");
    }

    private void ReplaceRace(RaceSession? next)
    {
        RaceSession? old = race;
        race = next;
        connectedRacePads = next is null ? 0 : RacePads(Input.Gamepads);
        missingRacePads = 0;
        if (next is not null) ResetTouchDisplay();
        assets.Audio.BeginTrackSounds(soundEnabled ? next : null);
        if (next is not null)
            next.SmoothMotion = smoothRendering;
        old?.Dispose();
    }

    private void FinishRace()
    {
        if (race is null)
            return;
        assets.Audio.StopTrackSounds();
        if (localMultiplayer)
        {
            if (connection is null)
            {
                if (race.Winner == 0)
                    playerOneWins++;
                else
                    playerTwoWins++;
            }
            ShowScreen(race.Winner == 0 ? "p1win" : "p2win");
            PlayMusic(nameof(FlipsideResources.MusicMenu));
            return;
        }

        levelScore = race.LevelScore;
        totalScore += levelScore;
        if (!race.PlayerWon)
        {
            ShowScreen("failed");
            PlayMusic(nameof(FlipsideResources.MusicMenu));
            return;
        }

        int frames = race.View(0).TimeFrames;
        if (frames > 0 && (bestFrames[track] == 0 || frames < bestFrames[track]))
            bestFrames[track] = frames;
        SavePreferences();
        ShowScreen("complete");
        PlayMusic(nameof(FlipsideResources.MusicMenu));
    }

    private void ShowScreen(string next)
    {
        if (screen == "race" && next != "race") StopGamepadFeedback();
        // A player may choose to continue on keyboard or touch without reconnecting.
        if (next == "race" && connection is null) missingRacePads = 0;
        screen = next;
        helpFrame = 0;
        ClearJumpEdges();
        ClearTouchControls();
        if (next != "touch-layout")
            touchEditor = null;
        int noticeY = next switch
        {
            "title" => 197,
            "race" or "paused" or "onlinepause" => 58,
            _ => 380
        };
        var notice = next is "mtv" or "nitrome" or "touch-layout"
            ? null : new ScreenItem("", 275, noticeY, Key: "notice", NativeLabel: true);
        menus.Show(next, CustomizeItem, LayoutScreen, touchEditor, notice);
    }

    private ScreenItem[] LayoutScreen(ScreenItem[] items)
    {
        if (connection is not null && screen is "p1win" or "p2win")
            return OnlineResultItems(items);
        return LocalLoadItem(screen) is { } loading ? [.. items, loading] : items;
    }

    private ScreenItemOverride CustomizeItem(ScreenItem item)
    {
        if (item.Key == "notice")
        {
            string? message = CurrentNotice();
            return new(Label: message, Visible: message is not null);
        }
        if (CustomizeOnlineResult(item) is { } onlineResult)
            return onlineResult;
        if (item.Key == "credits.version")
            return new(Label: versionLabel, Visible: versionLabel is not null);
        if (item.Key == "credits.open-source")
            return new(Label: onlineStrings[item.Key]);
        if (item.Action == "project-repository")
            return new(Label: ProjectRepository.AbsoluteUri);
        if (item.Key == "transition")
            return new(Frame: Math.Max(0, transitionFrame), Visible: transitionFrame >= 0);
        if (item.Key == "race-loading")
            return new(Label: pendingRaceLoad?.Label, Visible: IsLoadingLocalRace && pendingRaceLoad?.Label is not null);
        if (item.Key is "intro" or "intro-trails")
            return new(Frame: introFrame);
        if (item.Key == "help-motion")
            return new(Frame: helpFrame);
        if (demo && item.Art == "#1403")
            return new(Visible: false);
        if (item.Key is not null && ScoreItem(item.Key) is { } scoreItem)
            return scoreItem;
        if (screen == "onlinepause" && item.Action is "end" or "levels" or "exit" or "leave")
            return new ScreenItemOverride(Label: onlineStrings["pause.leave"]);
        if (item.Action == "smooth")
            return new ScreenItemOverride(Label: onlineStrings[smoothRendering ? "motion.on" : "motion.off"]);
        if (item.Action == "language")
            return new(Label: onlineStrings.Format("language.setting", onlineStrings["language." + language]));
        if (screen == "language" && item.Action == "language:" + language)
            return new(Label: onlineStrings.Format("language.selected", item.Label!));
        if (item.Action == "frame-rate")
            return new ScreenItemOverride(Label: FrameRateLabel());
        if (item.Action == "gamepad-deadzone")
            return new(Label: onlineStrings.Format("gamepad.deadzone", deadZonePercent));
        if (item.Action == "gamepad-vibration")
            return new(Label: onlineStrings[vibrationEnabled ? "gamepad.vibration-on" : "gamepad.vibration-off"]);
        if (CustomizeTouchSettings(item) is { } touchSetting)
            return touchSetting;
        if (item.Action == "music")
            return AudioItem(item, musicEnabled, onlineStrings[musicEnabled ? "menu.music-on" : "menu.music-off"]);
        if (item.Action == "sound")
            return AudioItem(item, soundEnabled, onlineStrings[soundEnabled ? "menu.sound-on" : "menu.sound-off"]);
        if (TryNumberedItem(item.Key, "score:", out int index))
        {
            int frames = bestFrames[index];
            if (frames == 0)
                return new ScreenItemOverride(Visible: false);
            int seconds = Math.DivRem(frames, LockstepClient.TickRate, out int remainder);
            int centiseconds = 100 * remainder / LockstepClient.TickRate;
            return new ScreenItemOverride(Label: FormattableString.Invariant(
                $"{seconds / 60}:{seconds % 60:00}.{centiseconds:00}"));
        }
        return new ScreenItemOverride();
    }

    private ScreenItemOverride AudioItem(ScreenItem item, bool enabled, string label) =>
        new(
            Label: string.IsNullOrEmpty(item.Art) ? label : null,
            AccessibleName: label,
            Frame: !string.IsNullOrEmpty(item.Art) && assets.FrameCount(item.Art) > 1
                ? (enabled ? 0 : 10)
                : null,
            Over: !string.IsNullOrEmpty(item.Art) && assets.FrameCount(item.Art) > 1
                ? (enabled ? 5 : 15)
                : null
        );

    private static bool TryNumberedItem(string? key, string prefix, out int index)
    {
        index = -1;
        if (
            key is null
            || !key.StartsWith(prefix, StringComparison.Ordinal)
            || !int.TryParse(key.AsSpan(prefix.Length), out int number)
            || number is < 0 or >= TrackCount
        )
            return false;
        index = RaceSetup.TrackIndex(number);
        return true;
    }

    private void PlayMusic(string name)
    {
        if (musicEnabled)
            assets.Audio.PlayMusic(name);
    }

    private void PlayRaceAudio(string name)
    {
        if (soundEnabled)
            assets.Audio.PlaySound(name);
    }

    private void UpdateAudioVolumes()
    {
        assets.Audio.SetMusicVolume(musicEnabled ? 0.75 : 0);
        assets.Audio.SetSoundVolume(soundEnabled ? 1 : 0);
        if (!musicEnabled)
            assets.Audio.StopMusic();
        else if (screen.Length > 0)
            PlayMusic(screen is "race" or "paused" or "onlinepause"
                ? nameof(FlipsideResources.MusicRace) : nameof(FlipsideResources.MusicMenu));
    }

    private sealed record Preferences(bool Legacy, byte Flags, int[] Times);
    private bool canWritePreferences;

    // OpenSave also validates the primary and backup during writes. Decode without
    // changing live state, and refuse to replace a file from a newer client.
    private static Preferences? DecodePreferences(ReadOnlyMemory<byte> bytes)
    {
        var save = bytes.Span;
        if (save.IsEmpty || save[0] == 0)
            return null;
        if (save[0] > PreferencesVersion)
            throw new InvalidDataException("Unsupported Flipside preferences version.");
        // V3 appends the title circuit time after the original 15 records.
        int savedTracks = save[0] is 1 or 2 ? OriginalTrackCount : TrackCount;
        if (save.Length != 3 + savedTracks * sizeof(int) || save[1] < 1 || save[1] > savedTracks)
            return null;

        bool legacy = save[0] == 1;
        var times = new int[TrackCount];
        for (int index = 0; index < savedTracks; index++)
        {
            int frames = BinaryPrimitives.ReadInt32LittleEndian(save[(3 + index * sizeof(int))..]);
            if (frames < 0)
                return null;
            // V1 measured completion including the opening and finish delay.
            times[index] = legacy ? Math.Max(0, frames - LegacyBestTimeOffset) : frames;
        }
        return new Preferences(legacy, save[2], times);
    }

    private void LoadPreferences()
    {
        if (Storage?.UserData is not { } storage)
            return;
        try
        {
            var save = storage.OpenSave(SaveName, DecodePreferences).Read(out var source);
            ReportSaveSource("save.progress", source);
            canWritePreferences = true;
            if (save is null)
                return;

            musicEnabled = (save.Flags & 1) != 0;
            soundEnabled = (save.Flags & 2) != 0;
            smoothRendering = save.Legacy || (save.Flags & SmoothRenderingFlag) != 0;
            fixedStick = !save.Legacy && (save.Flags & FixedStickFlag) != 0;
            save.Times.CopyTo(bestFrames, 0);
            if (save.Legacy)
                SavePreferences();
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not read Flipside preferences. " + error.Message);
            ReportSave("save.progress", "save.protected");
        }
    }

    private static bool IsSaveError(Exception error) =>
        error is IOException or UnauthorizedAccessException or FormatException or InvalidDataException;

    private void SavePreferences()
    {
        // A transient read error at startup must not turn defaults into a new save.
        if (Storage?.UserData is not { } storage)
            return;
        if (!canWritePreferences)
        {
            ReportSave("save.progress", "save.protected");
            return;
        }
        Span<byte> save = stackalloc byte[3 + TrackCount * sizeof(int)];
        save[0] = PreferencesVersion;
        save[1] = TrackCount; // Older clients read this byte as the number of unlocked tracks.
        save[2] = (byte)((musicEnabled ? 1 : 0) | (soundEnabled ? 2 : 0)
            | (smoothRendering ? SmoothRenderingFlag : 0) | (fixedStick ? FixedStickFlag : 0));
        for (int index = 0; index < TrackCount; index++)
            BinaryPrimitives.WriteInt32LittleEndian(
                save[(3 + index * sizeof(int))..],
                bestFrames[index]
            );
        try
        {
            storage.OpenSave(SaveName, DecodePreferences).Write(save);
            ClearSaveFailure("save.progress");
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not save Flipside preferences. " + error.Message);
            ReportSave("save.progress", "save.write-error");
        }
    }
}
