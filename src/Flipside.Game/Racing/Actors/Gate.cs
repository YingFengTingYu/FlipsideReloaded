#nullable disable
namespace Flipside.Game.Racing;

internal class Gate
{
    public Fix startProjection;
    public b2Vec2 tangent;
    public Gate lastGate;
    public Fix index;
    public Gate nextGate;
    public bool isLast = false;
    public b2Vec2 startPoint;
    public b2Vec2 endPoint;
    public bool isFirst = false;
    public b2Vec2 normal;
    public Fix endProjection;
    public Fix normalProjection;
    public b2Vec2 centerPoint;

    public Gate(Fix index)
    {
        this.index = index;
    }

    public bool aligned(b2Vec2 position)
    {
        Fix projection = b2Math.b2Dot(position, tangent);
        return startProjection <= projection && endProjection >= projection;
    }

    public b2Vec2 ClosestPoint(b2Vec2 position)
    {
        Fix projection = b2Math.b2Dot(position, tangent);
        if (projection < startProjection)
        {
            projection = startProjection;
        }
        if (projection > endProjection)
        {
            projection = endProjection;
        }
        return new b2Vec2(
            tangent.x * projection + normal.x * normalProjection,
            tangent.y * projection + normal.y * normalProjection
        );
    }

    public bool after(b2Vec2 position)
    {
        return b2Math.b2Dot(normal, position) > normalProjection;
    }

    public Fix fromLast(b2Vec2 position)
    {
        b2Vec2 previousPoint = lastGate.ClosestPoint(position);
        b2Vec2 currentPoint = ClosestPoint(position);
        b2Vec2 gateDelta = currentPoint.Copy();
        gateDelta.Subtract(previousPoint);
        b2Vec2 positionDelta = position.Copy();
        positionDelta.Subtract(previousPoint);
        return positionDelta.Length() / gateDelta.Length();
    }

    public void setPosition(Fix column, Fix row, bool isStart)
    {
        if (isStart)
        {
            startPoint = new b2Vec2(column * 64 / 32, row * 64 / 32);
        }
        else
        {
            endPoint = new b2Vec2(column * 64 / 32, row * 64 / 32);
        }
        if (startPoint != null && endPoint != null)
        {
            tangent = new b2Vec2(endPoint.x - startPoint.x, endPoint.y - startPoint.y);
            tangent.Normalize();
            startProjection = b2Math.b2Dot(tangent, startPoint);
            endProjection = b2Math.b2Dot(tangent, endPoint);
            normal = new b2Vec2(-tangent.y, tangent.x);
            normalProjection = b2Math.b2Dot(normal, startPoint);
            centerPoint = new b2Vec2(
                (startPoint.x + endPoint.x) / 2,
                (startPoint.y + endPoint.y) / 2
            );
        }
    }
}
