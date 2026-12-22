using WindEngine.App.Storage;
using System.Reflection;
using Flipside.Client;
using Flipside.Network;
using WindEngine;
using WindEngine.UI.Controls;

internal static class LanguageChecks
{
    public static void Run()
    {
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
                { SystemLanguageProvider = () => language, Storage = storage });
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
            if (app.Localization.Translate("touch.stick-follow") != (chinese ? "摇杆位置：跟随手指" : "Stick position: Follow finger") ||
                app.Localization.Translate("touch.stick-fixed") != (chinese ? "摇杆位置：全固定" : "Stick position: Fixed"))
                throw new InvalidOperationException("The stick position options did not match the interface language.");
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
        Console.WriteLine("English, Simplified Chinese and fallback lobby text, input errors and accessibility passed.");
    }
}
