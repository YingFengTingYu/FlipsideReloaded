Sampler2D<float4> SourceTexture;

cbuffer RaceSpriteConstants
{
    float4 WhiteAmount;
    float4 PaneSize;
    float4 AtlasSize;
    float4 LightInfo;
    float4 CoverageClip;
    float4 LightSprite;
    float4 LightTransform;
};

struct VertexInput
{
    float2 Position : POSITION;
    float2 TexCoord : TEXCOORD0;
    float4 Color : COLOR0;
};

struct PixelInput
{
    float4 Position : SV_Position;
    float2 TexCoord : TEXCOORD0;
    float4 Color : COLOR0;
};

PixelInput VSMain(VertexInput input)
{
    PixelInput output;
    output.Position = float4(input.Position, 0.0, 1.0);
    output.TexCoord = input.TexCoord;
    output.Color = input.Color;
    return output;
}

float4 ColorBytes(float4 color)
{
    return floor(saturate(color) * 255.0 + 0.5);
}

float4 Whiten(float4 color)
{
    float4 bytes = ColorBytes(color);
    float amount = floor(saturate(WhiteAmount.x) * 255.0 + 0.5);
    bytes.rgb += floor((max(0.0, bytes.a - bytes.rgb) * amount + 127.0) / 255.0);
    return bytes / 255.0;
}

float4 PSWhite(PixelInput input) : SV_Target
{
    return Whiten(SourceTexture.Sample(input.TexCoord)) * input.Color;
}

// GL and Deko3D expose render-target textures with an inverted V coordinate.
float2 AtlasOrientation(float2 uv)
{
#ifdef WIND_RT_FLIP_Y
    uv.y = 1.0 - uv.y;
#endif
    return uv;
}

float4 ReadAtlasPixel(float2 texelCenter)
{
    return SourceTexture.SampleLevel(AtlasOrientation(texelCenter / AtlasSize.xy), 0.0);
}

float4 PSPresent(PixelInput input) : SV_Target
{
    // Scene targets retain capacity when the logical pane shrinks.
    float2 pixel = AtlasOrientation(input.TexCoord) * PaneSize.zw;
    pixel = clamp(pixel, 0.5, PaneSize.xy - 0.5);
    return SourceTexture.SampleLevel(AtlasOrientation(pixel / PaneSize.zw), 0.0) * input.Color;
}

float4 PSLighten(PixelInput input) : SV_Target
{
    float2 center = floor(AtlasOrientation(input.TexCoord) * AtlasSize.xy) + 0.5;
    float4 destination = ColorBytes(ReadAtlasPixel(center));
    float4 source = ColorBytes(ReadAtlasPixel(center + float2(PaneSize.x, 0.0)));

    // Premultiplied foreground for a normal source-over draw onto the accumulated pane.
    float3 overlap = max(source.rgb * destination.a, destination.rgb * source.a);
    float3 foreground = floor((source.rgb * (255.0 - destination.a) + overlap + 127.0) / 255.0);
    return float4(foreground, source.a) / 255.0 * input.Color;
}

bool IsBright(float2 pixel)
{
    float2 uv = AtlasOrientation((pixel + 0.5) / PaneSize.zw);
    float3 rgb = ColorBytes(SourceTexture.SampleLevel(uv, 0.0)).rgb;
    return all(rgb > float3(150.0, 110.0, 210.0));
}

float CountBrightPixels()
{
    float2 clipMin = max(CoverageClip.xy, 0.0);
    float2 clipMax = min(CoverageClip.zw, PaneSize.xy);
    float2 lightCenter = LightInfo.xy;
    if (any(lightCenter < clipMin) || any(lightCenter >= clipMax))
        return 0.0;

    float2 centerPixel = floor(lightCenter);
    if (!IsBright(centerPixel))
        return 0.0;

    float radius = max(floor(LightInfo.z), 0.0);
    float2 start = max(centerPixel - radius, clipMin);
    float2 end = min(centerPixel + radius + 1.0, clipMax);
    float qualifying = 0.0;
    for (float y = start.y; y < end.y; y += 1.0)
    {
        for (float x = start.x; x < end.x; x += 1.0)
        {
            qualifying += IsBright(float2(x, y)) ? 1.0 : 0.0;
        }
    }
    return qualifying;
}

float4 PSMeasure(PixelInput input) : SV_Target
{
    // Write one opaque texel per light. Store the integer count, not a rounded
    // 8-bit coverage fraction, so that a partially covered light keeps its size.
    float count = CountBrightPixels();
    float upper = floor(count / 256.0);
    float high = floor(upper / 256.0);
    return float4(count - upper * 256.0, upper - high * 256.0, high, 255.0) / 255.0;
}

float4 PSCoverage(PixelInput input) : SV_Target
{
    float3 bytes = ColorBytes(ReadAtlasPixel(float2(LightInfo.w + 0.5, 0.5))).rgb;
    float count = dot(bytes, float3(1.0, 256.0, 65536.0));
    if (count <= 0.0)
        return 0.0;

    float boxSide = 2.0 * LightInfo.z + 1.0;
    float coverage = count / (boxSide * boxSide);
    float2 delta = AtlasOrientation(input.TexCoord) * AtlasSize.xy - LightInfo.xy;
    float2 source = float2(dot(LightTransform.xy, delta), dot(LightTransform.zw, delta)) / coverage - LightSprite.xy;
    if (any(source < 0.0) || any(source >= LightSprite.zw))
        return 0.0;

    // Clamp to source texel centers so the right-hand atlas slot cannot bleed.
    float2 coordinate = clamp(source, 0.5, LightSprite.zw - 0.5) + float2(PaneSize.x, 0.0);
    float4 color = ReadAtlasPixel(coordinate);
    return (WhiteAmount.x > 0.0 ? Whiten(color) : color) * input.Color;
}
