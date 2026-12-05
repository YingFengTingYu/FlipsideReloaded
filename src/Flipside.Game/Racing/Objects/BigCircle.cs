#nullable disable
namespace Flipside.Game.Racing;

internal class BigCircle : ActiveObject
{
    private b2Body body;

    public BigCircle(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        body = newBody(gridX * 2, gridY * 2);
        b2CircleDef shape = new b2CircleDef();
        shape.radius = 2;
        shape.friction = 1;
        shape.density = 0.05;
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
        camera.blit("bigCircle4", screenX, screenY);
        camera.drawRotated("bigCircle3", screenX, screenY, body.GetAngle());
        camera.drawRotated("bigCircle2", screenX, screenY, body.GetAngle());
        camera.blit("bigCircle1", screenX, screenY);
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
    }
}
