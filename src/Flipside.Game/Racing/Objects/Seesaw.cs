#nullable disable
namespace Flipside.Game.Racing;

internal class Seesaw : ActiveObject
{
    public bool selfLeveling = true;

    public b2Body pivot;

    public b2Body deck;

    public Fix tileX;

    public Fix tileY;

    public Seesaw(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        tileX = gridX;
        tileY = gridY;
        b2BodyDef deckDefinition = new b2BodyDef();
        deckDefinition.position.Set((gridX + 0.5) * 64 / 32, (gridY - 0.5) * 64 / 32);
        deck = CreateBody(deckDefinition);
        b2BodyDef pivotDefinition = new b2BodyDef();
        pivotDefinition.position.Set((gridX + 0.5) * 64 / 32, gridY * 2 + 0.8);
        pivot = CreateBody(pivotDefinition);
        b2RevoluteJointDef hingeDefinition = new b2RevoluteJointDef();
        hingeDefinition.body1 = deck;
        hingeDefinition.body2 = pivot;
        hingeDefinition.localAnchor2 = new b2Vec2(0, 0);
        hingeDefinition.collideConnected = false;
        makeJoint(hingeDefinition);
        setup(false);
    }

    public override void advance()
    {
        if (!deck.IsSleeping())
        {
            if (selfLeveling)
            {
                Fix targetAngle = FixMath.Round(deck.GetAngle() / FixMath.PI) * FixMath.PI;
                Fix angleError = targetAngle - deck.GetAngle();
                deck.ApplyTorque(angleError * 50);
                deck.SetAngularVelocity(deck.GetAngularVelocity() * 0.95);
            }
            else
            {
                deck.m_angularVelocity -= 0.005;
            }
        }
    }

    public override void renderBack(RaceCamera camera)
    {
        if (selfLeveling)
        {
            return;
        }
        Fix screenX = pivot.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = pivot.GetPosition().y * 32 - camera.scrollY;
        camera.blit("seesaw1fulcrum", screenX, screenY);
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = pivot.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = pivot.GetPosition().y * 32 - camera.scrollY;
        camera.drawRotated(
            selfLeveling ? "seesaw2base" : "seesaw1base",
            screenX,
            screenY,
            deck.GetAngle()
        );
        camera.blit("seesawPivot", screenX, screenY);
    }

    public void setup(bool enableSelfLeveling)
    {
        this.selfLeveling = enableSelfLeveling;
        b2PolygonDef shape = new b2PolygonDef();
        shape.SetAsBox(2.98, 0.2);
        if (!enableSelfLeveling)
        {
            shape.vertices[2].y += 0.1;
            shape.vertices[3].y += 0.1;
            --shape.vertices[2].x;
            shape.vertices[3].x += 1;
        }
        shape.density = 0.2;
        shape.friction = 0.8;
        shape.restitution = 0.3;
        deck.CreateShape(shape);
        deck.SetMassFromShapes();
        if (enableSelfLeveling)
        {
            pivot.SetXForm(new b2Vec2((tileX + 0.5) * 2, tileY * 2 + 0.2), 0);
        }
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        hash.Add(selfLeveling);
        hash.Add(tileX);
        hash.Add(tileY);
    }
}
