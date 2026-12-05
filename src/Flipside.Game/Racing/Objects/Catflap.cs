#nullable disable
namespace Flipside.Game.Racing;

internal class Catflap : ActiveObject
{
    private b2Body flap;

    private b2Body upperAnchor;

    private b2Body hinge;

    private Spring returnSpring;

    public Catflap(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        Fix centerX = (gridX + 0.5) * 64 / 32;
        Fix hingeY = (gridY + 1) * 64 / 32;
        Fix tileSize = ((Fix)64 / 32);
        b2BodyDef bodyDefinition = new b2BodyDef();
        bodyDefinition.position.Set(centerX, hingeY - tileSize * 1.5);
        flap = CreateBody(bodyDefinition);
        bodyDefinition.position.Set(centerX, hingeY - tileSize * 3);
        upperAnchor = CreateBody(bodyDefinition);
        bodyDefinition.position.Set(centerX, hingeY);
        hinge = CreateBody(bodyDefinition);
        b2PolygonDef flapShape = new b2PolygonDef();
        flapShape.SetAsBox(((Fix)8 / 32), tileSize * 1.5);
        flapShape.density = 0.1;
        flapShape.friction = 0.8;
        flapShape.filter.maskBits = ~0x8000u;
        flap.CreateShape(flapShape);
        flap.SetMassFromShapes();
        b2RevoluteJointDef hingeDefinition = new b2RevoluteJointDef();
        hingeDefinition.body1 = flap;
        hingeDefinition.body2 = hinge;
        hingeDefinition.localAnchor1 = new b2Vec2(0, tileSize * 1.5);
        hingeDefinition.localAnchor2 = new b2Vec2();
        hingeDefinition.lowerAngle = -FixMath.PI / 2;
        hingeDefinition.upperAngle = FixMath.PI / 2;
        hingeDefinition.enableLimit = true;
        makeJoint(hingeDefinition);
        returnSpring = new Spring(
            flap,
            upperAnchor,
            new b2Vec2(0, -tileSize * 1.5),
            new b2Vec2(),
            0,
            1
        );
    }

    public override void advance()
    {
        applyGravity(flap);
        returnSpring.advance();
        if (!flap.IsSleeping())
        {
            flap.SetXForm(flap.GetPosition(), RaceMath.MoveTowards(flap.GetAngle(), 0, 0.001));
        }
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = hinge.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = hinge.GetPosition().y * 32 - camera.scrollY;
        camera.drawRotated("catflapBody", screenX, screenY, flap.GetAngle());
        camera.blit("catflapHinge", screenX, screenY);
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
    }
}
