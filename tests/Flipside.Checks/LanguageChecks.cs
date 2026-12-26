using WindEngine.App.Storage;
using System.Reflection;
using Flipside.Client;
using Flipside.Client.Presentation;
using Flipside.Network;
using WindEngine;
using WindEngine.UI.Controls;
using static TestMenu;

internal static class LanguageChecks
{
    public static void Run()
    {
        CheckLanguageSelection();
        foreach (var (language, heading, room, create) in new[]
        {
            ("zh-HK", "联机比赛", "房间码", "创建房间"),
            ("zh_CN", "联机比赛", "房间码", "创建房间"),
            ("en-GB", "Online race", "Room code", "Create room"),
            ("fr-FR", "Online race", "Room code", "Create room")
        })
        {
            var storage = GameStorage.InDirectory(Path.Combine(Path.GetTempPath(), "Flipside-language-check"));
            using var app = new FlipsideApp(new(new HeadlessGraphicsDriver(new TestDisplay(550, 400)),
                new TestInput(), new UserDataRegistry(storage.UserData), _ => { })
                { SystemLanguageProvider = () => language, Storage = storage }, displayVersion: "2.3.4");
            app.Resize(550, 400, 550, 400);
            app.Initialize();
            var choice = app.Resources.Match(new("flipside", "Online"));
            if (choice.Id.Name != "Online" || choice.Variant?.Locale != (language.StartsWith("zh") ? "zh-hans" : null))
                throw new InvalidOperationException("Unexpected resource variant for " + language);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            object lobby = typeof(FlipsideApp).GetField("lobby", flags)!.GetValue(app)!;
            T Field<T>(string field) => (T)lobby.GetType().GetField(field, flags)!.GetValue(lobby)!;
            if (Field<UiLabelNode>("heading").Text != heading || Field<UiTextInputNode>("room").AccessibleName != room
                || Field<UiButtonNode>("createRoom").Text != create || !Field<UiLabelNode>("status").Text.Contains("Start-Relay.cmd"))
                throw new InvalidOperationException("The lobby did not use its packaged language table for " + language);
            if (app.Localization.Translate("scores.save-failed") !=
                (language.StartsWith("zh") ? "保存失败，请重试。" : "Could not save. Try again."))
                throw new InvalidOperationException("The score retry prompt did not match the interface language.");
            bool chinese = language.StartsWith("zh");
            if (app.Localization.Translate("touch.stick-follow") != (chinese ? "摇杆位置：跟随手指" : "Stick: Follow") ||
                app.Localization.Translate("touch.stick-fixed") != (chinese ? "摇杆位置：全固定" : "Stick: Fixed"))
                throw new InvalidOperationException("The stick position options did not match the interface language.");
            CheckMenus(app, chinese, "v2.3.4");
            lobby.GetType().GetMethod("Connect", flags)!.Invoke(lobby, [true]);
            string validation = Field<UiLabelNode>("status").Text;
            if (!validation.Contains("1") || !validation.Contains(LockstepClient.MaximumRoomLength.ToString())
                || Field<UiTextInputNode>("room").AccessibleDescription != validation)
                throw new InvalidOperationException("Missing translated and accessible room-code validation.");
            foreach (var error in Enum.GetValues<LockstepErrorCode>().Where(code => code != LockstepErrorCode.None))
            {
                string key = $"error.{error}";
                if (app.Localization.Translate(key) == key)
                    throw new InvalidOperationException("Missing translated relay error " + key);
            }
        }
        Console.WriteLine("English, Simplified Chinese and fallback menus, sprite captions, lobby text and accessibility passed.");
    }

