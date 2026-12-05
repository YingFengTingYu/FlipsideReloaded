#nullable disable
namespace Flipside.Game.Racing;

internal class ForceBlock : ActiveObject
{
    public Fix glow = 0;

    public string blockImage;

    private b2Body body;

    private Fix tileX;

    private Fix tileY;

    public Fix lastFrame = 0;

    public ForceBlock(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        tileX = gridX;
        tileY = gridY;
        body = newBody((gridX + 0.5) * 2, (gridY + 0.5) * 2);
        body.SetUserData(
            new BodyTags
            {
                forceBlock = this,
                activeObject = this,
                contactMade = true,
            }
        );
        game.forceLastSound = 0;
    }

    public override void advance()
    {
        base.advance();
        if (game.frameNumber != lastFrame)
        {
            lastFrame = game.frameNumber;
            if (glow > 0)
            {
                glow -= 1;
            }
        }
        if (game.frameNumber != game.forceLastFrame)
        {
            game.forceLastFrame = game.frameNumber;
            if (game.forceDisabled > 0)
            {
                game.forceDisabled -= 1;
            }
        }
    }

    public void setup(Fix shapeVariant)
    {
        b2PolygonDef shape = new b2PolygonDef();
        if (shapeVariant == 0)
        {
            shape.SetAsBox(1, 1);
        }
        else
        {
            shape.vertexCount = 3;
            int vertex = 0;
            if (shapeVariant != 1)
            {
                shape.vertices[vertex++] = new b2Vec2(-1, -1);
            }
            if (shapeVariant != 2)
            {
                shape.vertices[vertex++] = new b2Vec2(1, -1);
            }
            if (shapeVariant != 3)
            {
                shape.vertices[vertex++] = new b2Vec2(1, 1);
            }
            if (shapeVariant != 4)
            {
                shape.vertices[vertex++] = new b2Vec2(-1, 1);
            }
        }
        shape.restitution = 0;
        body.CreateShape(shape);
        blockImage = "forceBlock" + (shapeVariant + 1);
    }

    public override void contactMade(b2ContactPoint contact)
    {
        if (game.forceDisabled > 0)
        {
            return;
        }
        b2Body contactedBody =
            contact.shape1.m_body == body ? contact.shape2.m_body : contact.shape1.m_body;
        b2Vec2 pushForce = contact.normal.Copy();
        pushForce.Multiply(3000);
        if (
            RaceMath.Truth(contactedBody.m_userData)
            && RaceMath.Truth(((BodyTags)contactedBody.m_userData).car)
        )
        {
            contactedBody = (((BodyTags)contactedBody.m_userData).car as Car).axle;
            (((BodyTags)contactedBody.m_userData).car as Car).downforceDisabled = 20;
        }
        contactedBody.ApplyForce(pushForce, contactedBody.GetWorldCenter());
        game.forceDisabled = 2;
        glow = 6;
        if (
            game.forceLastSound < game.frameNumber - 10
            && game.onScreen(body.GetPosition().x * 32, body.GetPosition().y * 32)
        )
        {
            game.forceLastSound = game.frameNumber;
            game.PlaySound("forceBlock");
        }
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = tileX * 64 - camera.scrollX;
        Fix screenY = tileY * 64 - camera.scrollY;
        Fix animationFrame = glow > 0 ? 9 - glow : game.frameNumber % 2 + 1;
        camera.blit(blockImage + "-" + animationFrame, screenX, screenY);
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        hash.Add(glow);
        hash.Add(blockImage);
        hash.Add(tileX);
        hash.Add(tileY);
        hash.Add(lastFrame);
    }
}
