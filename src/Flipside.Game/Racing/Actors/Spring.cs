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
    private readonly b2Vec2 anchor1 = new();
    private readonly b2Vec2 anchor2 = new();
    private readonly b2Vec2 force = new();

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
        if (body1 == null || localAnchor1 == null || body2 == null || localAnchor2 == null)
            return;
        if ((body1.IsSleeping() || body1.IsStatic()) && (body2.IsSleeping() || body2.IsStatic()))
            return;

        body1.GetWorldPoint(localAnchor1, anchor1);
        body2.GetWorldPoint(localAnchor2, anchor2);
        Fix dx = anchor2.x - anchor1.x;
        Fix dy = anchor2.y - anchor1.y;
        Fix squared = dx * dx + dy * dy;
        if (squared == 0)
            return;

        // Scale the complete spring force before sharing it between bodies.
        // Combining the two factors would change fixed-point rounding.
        Fix length = FixMath.Sqrt(squared);
        Fix scale = stiffness * (length - restLength) / length;
        Fix fx = dx * scale, fy = dy * scale;
        if (body2ForceFraction < 1)
        {
            Fix fraction = 1 - body2ForceFraction;
            force.Set(fx * fraction, fy * fraction);
            body1.ApplyForce(force, anchor1);
        }
        if (body2ForceFraction > 0)
        {
            force.Set(fx * -body2ForceFraction, fy * -body2ForceFraction);
            body2.ApplyForce(force, anchor2);
        }
        Fix retained = 1 - damping;
        if (body2ForceFraction < 1)
        {
            body1.m_linearVelocity.Multiply(retained);
            body1.m_angularVelocity *= retained;
        }
        if (body2ForceFraction > 0)
        {
            body2.m_linearVelocity.Multiply(retained);
            body2.m_angularVelocity *= retained;
        }
    }
}