    private static void CheckLanguageSelection()
    {
        var registry = new MemoryRegistry();
        var input = new TestInput();
        registry.SetString("flipside.language", "unsupported");
        void OpenSettings(FlipsideApp app)
        {
            Click(app, input, 275, 200);
            ClickMenu(app, input, "settings");
            if (LayoutChecks.FindMenuNode(app, "language").Bounds.Bottom >
                LayoutChecks.FindMenuNode(app, "touch-layout").Bounds.Top)
                throw new InvalidOperationException("Language and touch layout controls overlap.");
        }
        void Select(FlipsideApp app, string choice, string culture, string expectedLabel)
        {
            ClickMenu(app, input, "language");
            ClickMenu(app, input, "language:" + choice);
            if (app.Localization.Culture != culture || registry.GetString("flipside.language") != choice ||
                LayoutChecks.FindMenuNode(app, "language").Node.AccessibleName != expectedLabel ||
                LayoutChecks.FindMenuNode(app, "settings.title").Node.AccessibleName != (culture == "en" ? "Settings" : "设置"))
                throw new InvalidOperationException("Language change did not apply immediately: " + choice);
        }

        using (var app = Create(registry, input, "zh-HK"))
        {
            OpenSettings(app);
            if (LayoutChecks.FindMenuNode(app, "language").Node.AccessibleName != "语言：跟随系统")
                throw new InvalidOperationException("Expected the Chinese system language label.");
            // The extended ends of the settings buttons lie outside Play's original width.
            Click(app, input, 120, LayoutChecks.FindMenuNode(app, "language").Bounds.Center.Y);
            if (!LayoutChecks.FindMenuNode(app, "language:system").Node.AccessibleName.Contains("跟随系统"))
                throw new InvalidOperationException("Unknown language should follow the system.");
            Click(app, input, 430, LayoutChecks.FindMenuNode(app, "back").Bounds.Center.Y);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            object lobby = typeof(FlipsideApp).GetField("lobby", flags)!.GetValue(app)!;
            var room = (UiTextInputNode)typeof(OnlineLobby).GetField("room", flags)!.GetValue(lobby)!;
            var track = (UiLabelNode)typeof(OnlineLobby).GetField("track", flags)!.GetValue(lobby)!;
            room.Text = "keep-42";
            Select(app, "en", "en", "Language: English");
            if (room.Text != "keep-42" || room.AccessibleName != "Room code" || track.Text != "Track 1")
                throw new InvalidOperationException("Changing language reset the lobby or left stale captions.");
            Select(app, "zh-Hans", "zh-Hans", "语言：简体中文");
            if (room.Text != "keep-42" || room.AccessibleName != "房间码" || track.Text != "赛道 1")
                throw new InvalidOperationException("Changing back did not refresh the lobby.");
            CheckMenus(app, true);
        }
        using (var app = Create(registry, input, "en-GB"))
        {
            OpenSettings(app);
            if (LayoutChecks.FindMenuNode(app, "language").Node.AccessibleName != "语言：简体中文")
                throw new InvalidOperationException("Explicit Chinese did not survive a restart.");
            Select(app, "system", "en", "Language: System");
            CheckMenus(app, false);
        }
        using var restored = Create(registry, input, "zh-CN");
        if (restored.Localization.Culture != "zh-Hans")
            throw new InvalidOperationException("System setting saved the resolved language.");
    }

    private static void CheckMenus(FlipsideApp app, bool chinese, string? versionLabel = null)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var renderer = (RaceRenderer)typeof(FlipsideApp).GetField("renderer", flags)!.GetValue(app)!;
        foreach (var (original, translated) in new (string, string?)[]
        {
            ("Go!", "出发！"), ("Lap 2", "第 2 圈"), ("Lap 8", "第 8 圈"),
            ("Final Lap", "最后一圈"), ("Finish", "冲线！"),
            ("1st", "第1名"), ("2nd", "第2名"), ("3rd", "第3名"), ("4th", "第4名"),
            ("3", null), ("1:23", null)
        })
            if (renderer.LocalizedHudLabel(original) != (chinese ? translated : null))
                throw new InvalidOperationException("Wrong race HUD translation for " + original);

        var layer = (ScreenLayer)typeof(FlipsideApp).GetField("menus", flags)!.GetValue(app)!;
        var screens = (Dictionary<string, ScreenItem[]>)typeof(ScreenLayer).GetField("screens", flags)!.GetValue(layer)!;
        var assets = (AssetBank)typeof(FlipsideApp).GetField("assets", flags)!.GetValue(app)!;
        // Some transition frames include stray text outside the score entry buttons.
        foreach (var button in screens["submit"].Where(item => item.Action is not (null or "music" or "sound")))
        {
            var normal = assets.SampleFrame(button.Art);
            var hover = assets.SampleFrame(button.Art, button.Over ?? 0);
            if (hover.Image == normal.Image || hover.Image.Width != normal.Image.Width || hover.Image.Height != normal.Image.Height ||
                hover.OffsetX != normal.OffsetX || hover.OffsetY != normal.OffsetY)
                throw new InvalidOperationException($"Invalid score entry hover frame: {button.Action}");
        }
        var play = screens["title"].Single(item => item.Action == "play");
        string[] raceMenus = ["complete", "paused", "failed", "onlinepause"];
        foreach (string screen in new[] { "title", "settings", "language", "touch-layout" })
        {
            string expectedArt = screen == "title" ? "#258" : "#180";
            foreach (var button in screens[screen].Where(item => item.Action is not (null or "music" or "sound")))
            {
                if (!button.UsesMenuButtonStyle || button.Art != expectedArt || button.Over != play.Over ||
                    button.Scale != play.Scale || button.LabelScale != play.LabelScale ||
                    button.NativeLabel || button.NativeButton || button.Arcade ||
                    (screen == "title" && button.LabelKey is null))
                    throw new InvalidOperationException($"Unexpected menu button style: {screen}/{button.Action}");
            }
        }
        foreach (var item in screens.Values.SelectMany(items => items))
        {
            if (item.LabelKey is { } key && (string.IsNullOrWhiteSpace(item.Label) || item.Label == key))
                throw new InvalidOperationException($"Missing menu translation for {key}.");
            if (item.Key is { } caption && caption.StartsWith("caption.", StringComparison.Ordinal) &&
                (string.IsNullOrEmpty(item.Art) != chinese || (item.Label ?? item.AccessibleName) != app.Localization.Translate(caption)))
                throw new InvalidOperationException($"Expected translated Chinese text or English sprite for {caption}.");
        }

