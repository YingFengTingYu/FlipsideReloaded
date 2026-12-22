using Flipside.Client.Presentation;
using WindEngine;
using WindEngine.Resources;

namespace Flipside.Client;

internal sealed class OnlineStrings
{
    private readonly Localization localization;

    // All Chinese locales share the existing Simplified Chinese content.
    internal static string CultureFor(string language) =>
        new LocalizationFallback(["en"], useChineseScriptParents: false)
            .FindBestMatch([language], ["zh", "en"]) == "zh" ? "zh-Hans" : "en";

    public OnlineStrings(Localization localization, string culture)
    {
        this.localization = localization;
        var online = new ResourceId(AssetBank.PackageName, "Online");
        ResourceId[] tables = culture == "en" ? [online] : [online, new(AssetBank.PackageName, "OnlineEnglish")];
        localization.SetCulture(culture, tables);
    }

    public string this[string key] => localization.Translate(key);

    public string Format(string key, params object[] arguments) =>
        string.Format(localization.NumberFormat, this[key], arguments);
}
