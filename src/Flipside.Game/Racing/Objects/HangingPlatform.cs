#nullable disable
namespace Flipside.Game.Racing;

internal class HangingPlatform : ActiveObject
{
    public Spring leftSpring;

    public Spring rightSpring;

    public b2Body deck;

    public b2Body leftAnchor;

    public b2Body rightAnchor;

    public HangingPlatform(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        Fix centerX = gridX * 64 / 32;
        Fix centerY = (gridY + 0.25) * 64 / 32;
        b2BodyDef deckDefinition = new b2BodyDef();
        deckDefinition.position.Set(centerX, centerY);
        deck = CreateBody(deckDefinition);
        b2PolygonDef deckShape = new b2PolygonDef();
        deckShape.SetAsBox(2, 0.5);
        deckShape.density = 1;
        deckShape.friction = 0.8;
        deckShape.restitution = 0.5;
        deck.CreateShape(deckShape);
        deck.SetMassFromShapes();
        b2BodyDef anchorDefinition = new b2BodyDef();
        anchorDefinition.position.Set(centerX - 2, centerY - 6);
        leftAnchor = CreateBody(anchorDefinition);
        anchorDefinition.position.Set(centerX + 2, centerY - 6);
        rightAnchor = CreateBody(anchorDefinition);
        leftSpring = new Spring(leftAnchor, deck, new b2Vec2(0, 0), new b2Vec2(-2, 0), 5, 20);
        leftSpring.body2ForceFraction = 1;
        rightSpring = new Spring(rightAnchor, deck, new b2Vec2(0, 0), new b2Vec2(2, 0), 5, 20);
        rightSpring.body2ForceFraction = 1;
    }

    public override void advance()
    {
        applyGravity(deck);
        leftSpring.advance();
        rightSpring.advance();
    }

    public void setup(bool shiftAnchorsRight)
    {
        if (shiftAnchorsRight)
        {
            leftAnchor.SetXForm(
                new b2Vec2(leftAnchor.GetPosition().x + 1, leftAnchor.GetPosition().y),
                0
            );
            rightAnchor.SetXForm(
                new b2Vec2(rightAnchor.GetPosition().x + 1, rightAnchor.GetPosition().y),
                0
            );
        }
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX;
        Fix screenY;
        Fix anchorIndex = 0;
        while (anchorIndex < 2)
        {
            b2Body anchor = (anchorIndex == 0 ? leftAnchor : rightAnchor);
            b2Vec2 deckLocalPoint = new b2Vec2((anchorIndex == 0 ? -2 : 2), -0.5);
            b2Vec2 deckAttachment = deck.GetWorldPoint(deckLocalPoint);
            b2Vec2 anchorPosition = anchor.GetPosition();
            b2Vec2 cableVector = deckAttachment.Copy();
            cableVector.Subtract(anchorPosition);
            screenX = anchorPosition.x * 32 - camera.scrollX;
            screenY = anchorPosition.y * 32 - camera.scrollY;
            Fix cableScale = cableVector.Length() / 5.5;
            SpriteMatrix cableTransform = new SpriteMatrix();
            cableTransform.scale(1, cableScale);
            cableTransform.rotate(-(FixMath.PI / 2) + FixMath.Atan2(cableVector.y, cableVector.x));
            cableTransform.translate(screenX, screenY);
            camera.drawMatrix("hangingPlatformCable", cableTransform);
            camera.blit("hangingPlatformAnchor", screenX, screenY);
            anchorIndex++;
        }
        screenX = deck.GetPosition().x * 32 - camera.scrollX;
        screenY = deck.GetPosition().y * 32 - camera.scrollY;
        camera.drawRotated("hangingPlatformBase", screenX, screenY, deck.GetAngle());
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
    }
}
