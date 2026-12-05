#nullable disable
namespace Flipside.Game.Racing;

internal class SlidingPlatform : ActiveObject
{
    private Fix halfCycleFrames = 50;

    private Fix maxTileX;

    private Fix minTileX;

    private Fix travelTilesX;

    private Fix travelTilesY;

    private b2Body anchor;

    private b2Body body;

    private Fix tileX;

    private Fix minTileY;

    private Fix horizontalSpeed;

    private Fix tileY;

    private Fix verticalSpeed;

    private Fix maxTileY;

    public SlidingPlatform(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        body = newBody((gridX + 0.5) * 2, (gridY + 0.5) * 2);
        anchor = newBody((gridX + 0.5) * 2, (gridY + 0.5) * 2);
        tileX = gridX;
        tileY = gridY;
        b2PolygonDef shape = new b2PolygonDef();
        shape.SetAsBox(3, 1);
        shape.density = 1;
        shape.friction = 1;
        shape.filter.maskBits = ~0x8200u;
        shape.filter.categoryBits = 512;
        body.CreateShape(shape);
        body.SetMassFromShapes();

        transmitsAI = true;
    }

    public override void advance()
    {
        if (game.frameNumber % (halfCycleFrames * 2) < halfCycleFrames)
        {
            body.SetLinearVelocity(new b2Vec2(horizontalSpeed * 2, verticalSpeed * 2));
        }
        else
        {
            body.SetLinearVelocity(new b2Vec2(-horizontalSpeed * 2, -verticalSpeed * 2));
        }
        body.WakeUp();
    }

    public override bool inheritedAI(Car car)
    {
        if (car.getCenterX() < minTileX * 2 - 10)
        {
            return false;
        }
        if (car.getCenterX() > maxTileX * 2 + 10)
        {
            return false;
        }
        if (car.getCenterY() < minTileY * 2 - 4)
        {
            return false;
        }
        if (car.getCenterY() > maxTileY * 2 + 4)
        {
            return false;
        }
        Fix offsetX = car.getCenterX() - body.GetPosition().x;
        Fix offsetY = car.getCenterY() - (body.GetPosition().y - 1.5);
        Fix relativeSpeed = car.forwardSpeed() - body.GetLinearVelocity().x;
        if (FixMath.Abs(offsetX) < 6 && (travelTilesY == 0 || FixMath.Abs(offsetY) < 2))
        {
            if (offsetX > 0)
            {
                car.aiInstruction = "i l";
                if (relativeSpeed < -4)
                {
                    car.aiInstruction = "i n";
                }
            }
            else
            {
                car.aiInstruction = "i r";
                if (relativeSpeed > 4)
                {
                    car.aiInstruction = "i n";
                }
            }
            if (FixMath.Abs(offsetX) < 2 && FixMath.Abs(relativeSpeed) < 3)
            {
                car.aiInstruction = "i n";
            }
        }
        else
        {
            if (FixMath.Abs(relativeSpeed) > 8)
            {
                car.aiInstruction = relativeSpeed > 0 ? "i l" : "i r";
            }
            else if (FixMath.Abs(car.wheelSpin) > 4)
            {
                car.aiInstruction = car.wheelSpin > 0 ? "i l" : "i r";
            }
            else
            {
                car.aiInstruction = "i n";
            }
            if (FixMath.Abs(offsetY) < 2)
            {
                if (body.GetPosition().x < minTileX * 2 + 2)
                {
                    car.aiInstruction = "i r";
                }
                if (body.GetPosition().x > maxTileX * 2 - 2)
                {
                    car.aiInstruction = "i l";
                }
            }
        }
        return true;
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = FixMath.Round(body.GetPosition().x * 32) - camera.scrollX;
        Fix screenY = FixMath.Round(body.GetPosition().y * 32) - camera.scrollY;
        camera.blit("slidingPlatform", screenX, screenY);
    }

    public void setup(Fix travelX, Fix travelY)
    {
        b2PrismaticJointDef guideJoint = new b2PrismaticJointDef();
        guideJoint.body1 = anchor;
        guideJoint.body2 = body;
        guideJoint.localAnchor1 = new b2Vec2();
        guideJoint.localAnchor2 = new b2Vec2();
        guideJoint.enableLimit = true;
        if (travelX != 0)
        {
            guideJoint.localAxis1 = new b2Vec2(1, 0);
            guideJoint.lowerTranslation = FixMath.Min(travelX * 2, 0);
            guideJoint.upperTranslation = FixMath.Max(travelX * 2, 0);
        }
        else
        {
            guideJoint.localAxis1 = new b2Vec2(0, 1);
            guideJoint.lowerTranslation = FixMath.Min(travelY * 2, 0);
            guideJoint.upperTranslation = FixMath.Max(travelY * 2, 0);
        }
        makeJoint(guideJoint);
        horizontalSpeed = travelTilesX = travelX;
        verticalSpeed = travelTilesY = travelY;
        if (FixMath.Abs(travelX) + FixMath.Abs(travelY) > 8)
        {
            halfCycleFrames *= 3;
            horizontalSpeed /= 3;
            verticalSpeed /= 3;
        }
        else if (FixMath.Abs(travelX) + FixMath.Abs(travelY) > 4)
        {
            halfCycleFrames *= 2;
            horizontalSpeed /= 2;
            verticalSpeed /= 2;
        }
        minTileX = FixMath.Min(tileX, tileX + travelTilesX);
        maxTileX = FixMath.Max(tileX, tileX + travelTilesX);
        minTileY = FixMath.Min(tileY, tileY + travelTilesY);
        maxTileY = FixMath.Max(tileY, tileY + travelTilesY);
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        hash.Add(halfCycleFrames);
        hash.Add(maxTileX);
        hash.Add(minTileX);
        hash.Add(travelTilesX);
        hash.Add(travelTilesY);
        hash.Add(tileX);
        hash.Add(minTileY);
        hash.Add(horizontalSpeed);
        hash.Add(tileY);
        hash.Add(verticalSpeed);
        hash.Add(maxTileY);
    }
}
