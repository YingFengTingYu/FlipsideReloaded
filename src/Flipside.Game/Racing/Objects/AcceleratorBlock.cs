#nullable disable
using Flipside.Content;
namespace Flipside.Game.Racing;

internal class AcceleratorBlock : ActiveObject
{
    public Fix glow = 0;

    public b2Vec2 boostDirection;

    public Fix orientation;

    private b2Body body;

    public Fix tileX;

    public Fix tileY;

    public bool reversed;

    public Fix lastFrame = 0;

    public string spriteName;
    private string[] frames;

    public AcceleratorBlock(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        tileX = gridX;
        tileY = gridY;
        body = newBody(gridX * 2 + 1, gridY * 2 + 1);
        body.SetUserData(
            new BodyTags
            {
                acceleratorBlock = this,
                activeObject = this,
                contactMade = true,
                contactHeld = true,
            }
        );
        b2PolygonDef shape = new b2PolygonDef();
        shape.SetAsBox(1, 1);
        shape.friction = 1;
        body.CreateShape(shape);
        game.acceleratorLastSound = -100;
    }

    public override void advance()
    {
        base.advance();
        if (game.frameNumber != lastFrame)
        {
            lastFrame = game.frameNumber;
            glow -= 1;
        }
    }

    private void ApplyBoost(b2Body contactedBody)
    {
        if (boostDirection == null)
        {
            return;
        }
        Fix forceX = boostDirection.x, forceY = boostDirection.y;
        if (
            RaceMath.Truth(contactedBody.m_userData)
            && RaceMath.Truth(((BodyTags)contactedBody.m_userData).chunk)
        )
        {
            forceX *= 0.05;
            forceY *= 0.05;
        }
        if (
            RaceMath.Truth(contactedBody.m_userData)
            && RaceMath.Truth(((BodyTags)contactedBody.m_userData).car)
        )
        {
            contactedBody = ((BodyTags)contactedBody.m_userData).car.axle;
        }
        contactedBody.ApplyCenterForce(forceX, forceY);
        if (
            RaceMath.Truth(contactedBody.m_userData)
            && RaceMath.Truth(((BodyTags)contactedBody.m_userData).car)
        )
        {
            (((BodyTags)contactedBody.m_userData).car as Car).boostTime = 600;
        }
        glow = 6;
        if (
            game.acceleratorLastSound < game.frameNumber - 10
            && game.onScreen(contactedBody.GetPosition().x * 32, contactedBody.GetPosition().y * 32)
        )
        {
            game.acceleratorLastSound = game.frameNumber;
            game.PlaySound(nameof(FlipsideResources.SoundAccelerator));
        }
    }

    public void setup(Fix direction, bool reverse)
    {
        this.orientation = direction;
        this.reversed = reverse;
        spriteName =
            "accelerator"
            + new[] { "Floor", "RHWall", "Ceiling", "LHWall" }[(int)direction]
            + (reverse ? "2" : "1");
        frames = game.BlockFrames(spriteName);

        Fix strength = 200;
        boostDirection = new b2Vec2(
            new Fix[] { strength, 0, -strength, 0 }[(int)direction],
            new Fix[] { 0, -strength, 0, strength }[(int)direction]
        );
        if (reverse)
        {
            boostDirection.Multiply(-1);
        }
    }

    public override void contactMade(b2ContactPoint contact)
    {
        ApplyBoost(contact.shape1.m_body == body ? contact.shape2.m_body : contact.shape1.m_body);
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = tileX * 64 - camera.scrollX;
        Fix screenY = tileY * 64 - camera.scrollY;
        int frame = glow > 0 ? 8 - (int)glow : game.frameNumber % 2;
        camera.blit(frames[frame], screenX, screenY);
    }

    public override void contactHeld(b2ContactPoint contact)
    {
        ApplyBoost(contact.shape1.m_body == body ? contact.shape2.m_body : contact.shape1.m_body);
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        hash.Add(glow);
        hash.Add(orientation);
        hash.Add(tileX);
        hash.Add(tileY);
        hash.Add(reversed);
        hash.Add(lastFrame);
        hash.Add(spriteName);
    }
}
