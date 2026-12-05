#nullable disable
namespace Flipside.Game.Racing;

internal class RopeBridge : ActiveObject
{
    private List<b2Body> planks;

    public RopeBridge(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        planks = [];
        Fix halfSpan = 5;
        b2Body leftAnchor = newBody((gridX - halfSpan) * 2, gridY * 2 + 0.2);
        b2Body rightAnchor = newBody((gridX + halfSpan) * 2, gridY * 2 + 0.2);
        Fix tileOffset = -halfSpan;
        while (tileOffset < halfSpan)
        {
            b2Body plank = newBody((gridX - tileOffset + 0.5) * 2, gridY * 2 + 0.2);
            planks.Add(plank);
            b2PolygonDef plankShape = new b2PolygonDef();
            plankShape.SetAsBox(1, 0.2);
            plankShape.density = 1;
            plankShape.friction = 0.8;
            plankShape.restitution = 1;
            plankShape.filter.maskBits = ~0x8000u;
            plank.CreateShape(plankShape);
            plank.SetMassFromShapes();
            b2RevoluteJointDef plankJoint = new b2RevoluteJointDef();
            plankJoint.body1 =
                tileOffset == -halfSpan ? leftAnchor : planks[(int)(tileOffset + halfSpan - 1)];
            plankJoint.body2 = plank;
            plankJoint.localAnchor1 = tileOffset == -halfSpan ? new b2Vec2() : new b2Vec2(1, 0);
            plankJoint.localAnchor2 = new b2Vec2(-1, 0);
            makeJoint(plankJoint);
            tileOffset++;
        }
        b2RevoluteJointDef endJoint = new b2RevoluteJointDef();
        endJoint.body1 = planks[planks.Count - 1];
        endJoint.body2 = rightAnchor;
        endJoint.localAnchor1 = new b2Vec2(1, 0);
        endJoint.localAnchor2 = new b2Vec2();
        makeJoint(endJoint);
    }

    public override void advance()
    {
        foreach (b2Body plank in planks)
        {
            applyGravity(plank);
        }
    }

    public override void render(RaceCamera camera)
    {
        foreach (b2Body plank in planks)
        {
            Fix screenX = plank.GetPosition().x * 32 - camera.scrollX;
            Fix screenY = plank.GetPosition().y * 32 - camera.scrollY;
            camera.drawRotated("ropeBridgeRung", screenX, screenY, plank.GetAngle());
        }
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
    }
}