        var show = typeof(FlipsideApp).GetMethod("ShowScreen", flags)!.CreateDelegate<Action<string>>(app);
        foreach (string screen in raceMenus)
        {
            show(screen);
            float? lastY = null;
            foreach (var button in screens[screen].Where(item => item.Action is not null).OrderBy(item => item.Y))
            {
                if (button.Art is not ("#180" or "#181" or "#182" or "#188" or "#189") ||
                    button.Over != 10 || button.LabelKey is null || button.NativeLabel || button.NativeButton || button.Arcade)
                    throw new InvalidOperationException($"Expected a white race button: {screen}/{button.Action}");
                var bounds = LayoutChecks.FindMenuNode(app, button.Action!).Bounds;
                if (bounds.Width != 338 || bounds.Height >= 40 ||
                    (lastY is float y && Math.Abs(bounds.Center.Y - y - 40) > .1f))
                    throw new InvalidOperationException($"Incorrect button width or spacing: {screen}/{button.Action}");
                lastY = bounds.Center.Y;
            }
        }
        void Check(string screen, string id, string zh, string en)
        {
            show(screen);
            string actual = LayoutChecks.FindMenuNode(app, id).Node.AccessibleName;
            if (actual != (chinese ? zh : en))
                throw new InvalidOperationException($"Unexpected {app.Localization.Culture} label for {screen}/{id}: {actual}");
        }
        Check("title", "play", "开始游戏", "Play");
        Check("title", "settings", "设置", "Settings");
        Check("mode", "single", "单人竞速", "1 Player");
        Check("mode", "double", "双人竞速", "2 Player");
        Check("mode", "online", "联机", "Online");
        var online = screens["mode"].Single(item => item.Action == "online");
        var back = screens["mode"].Single(item => item.Action == "back");
        if (online.Art != back.Art || online.Over != back.Over || online.LabelScale != back.LabelScale ||
            online.Arcade != back.Arcade || online.X != back.X || back.Y - online.Y != 40)
            throw new InvalidOperationException("Online and Back should share a button style and a centered column.");
        Check("help", "caption.spin-one", "空中按 ← 或 → 翻转", "Left / Right to spin in the air");
        Check("credits", "caption.programming", "程序", "Programming");
        var version = LayoutChecks.FindMenuNode(app, "credits.version").Node;
        if (version.Visible != (versionLabel is not null) || version.Visible && version.AccessibleName != versionLabel)
            throw new InvalidOperationException("Credits did not reflect the host's display version.");
        Check("scores", "score-next", "下一页", "Next");
        Check("paused", "resume", "继续", "Continue");
        Check("paused", "end", "结束比赛", "End game");
        Check("paused", "settings", "设置", "Settings");
        Check("onlinepause", "resume", "继续", "Continue");
        Check("onlinepause", "end", "离开比赛", "Leave race");
        Check("onlinepause", "settings", "设置", "Settings");
        Check("complete", "caption.total-score", "累计得分", "Total score");
        Check("complete", "next", "继续", "Continue");
        Check("complete", "end", "结束比赛", "End game");
        Check("failed", "restart", "重新挑战", "Retry level");
        Check("failed", "submit", "提交成绩", "Submit score");
        Check("failed", "end", "结束比赛", "End game");
        Check("congrats", "submit", "提交成绩", "Submit score");
        Check("submit", "save-score", "提交", "Submit");
        Check("p1win", "levels", "返回", "Back");
    }
}
