#nullable disable
using Flipside.Content;
namespace Flipside.Game.Racing;

internal class Button : ActiveObject
{
    private Spring returnSpring;

    private Fix number = 0;

    private Fix remainingPressFrames = 0;

    private b2Body body;

    private Fix pressThresholdY;

    private Fix lastFrame = 0;

    public Button(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        body = newBody((gridX + 0.5) * 2, (gridY + 1) * 2 - 0.2);
        b2Body anchor = newBody((gridX + 0.5) * 2, (gridY + 1) * 2 - 0.2);
        b2PolygonDef shape = new b2PolygonDef();
        shape.SetAsBox(1, 0.2);
        shape.vertices[0].x += 0.2;
        shape.vertices[1].x -= 0.2;
        shape.density = 0.5;
        shape.friction = 0.5;
        shape.filter.maskBits = ~0x8000u;
        body.CreateShape(shape);
        body.SetMassFromShapes();
        b2PrismaticJointDef guideJoint = new b2PrismaticJointDef();
        guideJoint.body1 = anchor;
        guideJoint.body2 = body;
        guideJoint.localAnchor1 = new b2Vec2();
        guideJoint.localAnchor2 = new b2Vec2();
        guideJoint.localAxis1 = new b2Vec2(0, 1);
        guideJoint.enableLimit = true;
        guideJoint.upperTranslation = 0.4;
        guideJoint.lowerTranslation = 0;
        makeJoint(guideJoint);
        returnSpring = new Spring(body, anchor, new b2Vec2(), new b2Vec2(0, -1), 0.8, 10);
        pressThresholdY = (gridY + 1) * 2;
    }

    public override void advance()
    {
        returnSpring.advance();
        if (game.frameNumber != lastFrame)
        {
            lastFrame = game.frameNumber;
            bool pressed = body.GetPosition().y > pressThresholdY;
            if (pressed)
            {
                remainingPressFrames = 10;
            }
            else if (remainingPressFrames > 0)
            {
                remainingPressFrames -= 1;
            }
        }
        if (remainingPressFrames > 0 != game.Buttons[(int)(number)])
        {
            game.Buttons[(int)(number)] = remainingPressFrames > 0;
            game.PlaySound(game.Buttons[(int)number]
                ? nameof(FlipsideResources.SoundButtonOn) : nameof(FlipsideResources.SoundButtonOff));
        }
    }

    public void setup(Fix buttonNumber)
    {
        this.number = buttonNumber;
    }

    public override void renderBack(RaceCamera camera)
    {
        Fix screenX = body.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = body.GetPosition().y * 32 - camera.scrollY;
        camera.blit("switch", screenX, screenY);
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        hash.Add(number);
        hash.Add(remainingPressFrames);
        hash.Add(pressThresholdY);
        hash.Add(lastFrame);
    }
}
