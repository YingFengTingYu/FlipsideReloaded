#nullable disable
namespace Flipside.Game.Racing;

internal class Turnstile : ActiveObject
{
    private b2Body body;

    public Turnstile(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        Fix centerX = gridX * 64 / 32;
        Fix centerY = gridY * 64 / 32;
        b2BodyDef bodyDefinition = new b2BodyDef();
        bodyDefinition.position.Set(centerX, centerY);
        body = CreateBody(bodyDefinition);
        b2PolygonDef bladeShape = new b2PolygonDef();
        Fix bladeIndex = 0;
        while (bladeIndex < 3)
        {
            Fix bladeAngle = FixMath.PI * 2 * bladeIndex / 3;
            bladeShape.SetAsOrientedBox(
                ((Fix)70 / 32),
                ((Fix)8 / 32),
                new b2Vec2(
                    FixMath.Cos(bladeAngle) * ((Fix)70 / 32),
                    FixMath.Sin(bladeAngle) * ((Fix)70 / 32)
                ),
                bladeAngle
            );
            bladeShape.density = 4;
            bladeShape.restitution = 0.8;
            bladeShape.filter.maskBits = ~0x8000u;
            body.CreateShape(bladeShape);
            bladeIndex++;
        }
        body.SetMassFromShapes();
        b2Body anchor = CreateBody(bodyDefinition);
        b2RevoluteJointDef hingeDefinition = new b2RevoluteJointDef();
        hingeDefinition.body1 = body;
        hingeDefinition.body2 = anchor;
        hingeDefinition.localAnchor1 = new b2Vec2();
        hingeDefinition.localAnchor2 = new b2Vec2();
        makeJoint(hingeDefinition);
    }

    public override void advance()
    {
        applyGravity(body);
        if (!body.IsSleeping())
        {
            body.SetAngularVelocity(RaceMath.MoveTowards(body.GetAngularVelocity(), 0, 0.0005));
        }
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = body.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = body.GetPosition().y * 32 - camera.scrollY;
        camera.drawRotated("turnstileBlade", screenX, screenY, body.GetAngle());
        camera.drawRotated(
            "turnstileBlade",
            screenX,
            screenY,
            body.GetAngle() + FixMath.PI * ((Fix)2 / 3)
        );
        camera.drawRotated(
            "turnstileBlade",
            screenX,
            screenY,
            body.GetAngle() + FixMath.PI * ((Fix)4 / 3)
        );
        camera.drawRotated("turnstileCenter1", screenX, screenY, body.GetAngle());
        camera.drawRotated("turnstileCenter2", screenX, screenY, body.GetAngle());
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
    }
}
