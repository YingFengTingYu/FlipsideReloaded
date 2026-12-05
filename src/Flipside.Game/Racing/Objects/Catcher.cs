#nullable disable
namespace Flipside.Game.Racing;

internal class Catcher : ActiveObject
{
    private bool skipCarriageAlignment = false;

    private b2Body arm;

    private List<b2Body> cars = [];

    private List<b2Joint> swingJoints = [];

    public Catcher(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        arm = newBody((gridX + 0.5) * 2, (gridY + 0.55) * 2);
        b2Body armAnchor = newBody((gridX + 0.5) * 2, (gridY + 0.55) * 2);
        Fix density = 0.4;
        b2PolygonDef armShape = new b2PolygonDef();
        armShape.SetAsBox(0.5, 4);
        armShape.density = density;
        armShape.friction = 1;
        armShape.filter.maskBits = 0;
        arm.CreateShape(armShape);
        arm.SetMassFromShapes();
        b2RevoluteJointDef armHinge = new b2RevoluteJointDef();
        armHinge.body1 = armAnchor;
        armHinge.body2 = arm;
        makeJoint(armHinge);
        foreach (Fix side in new[] { 1, -1 })
        {
            b2Body carriage = newBody((gridX + 0.5) * 2, (gridY + 0.5) * 2 + side * 4);
            b2PolygonDef carriageShape = new b2PolygonDef();
            carriageShape.density = density;
            carriageShape.friction = 1;
            carriageShape.filter.maskBits = ~0x8000u;
            carriageShape.SetAsOrientedBox(2, 0.2, new b2Vec2(0, -1.1));
            carriage.CreateShape(carriageShape);
            carriageShape.SetAsOrientedBox(2, 0.2, new b2Vec2(0, 1.1));
            carriage.CreateShape(carriageShape);
            carriageShape.restitution = 0.5;
            carriageShape.SetAsOrientedBox(0.2, 0.9, new b2Vec2(side * -1.8, 0));
            carriage.CreateShape(carriageShape);
            carriage.SetMassFromShapes();
            cars.Add(carriage);
            b2RevoluteJointDef carriageHinge = new b2RevoluteJointDef();
            carriageHinge.body1 = arm;
            carriageHinge.body2 = carriage;
            carriageHinge.localAnchor1 = new b2Vec2(0, side * 6);
            swingJoints.Add(makeJoint(carriageHinge));
        }

        transmitsAI = true;
    }

    public override void advance()
    {
        Fix targetAngle;
        Fix angleError;
        Fix fullTurn = FixMath.PI * 2;
        if (!skipCarriageAlignment)
        {
            foreach (b2Body carriage in cars)
            {
                if (!carriage.IsSleeping())
                {
                    Fix alignmentOffset = carriage == cars[0] ? FixMath.PI : 0;
                    targetAngle =
                        FixMath.Round((carriage.GetAngle() - alignmentOffset) / fullTurn) * fullTurn
                        + alignmentOffset;
                    angleError = targetAngle - carriage.GetAngle();
                    carriage.ApplyTorque(angleError * 100);
                    carriage.SetAngularVelocity(carriage.GetAngularVelocity() * 0.95);
                }
            }
        }
        if (!arm.IsSleeping())
        {
            targetAngle = FixMath.Round(arm.GetAngle() / FixMath.PI) * FixMath.PI;
            angleError = targetAngle - arm.GetAngle();
            arm.ApplyTorque(angleError * 100);
            arm.SetAngularVelocity(arm.GetAngularVelocity() * 0.998);
        }
    }

    public override bool inheritedAI(Car car)
    {
        if (FixMath.Abs(arm.GetPosition().x - car.getCenterX()) > 10)
        {
            return false;
        }
        if (FixMath.Abs(arm.GetPosition().y - car.getCenterY()) > 10)
        {
            return false;
        }
        car.aiInstruction = "i n";
        Fix carriageIndex = 0;
        while (carriageIndex < 2)
        {
            Fix offsetX = cars[(int)(carriageIndex)].GetPosition().x - car.getCenterX();
            Fix offsetY = cars[(int)(carriageIndex)].GetPosition().y - car.getCenterY();
            if (FixMath.Abs(offsetY) < 1 && offsetX > 0)
            {
                car.aiInstruction = "i r";
            }
            carriageIndex++;
        }
        return true;
    }

    public override void renderBack(RaceCamera camera)
    {
        Fix screenX;
        Fix screenY;
        foreach (b2Body carriage in cars)
        {
            screenX = carriage.GetPosition().x * 32 - camera.scrollX;
            screenY = carriage.GetPosition().y * 32 - camera.scrollY;
            camera.drawRotated(
                "catcherCar1",
                screenX,
                screenY,
                carriage.GetAngle() + (carriage == cars[0] ? FixMath.PI : 0)
            );
        }
        screenX = arm.GetPosition().x * 32 - camera.scrollX;
        screenY = arm.GetPosition().y * 32 - camera.scrollY;
        camera.drawRotated("catcherArm1", screenX, screenY, arm.GetAngle());
        camera.blit("catcherArm2", screenX, screenY);
    }

    public override void render(RaceCamera camera)
    {
        foreach (b2Body carriage in cars)
        {
            Fix screenX = carriage.GetPosition().x * 32 - camera.scrollX;
            Fix screenY = carriage.GetPosition().y * 32 - camera.scrollY;
            camera.drawRotated(
                "catcherCar2",
                screenX,
                screenY,
                carriage.GetAngle() + (carriage == cars[0] ? FixMath.PI : 0)
            );
        }
    }

    public void setup(bool limitCarriageSwing)
    {
        if (limitCarriageSwing)
        {
            foreach (b2RevoluteJoint joint in swingJoints)
            {
                joint.EnableLimit(true);
            }
        }
        skipCarriageAlignment = true;
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        hash.Add(skipCarriageAlignment);
    }
}
