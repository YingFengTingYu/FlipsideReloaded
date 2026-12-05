namespace Flipside.Game.Racing;

/// <summary>The host's optional vector drawing surface for the physics debugger.</summary>
public interface b2DebugSurface
{
    void Clear();
    void LineStyle(Fix width, uint color, Fix alpha);
    void BeginFill(uint color, Fix alpha);
    void EndFill();
    void MoveTo(Fix x, Fix y);
    void LineTo(Fix x, Fix y);
    void DrawCircle(Fix x, Fix y, Fix radius);
}
