#nullable disable
namespace Flipside.Game.Racing;

internal class WreckingBall : ActiveObject
{
    private List<Fix> angleHistory = [];

    private b2RevoluteJoint hingeJoint;

    private b2Body hingeAnchor;

    private b2Body body;

    private Fix escapeCooldown = 0;

    public WreckingBall(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        body = newBody((gridX + 0.5) * 2, (gridY + 3.5) * 2);
        hingeAnchor = newBody((gridX + 0.5) * 2, (gridY + 0.5) * 2);
        b2CircleDef ballShape = new b2CircleDef();
        ballShape.radius = 1;
        ballShape.density = 3;
        ballShape.friction = 1;
        ballShape.restitution = 1.5;
        body.CreateShape(ballShape);
        body.SetMassFromShapes();
        body.SetAngularVelocity(0.01);
        b2RevoluteJointDef hingeDefinition = new b2RevoluteJointDef();
        hingeDefinition.body1 = body;
        hingeDefinition.body2 = hingeAnchor;
        hingeDefinition.localAnchor1 = new b2Vec2(0, -6 + ((Fix)4 / 32));
        hingeJoint = makeJoint(hingeDefinition) as b2RevoluteJoint;
    }

    public override void advance()
    {
        if (FixMath.Abs(body.GetAngle()) < FixMath.PI / 4)
        {
            Fix targetAngularVelocity = RaceMath.Sign(body.GetAngularVelocity()) * 1.2;
            body.SetAngularVelocity(
                RaceMath.MoveTowards(body.GetAngularVelocity(), targetAngularVelocity, 0.1)
            );
        }
        applyGravity(body);
        body.WakeUp();
        if (escapeCooldown > 0)
        {
            escapeCooldown -= 1;
        }
        if (game.frameNumber % 10 == 0)
        {
            angleHistory.Add(body.GetAngle());
            if (angleHistory.Count > 100)
            {
                angleHistory.RemoveRange(0, (int)(angleHistory.Count - 100));
            }
            if (
                angleHistory.Count >= 100
                && FixMath.Abs(angleHistory[0] - angleHistory[24]) < 5 * FixMath.PI / 180
                && FixMath.Abs(angleHistory[0] - angleHistory[49]) < 5 * FixMath.PI / 180
                && FixMath.Abs(angleHistory[0] - angleHistory[74]) < 5 * FixMath.PI / 180
                && FixMath.Abs(angleHistory[0] - angleHistory[99]) < 5 * FixMath.PI / 180
            )
            {
                if (escapeCooldown < 1)
                {
                    body.SetAngularVelocity(50 * RaceMath.Sign(body.GetAngle()));
                    escapeCooldown = 200;
                }
            }
        }
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = hingeAnchor.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = hingeAnchor.GetPosition().y * 32 - camera.scrollY;
        camera.drawRotated("wreckingBall", screenX, screenY, body.GetAngle());
        camera.blit("hangingPlatformAnchor", screenX, screenY);
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        foreach (Fix angle in angleHistory)
            hash.Add(angle);
        hash.Add(escapeCooldown);
    }
}
