using System.Text.Json;
using System.Text.Json.Serialization;
using Flipside.Client.Presentation;
using Flipside.Content;
using Flipside.Game;
using WindEngine;
using WindEngine.Resources;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    private TitleDemo? titleDemo;
    private TitleRaceFrame? demoOpening;

    private void PrepareDemo()
    {
        if (titleDemo is not null)
            return;
        if (demoOpening is null)
        {
            using var opening = Resources.Get<BinaryResource>(AssetBank.Id(nameof(FlipsideResources.TitleOpening))).Load();
            demoOpening = JsonSerializer.Deserialize(opening.Value.Bytes.Span, TitleFrameJson.Default.TitleRaceFrame)
                ?? throw new InvalidDataException("Empty title demo opening frame.");
        }
        titleDemo = new TitleDemo(demoOpening);
    }

    private void StopDemo()
    {
        titleDemo?.Dispose();
        titleDemo = null;
        demo = false;
    }
}

[JsonSerializable(typeof(TitleRaceFrame))]
internal sealed partial class TitleFrameJson : JsonSerializerContext;
