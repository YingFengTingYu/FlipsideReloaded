using Flipside.Client.Presentation;
using WindEngine;
using WindEngine.Resources;

namespace Flipside.Client;

internal sealed class OnlineStrings
{
    private readonly Localization localization;

    public OnlineStrings(Localization localization, string systemLanguage)
    {
        this.localization = localization;
        var english = new ResourceId(AssetBank.PackageName, "OnlineEnglish");
        if (systemLanguage.Split('-')[0].Equals("zh", StringComparison.OrdinalIgnoreCase))
            localization.SetCulture("zh-Hans", new ResourceId(AssetBank.PackageName, "OnlineChinese"), english);
        else
            localization.SetCulture("en", english);
    }

    public string this[string key] => localization.Translate(key);

    public string Format(string key, params object[] arguments) =>
        string.Format(localization.NumberFormat, this[key], arguments);
}
