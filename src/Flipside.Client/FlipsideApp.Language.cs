using System.Diagnostics;
using Flipside.Client.Presentation;
using WindEngine.IO;
using WindEngine.Resources;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    private const string LanguageKey = "flipside.language";
    private string language = "system";

    private void LoadLanguage()
    {
        try
        {
            if (Registry.GetString(LanguageKey) is string saved && saved is "zh-Hans" or "en")
                language = saved;
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not read the language setting. " + error.Message);
            ReportSave("save.settings", "save.read-error");
        }
    }

    private string ResolveLanguage(string choice) =>
        choice == "system" ? OnlineStrings.CultureFor(GetSystemLanguage()) : choice;

    private ScreenLayer CreateMenuLayer()
    {
        using var layout = Resources.Get<BinaryResource>(new ResourceId(AssetBank.PackageName, "Layout")).Load();
        using var layouts = new ReadOnlyMemoryStream(layout.Value.Bytes);
        bool chinese = Localization.Culture == "zh-Hans";
        if (chinese)
            menuFont ??= Fonts.Create(Resources.Get<FontStyle>(new ResourceId(AssetBank.PackageName, "MenuType")), 24);
        var displayFont = chinese ? menuFont : null;
        renderer.SetHudLanguage(onlineStrings, displayFont);
        return new ScreenLayer(UI, assets, layouts, QueueAction, uiFont, Localization, displayFont);
    }

    private void SelectLanguage(string choice)
    {
        string culture = ResolveLanguage(choice);
        if (culture != Localization.Culture)
        {
            onlineStrings.SetCulture(culture);
            // Screen layouts resolve both text and sprite captions when loaded.
            var replacement = CreateMenuLayer();
            replacement.SetViewport(viewport);
            menus.Dispose();
            menus = replacement;
            lobby.RefreshLanguage();
        }

        // Keep an explicit choice even if it matches the current system language.
        language = choice;
        SaveSetting(() => Registry.SetString(LanguageKey, choice));
        ShowScreen("settings");
    }
}
