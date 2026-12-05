#nullable disable
namespace Flipside.Game.Racing;

internal class Peg : ActiveObject
{
    private b2Body body;

    public Peg(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        body = newBody(gridX * 2, gridY * 2);
        b2CircleDef shape = new b2CircleDef();
        shape.radius = 0.8;
        shape.friction = 1;
        body.CreateShape(shape);
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = body.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = body.GetPosition().y * 32 - camera.scrollY;
        camera.blit("peg", screenX, screenY);
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
    }
}
