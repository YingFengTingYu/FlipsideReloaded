#nullable disable
namespace Flipside.Game.Racing;

internal class SpinningShape : ActiveObject
{
    public b2Body shapeBody;

    public Fix jamFrames = 0;

    public List<Fix> angleHistory = [];

    public b2Body pivot;

    public Fix shapeVariant;

    public bool jamDetected = false;

    public Fix clearContactFrames = 0;

    public Fix reverseFrames = 0;

    public Fix angularDirection = 1;

    public SpinningShape(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        Fix centerX = (gridX + 0.5) * 64 / 32;
        Fix centerY = (gridY + 0.5) * 64 / 32;
        b2BodyDef bodyDefinition = new b2BodyDef();
        bodyDefinition.position.Set(centerX, centerY);
        pivot = CreateBody(bodyDefinition);
        shapeBody = CreateBody(bodyDefinition);
        shapeBody.SetUserData(
            new BodyTags
            {
                spinningShape = this,
                activeObject = this,
                contactHeld = true,
            }
        );
        b2RevoluteJointDef hingeDefinition = new b2RevoluteJointDef();
        hingeDefinition.body1 = pivot;
        hingeDefinition.body2 = shapeBody;
        makeJoint(hingeDefinition);
    }

    public override void advance()
    {
        if (reverseFrames > 0)
        {
            reverseFrames -= 1;
            shapeBody.SetAngularVelocity(-angularDirection * 4);
        }
        else
        {
            shapeBody.SetAngularVelocity(angularDirection);
        }
        if (jamDetected)
        {
            jamFrames += 1;
            clearContactFrames = 0;
            if (jamFrames > 100)
            {
                reverseFrames = 50;
            }
            jamDetected = false;
        }
        else
        {
            clearContactFrames += 1;
            if (clearContactFrames > 5)
            {
                jamFrames = 0;
            }
        }
        angleHistory.Add(shapeBody.GetAngle());
        if (angleHistory.Count > 400)
        {
            angleHistory.RemoveRange(0, (int)(angleHistory.Count - 400));
        }
        if (
            angleHistory.Count >= 400
            && FixMath.Abs(angleHistory[0] - angleHistory[99]) < 20 * FixMath.PI / 180
            && FixMath.Abs(angleHistory[0] - angleHistory[199]) < 20 * FixMath.PI / 180
            && FixMath.Abs(angleHistory[0] - angleHistory[299]) < 20 * FixMath.PI / 180
            && FixMath.Abs(angleHistory[0] - angleHistory[399]) < 20 * FixMath.PI / 180
        )
        {
            jamDetected = true;
        }
    }

    public override void renderBack(RaceCamera camera)
    {
        Fix screenX = pivot.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = pivot.GetPosition().y * 32 - camera.scrollY;
        if (shapeVariant == 3)
        {
            camera.blit("sliceShape1", screenX, screenY);
            camera.drawRotated("sliceShape2", screenX, screenY, shapeBody.GetAngle());
        }
    }

    public override void render(RaceCamera camera)
    {
        Fix screenX = pivot.GetPosition().x * 32 - camera.scrollX;
        Fix screenY = pivot.GetPosition().y * 32 - camera.scrollY;
        if (shapeVariant == 0)
        {
            camera.drawRotated("cogShape1", screenX, screenY, shapeBody.GetAngle());
            camera.blit("cogShape2", screenX, screenY);
        }
        else if (shapeVariant == 1)
        {
            camera.drawRotated("flatShape1", screenX, screenY, shapeBody.GetAngle());
            camera.blit("flatShape2", screenX, screenY);
        }
        else if (shapeVariant == 2)
        {
            camera.blit("pegShape1", screenX, screenY);
            camera.drawRotated("pegShape2", screenX, screenY, shapeBody.GetAngle());
        }
        else if (shapeVariant == 3)
        {
            camera.drawRotated("sliceShape3", screenX, screenY, shapeBody.GetAngle());
        }
    }

    public override void contactHeld(b2ContactPoint contact)
    {
        b2Body contactedBody =
            contact.shape1.m_body == shapeBody ? contact.shape2.m_body : contact.shape1.m_body;
        if (
            RaceMath.Truth(contactedBody.m_userData)
            && RaceMath.Truth(((BodyTags)contactedBody.m_userData).car)
        )
        {
            Car car = ((BodyTags)contactedBody.m_userData).car;
            if (car.tileTouchLastFrame >= game.frameNumber - 2)
            {
                jamDetected = true;
            }
        }
    }

