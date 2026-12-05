namespace Flipside.Game.Racing;

/// <summary>A convex support function used by the Box2D distance query.</summary>
public interface IB2SupportMap
{
    void Support(b2XForm transform, Fix directionX, Fix directionY, b2Vec2 destination);
    b2Vec2 GetFirstVertex(b2XForm transform);
}
