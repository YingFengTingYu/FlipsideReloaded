#nullable disable
namespace Flipside.Game.Racing;

internal class Spring
{
    public Fix damping = 0.01;
    public Fix body2ForceFraction = 0.5;
    public b2Body body2;
    public Fix stiffness = 1;
    public b2Vec2 localAnchor1;
    public b2Vec2 localAnchor2;
    public b2Body body1;
    public Fix restLength = 1;

    public Spring(
        b2Body body1,
        b2Body body2,
        b2Vec2 localAnchor1,
        b2Vec2 localAnchor2,
        Fix restLength,
        Fix stiffness
    )
    {
        this.body1 = body1;
        this.body2 = body2;
        this.localAnchor1 = localAnchor1;
        this.localAnchor2 = localAnchor2;
        this.restLength = restLength;
        this.stiffness = stiffness;
    }

    public void advance()
    {
        if (body1 == null || localAnchor1 == null)
        {
            return;
        }
        if (body2 == null || localAnchor2 == null)
        {
            return;
        }
        if ((body1.IsSleeping() || body1.IsStatic()) && (body2.IsSleeping() || body2.IsStatic()))
        {
            return;
        }
        b2Vec2 anchorDelta = body2.GetWorldPoint(localAnchor2);
        anchorDelta.Subtract(body1.GetWorldPoint(localAnchor1));
        if (anchorDelta.LengthSquared() == 0)
        {
            return;
        }
        Fix length = anchorDelta.Length();
        Fix extension = length - restLength;
        b2Vec2 springForce = anchorDelta.Copy();
        springForce.Multiply(stiffness * extension / length);
        if (body2ForceFraction < 1)
        {
            b2Vec2 firstForce = springForce.Copy();
            firstForce.Multiply(1 - body2ForceFraction);
            body1.ApplyForce(firstForce, body1.GetWorldPoint(localAnchor1));
        }
        if (body2ForceFraction > 0)
        {
            b2Vec2 secondForce = springForce.Copy();
            secondForce.Multiply(-body2ForceFraction);
            body2.ApplyForce(secondForce, body2.GetWorldPoint(localAnchor2));
        }
        if (body2ForceFraction < 1)
        {
            body1.m_linearVelocity.Multiply(1 - damping);
            body1.m_angularVelocity *= 1 - damping;
        }
        if (body2ForceFraction > 0)
        {
            body2.m_linearVelocity.Multiply(1 - damping);
            body2.m_angularVelocity *= 1 - damping;
        }
    }
}
