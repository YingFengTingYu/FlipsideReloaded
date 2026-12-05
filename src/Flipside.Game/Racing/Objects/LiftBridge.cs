#nullable disable
namespace Flipside.Game.Racing;

internal class LiftBridge : ActiveObject
{
    private b2Body leftDeck;

    private b2Body rightDeck;

    public LiftBridge(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        b2Body leftHinge = newBody((gridX - 3) * 2, gridY * 2 + 0.2);
        b2Body rightHinge = newBody((gridX + 3) * 2, gridY * 2 + 0.2);
        b2PolygonDef deckShape = new b2PolygonDef();
        deckShape.density = 1;
        deckShape.friction = 1;
        deckShape.filter.maskBits = ~0x8000u;
        deckShape.SetAsBox(3, 0.2);
        deckShape.vertices[2].x -= 0.1;
        leftDeck = newBody((gridX - 1) * 2, gridY * 2);
        leftDeck.CreateShape(deckShape);
        leftDeck.SetMassFromShapes();
        deckShape.SetAsBox(3, 0.2);
        deckShape.vertices[3].x += 0.1;
        rightDeck = newBody((gridX + 1) * 2, gridY * 2);
        rightDeck.CreateShape(deckShape);
        rightDeck.SetMassFromShapes();
        b2RevoluteJointDef hingeDefinition = new b2RevoluteJointDef();
        hingeDefinition.body1 = leftHinge;
        hingeDefinition.body2 = leftDeck;
        hingeDefinition.localAnchor1 = new b2Vec2();
        hingeDefinition.localAnchor2 = new b2Vec2(-3, 0);
        hingeDefinition.enableLimit = true;
        hingeDefinition.lowerAngle = -FixMath.PI * ((Fix)2 / 6);
        hingeDefinition.upperAngle = 0;
        makeJoint(hingeDefinition);
        hingeDefinition.body1 = rightDeck;
        hingeDefinition.body2 = rightHinge;
        hingeDefinition.localAnchor1 = new b2Vec2(3, 0);
        hingeDefinition.localAnchor2 = new b2Vec2();
        makeJoint(hingeDefinition);
    }

    public override void advance()
    {
        if (game.frameNumber % 160 < 80)
        {
            leftDeck.SetAngularVelocity(leftDeck.GetAngle() < 0 ? 1 : 0);
            rightDeck.SetAngularVelocity(rightDeck.GetAngle() > 0 ? -1 : 0);
        }
        else
        {
            leftDeck.SetAngularVelocity(-1);
            rightDeck.SetAngularVelocity(1);
        }
        leftDeck.WakeUp();
        rightDeck.WakeUp();
    }

    public override void render(RaceCamera camera)
    {
        Fix deckIndex = 0;
        while (deckIndex < 2)
        {
            b2Body deck = (deckIndex == 0 ? leftDeck : rightDeck);
            b2Vec2 hingePosition = deck.GetWorldPoint(new b2Vec2((deckIndex == 0 ? -3 : 3), 0));
            Fix screenX = hingePosition.x * 32 - camera.scrollX;
            Fix screenY = hingePosition.y * 32 - camera.scrollY;
            SpriteMatrix deckTransform = new SpriteMatrix();
            if (deckIndex == 1)
            {
                deckTransform.scale(-1, 1);
            }
            deckTransform.rotate(deck.GetAngle());
            deckTransform.translate(screenX, screenY);
            camera.drawMatrix("drawbridge1", deckTransform);
            camera.blit("drawbridge2", screenX, screenY);
            deckIndex++;
        }
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
    }
}