    public void setup(Fix variant, bool rotateClockwise = true)
    {
        angularDirection = rotateClockwise ? 1 : -1;
        shapeVariant = variant;
        if (variant == 0)
        {
            AddHub();
            Fix segmentIndex = 0;
            while (segmentIndex < 8)
            {
                Fix toothAngleDegrees = 45 * segmentIndex;
                Fix toothAngle = toothAngleDegrees * FixMath.PI / 180;
                b2PolygonDef segment = new b2PolygonDef();
                segment.vertexCount = 4;
                segment.vertices[0] = new b2Vec2(
                    FixMath.Cos(toothAngle - 0.1) * 2.5,
                    FixMath.Sin(toothAngle - 0.1) * 2.5
                );
                segment.vertices[1] = new b2Vec2(
                    FixMath.Cos(toothAngle + 0.1) * 2.5,
                    FixMath.Sin(toothAngle + 0.1) * 2.5
                );
                segment.vertices[2] = new b2Vec2(
                    FixMath.Cos(toothAngle + 0.25) * 2,
                    FixMath.Sin(toothAngle + 0.25) * 2
                );
                segment.vertices[3] = new b2Vec2(
                    FixMath.Cos(toothAngle - 0.25) * 2,
                    FixMath.Sin(toothAngle - 0.25) * 2
                );
                segment.filter.maskBits = ~0x8100u;
                segment.filter.categoryBits = 256;
                shapeBody.CreateShape(segment);
                segmentIndex++;
            }
        }
        else if (variant == 1)
        {
            b2PolygonDef rectangle = new b2PolygonDef();
            rectangle.SetAsBox(2.5, 0.5);
            rectangle.density = 1;
            rectangle.friction = 0.8;
            rectangle.filter.maskBits = ~0x8100u;
            rectangle.filter.categoryBits = 256;
            shapeBody.CreateShape(rectangle);
            shapeBody.SetMassFromShapes();
        }
        else if (variant == 2)
        {
            AddHub();
            b2PolygonDef rectangle = new b2PolygonDef();
            rectangle.SetAsOrientedBox(1.5, 0.5, new b2Vec2(3, 0));
            rectangle.density = 1;
            rectangle.friction = 0.8;
            rectangle.filter.maskBits = ~0x8100u;
            rectangle.filter.categoryBits = 256;
            shapeBody.CreateShape(rectangle);
            shapeBody.SetMassFromShapes();
        }
        else if (variant == 3)
        {
            Fix arcOffsetDegrees = 0;
            while (arcOffsetDegrees < 360)
            {
                b2PolygonDef segment = new b2PolygonDef();
                Fix arcStartAngle = (30 + arcOffsetDegrees) * FixMath.PI / 180;
                Fix arcEndAngle = (150 + arcOffsetDegrees) * FixMath.PI / 180;
                segment.vertexCount = 8;
                Fix segmentIndex = 0;
                while (segmentIndex < 8)
                {
                    Fix sampleAngle =
                        arcStartAngle + (arcEndAngle - arcStartAngle) * (segmentIndex / 7);
                    segment.vertices[(int)(segmentIndex)] = new b2Vec2(
                        2.8 * FixMath.Cos(sampleAngle),
                        2.8 * FixMath.Sin(sampleAngle)
                    );
                    segmentIndex++;
                }
                segment.density = 1;
                segment.friction = 0.8;
                segment.filter.maskBits = ~0x8100u;
                segment.filter.categoryBits = 256;
                shapeBody.CreateShape(segment);
                arcOffsetDegrees += 180;
            }
            shapeBody.SetMassFromShapes();
        }
    }

    private void AddHub()
    {
        b2CircleDef circle = new b2CircleDef();
        circle.radius = 2;
        circle.density = 1;
        circle.friction = 0.8;
        circle.filter.maskBits = ~0x8100u;
        circle.filter.categoryBits = 256;
        shapeBody.CreateShape(circle);
        shapeBody.SetMassFromShapes();
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        hash.Add(jamFrames);
        foreach (Fix angle in angleHistory)
            hash.Add(angle);
        hash.Add(shapeVariant);
        hash.Add(jamDetected);
        hash.Add(clearContactFrames);
        hash.Add(reverseFrames);
        hash.Add(angularDirection);
    }
}
