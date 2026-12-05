#nullable disable
namespace Flipside.Game.Racing;

internal class Trapdoor : ActiveObject
{
    private Fix number = 0;

    private b2Body hingeAnchor;

    private b2Body body;

    private bool buttonRestState = false;

    public Trapdoor(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        body = newBody((gridX + 1) * 2, gridY * 2 + 0.2);
        hingeAnchor = newBody((gridX + 1) * 2, gridY * 2 + 0.2);
        b2PolygonDef shape = new b2PolygonDef();
        shape.SetAsOrientedBox(3, 0.2, new b2Vec2(-3, 0));
        shape.vertices[3].x += 0.1;
        shape.density = 0.05;
        shape.friction = 1;
        shape.restitution = 0;
        shape.filter.maskBits = ~0x8000u;
        body.CreateShape(shape);
        body.SetMassFromShapes();
        b2RevoluteJointDef hingeDefinition = new b2RevoluteJointDef();
        hingeDefinition.body1 = body;
        hingeDefinition.body2 = hingeAnchor;
        hingeDefinition.localAnchor1 = new b2Vec2();
        hingeDefinition.localAnchor2 = new b2Vec2();
        hingeDefinition.enableLimit = true;
        hingeDefinition.lowerAngle = 0;
        hingeDefinition.upperAngle = FixMath.PI / 2;
        makeJoint(hingeDefinition);
    }

    public override void advance()
    {
        if (game.Buttons[(int)(number)] != buttonRestState)
        {
            if (body.GetAngle() > -FixMath.PI / 2)
            {
                body.SetAngularVelocity(-10);
                body.WakeUp();
            }
            else
            {
                body.SetAngularVelocity(0);
            }
        }
        else if (body.GetAngle() < 0)
        {
            body.SetAngularVelocity(10);
            body.WakeUp();
        }
        else
        {
            body.SetAngularVelocity(0);
            body.SetXForm(hingeAnchor.GetPosition(), 0);
            body.PutToSleep();
        }
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = body.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = body.GetPosition().y * 32 - camera.scrollY;
        camera.drawRotated("trapdoor", screenX, screenY, body.GetAngle());
        screenX = hingeAnchor.GetPosition().x * 32 - camera.scrollX;
        screenY = hingeAnchor.GetPosition().y * 32 - camera.scrollY;
        camera.drawRotated("drawbridge2", screenX, screenY, body.GetAngle());
        b2Vec2 lightPosition = body.GetWorldPoint(new b2Vec2(-4.87, -0.12));
        screenX = lightPosition.x * 32 - camera.scrollX;
        screenY = lightPosition.y * 32 - camera.scrollY;
        camera.blit(
            game.Buttons[(int)(number)] ? "smallGreenLight" : "smallPurpleLight",
            screenX,
            screenY
        );
    }

    public void setup(Fix buttonNumber, bool restState)
    {
        this.number = buttonNumber;
        this.buttonRestState = restState;
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        hash.Add(number);
        hash.Add(buttonRestState);
    }
}
