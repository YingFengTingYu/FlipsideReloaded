namespace Flipside.Game;

public readonly record struct RaceDraw(string Sprite, float X, float Y, float Rotation = 0, float Opacity = 1,
    bool Additive = false, float ScaleX = 1, float ScaleY = 1, bool IsLine = false,
    float EndX = 0, float EndY = 0, uint Rgb = 0xffffff, float LineWidth = 1, string? Text = null,
    float White = 0, int LightRadius = 0, bool TextLeft = false, bool Screen = false, bool Lighten = false);

public readonly record struct RaceView(int ScrollX, int ScrollY, int Lap, int Rank, int TimeFrames, string Overlay, int OverlayAge);
