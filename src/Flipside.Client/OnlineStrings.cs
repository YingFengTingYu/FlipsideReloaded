using Flipside.Client.Presentation;
using Flipside.Content;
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
        SetCulture(culture);
    }

    public void SetCulture(string culture) =>
        localization.SetCulture(culture, AssetBank.Id(nameof(FlipsideResources.Online)));

    public string this[string key] => localization.Translate(key);

    public string Format(string key, params object[] arguments) =>
        string.Format(localization.NumberFormat, this[key], arguments);
}
