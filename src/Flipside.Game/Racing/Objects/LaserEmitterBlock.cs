#nullable disable
namespace Flipside.Game.Racing;

internal class LaserEmitterBlock : ActiveObject
{
    public Fix horizontalBeamLength = 0;

    public b2Body verticalBeamBody;

    public bool hasHorizontalBeam = false;

    public b2Body horizontalBeamBody;

    public string blockImage;

    public bool emitsDown = false;

    private b2Body body;

    private Fix tileX;

    public bool emitsLeft = false;

    public bool emitsUp = false;

    private Fix tileY;

    public bool hasVerticalBeam = false;

    public bool emitsRight = false;

    public Fix verticalBeamLength = 0;

    public LaserEmitterBlock(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        tileX = gridX;
        tileY = gridY;
        body = newBody(gridX * 2 + 1, gridY * 2 + 1);
        b2PolygonDef shape = new b2PolygonDef();
        shape.SetAsBox(1, 1);
        shape.friction = 1;
        body.CreateShape(shape);
        setup(true, true, true, true);
    }

    public void setup(bool up, bool right, bool down, bool left)
    {
        emitsUp = up;
        emitsRight = right;
        emitsDown = down;
        emitsLeft = left;
        blockImage =
            "laserEmitter"
            + (emitsUp ? "T" : "F")
            + (emitsRight ? "T" : "F")
            + (emitsDown ? "T" : "F")
            + (emitsLeft ? "T" : "F");

        if (up)
        {
            Fix scanY = tileY - 1;
            while (scanY >= 0)
            {
                ActiveObject gridObject = game.level.activeGrid[(int)tileX, (int)scanY];
                if (gridObject is LaserEmitterBlock emitter)
                {
                    if (!emitter.emitsDown)
                    {
                        break;
                    }
                    hasVerticalBeam = true;
                    verticalBeamLength = tileY - scanY - 1;
                    verticalBeamBody = newBody(tileX * 2 + 1, tileY * 2 - verticalBeamLength);
                    verticalBeamBody.SetUserData(
                        new BodyTags { activeObject = this, contactMade = true }
                    );
                    b2PolygonDef beamShape = new b2PolygonDef();
                    beamShape.SetAsBox(0.4, verticalBeamLength);
                    beamShape.friction = 1;
                    beamShape.filter.maskBits = 2;
                    verticalBeamBody.CreateShape(beamShape);
                    break;
                }
                scanY--;
            }
        }
        if (left)
        {
            Fix scanX = tileX - 1;
            while (scanX >= 0)
            {
                ActiveObject gridObject = game.level.activeGrid[(int)scanX, (int)tileY];
                if (gridObject is LaserEmitterBlock emitter)
                {
                    if (!emitter.emitsRight)
                    {
                        break;
                    }
                    hasHorizontalBeam = true;
                    horizontalBeamLength = tileX - scanX - 1;
                    horizontalBeamBody = newBody(tileX * 2 - horizontalBeamLength, tileY * 2 + 1);
                    horizontalBeamBody.SetUserData(
                        new BodyTags { activeObject = this, contactMade = true }
                    );
                    b2PolygonDef beamShape = new b2PolygonDef();
                    beamShape.SetAsBox(horizontalBeamLength, 0.4);
                    beamShape.friction = 1;
                    beamShape.filter.maskBits = 2;
                    horizontalBeamBody.CreateShape(beamShape);
                    break;
                }
                scanX--;
            }
        }
    }

    public override void contactMade(b2ContactPoint contact)
    {
        bool hitOwnBeam =
            (hasVerticalBeam && contact.shape1.m_body == verticalBeamBody)
            || (hasHorizontalBeam && contact.shape1.m_body == horizontalBeamBody);
        b2Body contactedBody = hitOwnBeam ? contact.shape2.m_body : contact.shape1.m_body;
        if (
            RaceMath.Truth(contactedBody.m_userData)
            && RaceMath.Truth(((BodyTags)contactedBody.m_userData).car)
        )
        {
            (((BodyTags)contactedBody.m_userData).car as Car).hitLaser();
        }
    }

    public override void render(RaceCamera camera)
    {
        bool first = game.frameNumber % 2 == 0;
        int screenX = (int)tileX * 64 - camera.scrollX;
        int screenY = (int)tileY * 64 - camera.scrollY;
        camera.blit(blockImage, screenX, screenY);
        if (hasHorizontalBeam)
        {
            string end = first ? "laserBeamEnd-1" : "laserBeamEnd-2";
            string middle = first ? "laserBeamMiddle-1" : "laserBeamMiddle-2";
            int length = (int)horizontalBeamLength;
            for (int i = length; i > 0; i--)
            {
                if (i == 1 && length > 1)
                    camera.drawRotated(end, screenX, screenY + 33, FixMath.PI);
                else
                    camera.blit(i == length ? end : middle, screenX - i * 64, screenY + 32);
            }
        }
        if (hasVerticalBeam)
        {
            string end = first ? "laserBeam2End-1" : "laserBeam2End-2";
            string middle = first ? "laserBeam2Middle-1" : "laserBeam2Middle-2";
            int length = (int)verticalBeamLength;
            for (int i = length; i > 0; i--)
            {
                if (i == 1 && length > 1)
                    camera.drawRotated(end, screenX + 31, screenY, FixMath.PI);
                else
                    camera.blit(i == length ? end : middle, screenX + 32, screenY - i * 64);
            }
        }
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        hash.Add(horizontalBeamLength);
        hash.Add(hasHorizontalBeam);
        hash.Add(blockImage);
        hash.Add(emitsDown);
        hash.Add(tileX);
        hash.Add(emitsLeft);
        hash.Add(emitsUp);
        hash.Add(tileY);
        hash.Add(hasVerticalBeam);
        hash.Add(emitsRight);
        hash.Add(verticalBeamLength);
    }
}
