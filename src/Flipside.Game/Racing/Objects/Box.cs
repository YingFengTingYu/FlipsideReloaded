#nullable disable
namespace Flipside.Game.Racing;

internal class Box : ActiveObject
{
    private b2Body body;

    public Box(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        body = newBody(gridX * 2 + 1, gridY * 2 + 1);
        b2PolygonDef shape = new b2PolygonDef();
        shape.SetAsBox(1, 1);
        shape.density = 0.1;
        shape.friction = 1;
        body.CreateShape(shape);
        body.SetMassFromShapes();
    }

    public override void advance()
    {
        applyGravity(body);
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = body.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = body.GetPosition().y * 32 - camera.scrollY;
        camera.drawRotated("box", screenX, screenY, body.GetAngle());
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
    }
}
