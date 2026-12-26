#nullable disable
using Flipside.Content;
namespace Flipside.Game.Racing;

internal class Car : ActiveObject
{
    public static readonly Fix DESTROYED_ANIM_DURATION = 40;

    public static readonly Fix RESTORED_ANIM_DURATION = 40;

    public static readonly Fix MAG_TIME = 32;

    public Fix leftAirTime = 0;

    public Fix rightAirTime = 0;

    public bool riderReversed = false;

    public Fix boostTime = 0;

    public bool jumpLatched = false;

    // Presentation events only. Five physics steps share one race frame.
    internal int LastJumpFrame { get; private set; } = -1;
    internal int LastImpactFrame { get; private set; } = -1;

    public Fix riderFrame = 1;

    public Fix downforceDisabled = 0;

    public Fix rank;

    public Fix aiInstructionFrame = -1;

    public b2Body leftWheel;

    public b2Body rightWheel;

    public b2RevoluteJoint leftAxleJoint;

    public Fix wheelSpin = 0;

    public Fix tileTouchLastFrame = 0;

    public Fix wheelAcceleration = 0.15;

    public b2RevoluteJoint rightAxleJoint;

    public string aiInstruction = "r";

    public bool leftGrounded = false;

    public bool rightGrounded = false;

    public bool aiHandicapEnabled = true;

    public Gate nextGate = null;

    private readonly Fix axleThickness = 0.2;

    public Fix linearPosition = 0;

    public Fix targetRiderAngleDegrees = 0;

    public bool finished = false;

    public Fix riderAngleDegrees = 0;

    public Fix restorationTimer = 0;

    public Fix finishFrameNumber = 0;

    public Fix destructionTimer = 0;

    public LightTrail lightTrail;

    public Fix highestLap = 0;

    public Fix lap = 0;

    public LightTrail lightTrail2;

    public Fix arrowOpacity = 0;

    public Fix lastAdvanceFrame = 0;

    public Fix maxWheelSpeed = 32;

    public Fix cruiseSpeed = 12;

    public b2Vec2 leftGroundPoint = null;

    public b2Vec2 rightGroundPoint = null;

    private readonly Fix wheelRadius = 0.515625;

    public b2Body leftContactBody = null;

    public b2Body rightContactBody = null;

    public Fix index;

    public Fix previousAiColumn = -1;

    public Fix previousAiRow = -1;

    public b2Body axle;
    public int RespawnCount { get; private set; }

    private readonly Fix axleLength = 1.90625;
    private readonly b2Vec2 wheelAxis = new(), downforceDirection = new(), probePosition = new();
    private static readonly Fix TrailOffset = 0.2;
    private static readonly Fix LeftWheelOffset = (Fix)31 / 32;
    private static readonly Fix TilesPerUnit = (Fix)32 / 64;
    private readonly string wheelSprite, wheelLines, chassis, chassisNumbers, chassisShine;
    private readonly string[] riders = new string[5];

    public Car(RaceContext game, Fix spawnColumn, Fix spawnRow)
        : base(game)
    {
        Fix trailColor = Fix.NaN;

        game.cars.Add(this);
        index = game.cars.Count - 1;
        string bike = "bike" + index;
        wheelSprite = bike + "Wheel";
        wheelLines = bike + "WheelLines";
        chassis = bike + "Chassis";
        chassisNumbers = bike + "ChassisNumbers";
        chassisShine = bike + "ChassisShine";
        for (int i = 0; i < riders.Length; i++)
            riders[i] = $"{bike}Rider-{i + 1}";
        b2BodyDef bodyDefinition = new b2BodyDef();
        bodyDefinition.userData = new BodyTags
        {
            car = this,
            activeObject = this,
            contactMade = true,
            contactHeld = true,
            contactLost = true,
        };
        Fix spawnX = (spawnColumn + 0.5) * 64 / 32;
        Fix spawnY = spawnRow * 64 / 32;
        spawnY = spawnY + (2 - wheelRadius);
        bodyDefinition.position.Set(spawnX - 0.75, spawnY);
        leftWheel = CreateBody(bodyDefinition);
        bodyDefinition.position.Set(spawnX + 0.75, spawnY);
        rightWheel = CreateBody(bodyDefinition);
        bodyDefinition.position.Set(spawnX, spawnY);
        axle = CreateBody(bodyDefinition);
        b2CircleDef wheelShape = new b2CircleDef();
        wheelShape.radius = wheelRadius;
        wheelShape.density = 1;
        wheelShape.friction = 1;
        wheelShape.restitution = 0.3;
        wheelShape.filter.categoryBits = 2;
        leftWheel.CreateShape(wheelShape);
        rightWheel.CreateShape(wheelShape);
        leftWheel.SetMassFromShapes();
        rightWheel.SetMassFromShapes();
        b2PolygonDef axleShape = new b2PolygonDef();
        axleShape.SetAsBox(axleLength / 2, axleThickness / 2);
        axleShape.density = 1;
        axleShape.friction = 0.8;
        axleShape.restitution = 0.3;
        axleShape.filter.categoryBits = 2;
        axle.CreateShape(axleShape);
        axle.SetMassFromShapes();
        b2RevoluteJointDef leftJointDefinition = new b2RevoluteJointDef();
        leftJointDefinition.body1 = leftWheel;
        leftJointDefinition.body2 = axle;
        leftJointDefinition.localAnchor1 = new b2Vec2(0, 0);
        leftJointDefinition.localAnchor2 = new b2Vec2(-axleLength / 2, 0);
        leftJointDefinition.collideConnected = false;
        leftAxleJoint = makeJoint(leftJointDefinition) as b2RevoluteJoint;
        b2RevoluteJointDef rightJointDefinition = new b2RevoluteJointDef();
        rightJointDefinition.body1 = rightWheel;
        rightJointDefinition.body2 = axle;
        rightJointDefinition.localAnchor1 = new b2Vec2(0, 0);
        rightJointDefinition.localAnchor2 = new b2Vec2(axleLength / 2, 0);
        rightJointDefinition.collideConnected = false;
        rightAxleJoint = makeJoint(rightJointDefinition) as b2RevoluteJoint;

        nextGate = game.level.startGate;
        lightTrail = new LightTrail();
        lightTrail2 = new LightTrail();
        switch ((int)index)
        {
            case 0:
                trailColor = 65535;
                break;
            case 1:
                trailColor = 14869218;
                break;
            case 2:
                trailColor = 3407743;
                break;
            case 3:
                trailColor = 13526514;
                break;
        }
        lightTrail.SetColor(trailColor);
        lightTrail2.SetColor(trailColor);
    }

    public void AdvanceDestruction()
    {
        axle.GetLinearVelocity().SetZero();
        leftWheel.GetLinearVelocity().SetZero();
        rightWheel.GetLinearVelocity().SetZero();
        axle.SetAngularVelocity((game.NextRandom() - 0.5) * 100);
        leftWheel.SetAngularVelocity(0);
        rightWheel.SetAngularVelocity(0);
        if (destructionTimer < 2)
        {
            b2Vec2 respawnPosition = nextGate.lastGate.centerPoint;
            Fix clearance = (axleLength + wheelRadius) * 0.7;
            Fix carIndex = 0;
            while (carIndex < game.cars.Count)
            {
                Car otherCar = game.cars[(int)(carIndex)];
                if (otherCar != this)
                {
                    Fix distanceX = otherCar.getCenterX() - respawnPosition.x;
                    Fix distanceY = otherCar.getCenterY() - respawnPosition.y;
                    Fix distanceSquared = distanceX * distanceX + distanceY * distanceY;
                    if (distanceSquared < clearance * clearance)
                    {
                        return;
                    }
                }
                carIndex++;
            }
            destructionTimer = 0;
            axle.SetXForm(respawnPosition.Copy(), 0);
            RespawnCount++;
            leftWheel.SetXForm(
                new b2Vec2(respawnPosition.x - axleLength / 2, respawnPosition.y),
                0
            );
            rightWheel.SetXForm(
                new b2Vec2(respawnPosition.x + axleLength / 2, respawnPosition.y),
                0
            );
            axle.SetAngularVelocity(0);
        }
        else
        {
            destructionTimer -= 1;
        }
    }

    public List<Car> NearbyCars(Fix radius)
    {
        List<Car> nearbyCars = [];
        foreach (Car otherCar in game.cars)
        {
            if (otherCar != this)
            {
                b2Vec2 delta = axle.GetPosition().Copy();
                delta.Subtract(otherCar.axle.GetPosition());
                if (delta.LengthSquared() < radius * radius)
                {
                    nearbyCars.Add(otherCar);
                }
            }
        }
        return nearbyCars;
    }

    private void UpdateWheelAxis()
    {
        wheelAxis.SetV(rightWheel.GetPosition());
        wheelAxis.Subtract(leftWheel.GetPosition());
        wheelAxis.Normalize();
    }

    private bool HasGroundNormal()
    {
        if (leftGroundPoint == null || rightGroundPoint == null)
        {
            return false;
        }
        Fix midX = (leftGroundPoint.x + rightGroundPoint.x) * 0.5;
        Fix midY = (leftGroundPoint.y + rightGroundPoint.y) * 0.5;
        var left = leftWheel.GetPosition();
        return -wheelAxis.y * left.x + wheelAxis.x * left.y > -wheelAxis.y * midX + wheelAxis.x * midY;
    }

    public b2Vec2 Velocity()
    {
        return axle.GetLinearVelocity();
    }

    public override void contactMade(b2ContactPoint contact)
    {
        b2Shape wheelShape;
        b2Shape otherShape;
        if (contact.shape1.m_body == leftWheel || contact.shape1.m_body == rightWheel)
        {
            wheelShape = contact.shape1;
            otherShape = contact.shape2;
        }
        else
        {
            if (!(contact.shape2.m_body == leftWheel || contact.shape2.m_body == rightWheel))
            {
                return;
            }
            wheelShape = contact.shape2;
            otherShape = contact.shape1;
        }
        // Ignore tangential motion and gentle contacts while rolling. The race
        // listener skips contact.velocity, so project relative body speed here.
        if (index < game.Cameras.Length && !otherShape.IsSensor())
        {
            var first = contact.shape1.m_body.GetLinearVelocity();
            var second = contact.shape2.m_body.GetLinearVelocity();
            Fix closingSpeed = (first.x - second.x) * contact.normal.x + (first.y - second.y) * contact.normal.y;
            if (closingSpeed >= 8)
                LastImpactFrame = game.frameNumber;
        }
        if (wheelShape.m_body == leftWheel)
        {
            (leftGroundPoint ??= new()).SetV(contact.position);
            leftContactBody = otherShape.m_body;
            leftGrounded = true;
        }
        else
        {
            (rightGroundPoint ??= new()).SetV(contact.position);
            rightContactBody = otherShape.m_body;
            rightGrounded = true;
        }
        if (
            RaceMath.Truth(otherShape.m_body.m_userData)
            && ((BodyTags)otherShape.m_body.m_userData).tile != null
        )
        {
            tileTouchLastFrame = game.frameNumber;
        }
        // The original game shares the most recent cue on wheel contact in every mode.
        if (otherShape.m_body.m_userData is BodyTags { car: { } otherCar })
        {
            if (aiInstructionFrame < otherCar.aiInstructionFrame)
            {
                aiInstruction = otherCar.aiInstruction;
                aiInstructionFrame = otherCar.aiInstructionFrame;
            }
            else
            {
                otherCar.aiInstruction = aiInstruction;
                otherCar.aiInstructionFrame = aiInstructionFrame;
            }
        }
    }

    public override void contactLost(b2ContactPoint contact)
    {
        b2Shape wheelShape;
        b2Shape otherShape;
        if (contact.shape1.m_body == leftWheel || contact.shape1.m_body == rightWheel)
        {
            wheelShape = contact.shape1;
            otherShape = contact.shape2;
        }
        else
        {
            if (!(contact.shape2.m_body == leftWheel || contact.shape2.m_body == rightWheel))
            {
                return;
            }
            wheelShape = contact.shape2;
            otherShape = contact.shape1;
        }
        if (wheelShape.m_body == leftWheel)
        {
            if (otherShape.m_body == leftContactBody)
            {
                leftGrounded = false;
            }
        }
        else if (otherShape.m_body == rightContactBody)
        {
            rightGrounded = false;
        }
    }

    public Fix getCenterX()
    {
        return axle.GetWorldCenter().x;
    }

    public override void contactHeld(b2ContactPoint contact)
    {
        b2Shape wheelShape;
        b2Shape otherShape;
        if (contact.shape1.m_body == leftWheel || contact.shape1.m_body == rightWheel)
        {
            wheelShape = contact.shape1;
            otherShape = contact.shape2;
        }
        else
        {
            if (!(contact.shape2.m_body == leftWheel || contact.shape2.m_body == rightWheel))
            {
                return;
            }
            wheelShape = contact.shape2;
            otherShape = contact.shape1;
        }
        if (wheelShape.m_body == leftWheel)
        {
            (leftGroundPoint ??= new()).SetV(contact.position);
            leftContactBody = otherShape.m_body;
            leftGrounded = true;
        }
        else
        {
            (rightGroundPoint ??= new()).SetV(contact.position);
            rightContactBody = otherShape.m_body;
            rightGrounded = true;
        }
        if (
            RaceMath.Truth(otherShape.m_body.m_userData)
            && ((BodyTags)otherShape.m_body.m_userData).tile != null
        )
        {
            tileTouchLastFrame = game.frameNumber;
        }
    }

    public Fix getCenterY()
    {
        return axle.GetWorldCenter().y;
    }

    public void Finish()
    {
        if (finished)
        {
            return;
        }
        finished = true;
        finishFrameNumber = game.frameNumber;
        if (game.multiplayerGame)
        {
            if (rank == 2)
            {
                if (index == 1)
                {
                    ++game.player1Score;
                }
                else
                {
                    ++game.player2Score;
                }
            }
        }
        else if (index == 0)
        {
            if (rank == 1)
            {
                game.score += game.levelScore();
            }
        }
    }

    public override void advance()
    {
        if (destructionTimer > 0)
        {
            AdvanceDestruction();
        }
        else if (restorationTimer > 0)
        {
            AdvanceRecovery();
        }
        Drive();
        UpdateHandicap();
        UpdateGates();
        // The wheels are centered circles. Applying forces doesn't change their
        // pose or velocity until the next world step, so both operations share this axis.
        UpdateWheelAxis();
        Fix speed = b2Math.b2Dot(wheelAxis, axle.GetLinearVelocity());
        ApplyWheelForces(speed);
        bool flipped = HasGroundNormal();
        UpdateTrail(flipped ? -speed : speed, flipped);
        lastAdvanceFrame = game.frameNumber;
    }

    public void AdvanceRecovery()
    {
        restorationTimer -= 1;
    }

    private void UpdateTrail(Fix speed, bool groundNormalFlipped)
    {
        if (speed < cruiseSpeed || leftAirTime > MAG_TIME || rightAirTime > MAG_TIME)
        {
            if (FixMath.Abs(axle.GetLinearVelocity().x) > 2 && FixMath.Abs(speed) > 2)
            {
                riderReversed = speed < 0;
            }
            targetRiderAngleDegrees = groundNormalFlipped ? 180 : 0;
        }
        riderAngleDegrees =
            (riderAngleDegrees - targetRiderAngleDegrees) * 0.95 + targetRiderAngleDegrees;
        if (game.frameNumber != lastAdvanceFrame)
        {
            riderFrame = RaceMath.MoveTowards(riderFrame, riderReversed ? 5 : 1, 1);
        }
        var wheel = (speed > 0 != groundNormalFlipped ? leftWheel : rightWheel).GetPosition();
        var normal = axle.GetXForm().R.col2;
        Fix offset = groundNormalFlipped ? TrailOffset : -TrailOffset;
        Fix dx = normal.x * offset, dy = normal.y * offset;
        Fix opacity = FixMath.Abs(speed / 16);
        lightTrail.Push(wheel.x + dx, wheel.y + dy, opacity);
        lightTrail.length = RaceMath.MoveTowards(
            lightTrail.length,
            FixMath.Abs(60 * speed / 16),
            2
        );
        lightTrail2.Push(wheel.x - dx, wheel.y - dy, opacity);
        lightTrail2.length = RaceMath.MoveTowards(
            lightTrail2.length,
            FixMath.Abs(32 * speed / 16),
            2
        );
        if (
            game.introTime > 50
            && game.introTime < 110
            && index == 0
            && !game.demoGame
            && !game.multiplayerGame
        )
        {
            arrowOpacity = 2;
        }
        else if (arrowOpacity > 0)
        {
            arrowOpacity -= 0.02;
        }
    }

    public b2Vec2 PredictPosition(Fix time)
    {
        b2Vec2 predictedPosition = axle.GetPosition().Copy();
        b2Vec2 displacement = axle.GetLinearVelocity().Copy();
        displacement.Multiply(time);
        predictedPosition.Add(displacement);
        return predictedPosition;
    }

    internal static bool InRenderBounds(Fix x, Fix y, RaceCamera camera) =>
        x >= -100 && x <= (Fix)camera.Width + 100 && y >= -100 && y <= (Fix)Math.Max(400, camera.Height) + 100;

    public override void render(RaceCamera camera) => DrawParts(camera, false);

    internal (Fix X, Fix Y) DrawParts(RaceCamera camera, bool snapshot)
    {
        Fix chassisX = FixMath.Floor(axle.GetPosition().x * 32) - camera.scrollX;
        Fix chassisY = FixMath.Floor(axle.GetPosition().y * 32) - camera.scrollY;
        if (!snapshot && !InRenderBounds(chassisX, chassisY, camera))
            return (chassisX, chassisY);
        Fix axleAngle = axle.GetAngle();
        SpriteTint flashTint = new(1);
        if (destructionTimer > 0)
        {
            if (destructionTimer == 1)
            {
                flashTint = SpriteTint.WhiteOut(0);
            }
            else
            {
                flashTint = SpriteTint.WhiteOut(destructionTimer / DESTROYED_ANIM_DURATION);
            }
        }
        else if (restorationTimer > 0)
        {
            flashTint = SpriteTint.WhiteOut(1 - restorationTimer / RESTORED_ANIM_DURATION);
        }
        var transform = axle.GetXForm();
        for (int wheelIndex = 0; wheelIndex < 2; wheelIndex++)
        {
            b2Body wheel = wheelIndex == 0 ? leftWheel : rightWheel;
            Fix offset = wheelIndex == 0 ? LeftWheelOffset : -Fix.One;
            Fix worldX = transform.position.x + transform.R.col1.x * offset;
            Fix worldY = transform.position.y + transform.R.col1.y * offset;
            Fix wheelX = FixMath.Floor(worldX * 32) - camera.scrollX;
            Fix wheelY = FixMath.Floor(worldY * 32) - camera.scrollY;
            camera.drawRotated(wheelSprite, wheelX, wheelY, 0, flashTint);
            camera.drawRotated(wheelLines, wheelX, wheelY, wheel.GetAngle(), flashTint);
        }
        Fix wrappedAxleAngle = axle.GetAngle() % (FixMath.PI * 2);
        if (wrappedAxleAngle < -FixMath.PI)
        {
            wrappedAxleAngle += FixMath.PI * 2;
        }
        if (wrappedAxleAngle > FixMath.PI)
        {
            wrappedAxleAngle -= FixMath.PI * 2;
        }
        Fix uprightChassisAlpha = 1 - FixMath.Abs(wrappedAxleAngle / FixMath.PI);
        SpriteTint uprightChassisTint = flashTint with { Alpha = (float)uprightChassisAlpha * flashTint.Alpha };
        camera.drawRotated(chassis, chassisX, chassisY, axleAngle + FixMath.PI, flashTint);
        camera.drawRotated(chassis, chassisX, chassisY, axleAngle, uprightChassisTint);
        camera.drawRotated(chassisNumbers, chassisX, chassisY, axleAngle, flashTint);
        camera.drawRotated(
            riders[(int)riderFrame - 1],
            chassisX,
            chassisY,
            axleAngle + riderAngleDegrees * FixMath.PI / 180,
            flashTint
        );
        camera.drawRotated(chassisShine, chassisX, chassisY, 0, flashTint, "lighten");
        if (arrowOpacity > 0)
            camera.drawRotated("bikeArrows", chassisX, chassisY, 0, new SpriteTint((float)arrowOpacity));
        return (chassisX, chassisY);
    }

    public b2Vec2 Position()
    {
        return axle.GetPosition();
    }

    public void UpdateGates()
    {
        if (nextGate != null)
        {
            b2Vec2 position = axle.GetPosition();
            if (nextGate.after(position) && nextGate.aligned(position))
            {
                if (nextGate.isFirst && !finished && !game.demoGame)
                {
                    lap += 1;
                    if (lap == game.level.totalLaps + 1)
                    {
                        if (index == 0)
                        {
                            game.overlay.doOverlay("finish");
                        }
                        else if (index == 1 && game.multiplayerGame)
                        {
                            game.overlay2.doOverlay("finish");
                        }
                        Finish();
                    }
                    else if (lap == highestLap + 1 && lap > 1)
                    {
                        string lapBanner = "lap" + lap.ToString();
                        if (lap == game.level.totalLaps)
                        {
                            lapBanner = "finallap";
                        }
                        if (index == 0)
                        {
                            game.overlay.doOverlay(lapBanner);
                        }
                        else if (index == 1 && game.multiplayerGame)
                        {
                            game.overlay2.doOverlay(lapBanner);
                        }
                    }
                    if (lap > highestLap)
                    {
                        highestLap = lap;
                    }
                }
                nextGate = nextGate.nextGate;
            }
            if (!nextGate.lastGate.after(position) && nextGate.lastGate.aligned(position))
            {
                if (nextGate.lastGate.isFirst && !finished)
                {
                    lap -= 1;
                }
                nextGate = nextGate.lastGate;
            }
        }
    }

    private void ApplyWheelForces(Fix axleForwardSpeed)
    {
        if (leftGrounded)
        {
            leftAirTime = 0;
        }
        else
        {
            leftAirTime += 1;
        }
        if (rightGrounded)
        {
            rightAirTime = 0;
        }
        else
        {
            rightAirTime += 1;
        }
        if (leftWheel.IsSleeping() && rightWheel.IsSleeping() && axle.IsSleeping())
        {
            return;
        }
        downforceDisabled -= 1;
        if (
            FixMath.Abs(axleForwardSpeed) > cruiseSpeed
            && downforceDisabled < 0
            && leftGroundPoint != null
            && rightGroundPoint != null
        )
        {
            downforceDirection.Set(-wheelAxis.y, wheelAxis.x);
            if (
                b2Math.b2Dot(downforceDirection, leftGroundPoint)
                < b2Math.b2Dot(downforceDirection, leftWheel.GetPosition())
            )
            {
                downforceDirection.Multiply(-1);
            }
            bool pressLeft = HasSurface(leftWheel);
            bool pressRight = HasSurface(rightWheel);
            downforceDirection.Multiply(20);
            if (pressLeft) applyGravity(leftWheel, downforceDirection);
            if (pressRight) applyGravity(rightWheel, downforceDirection);
        }
        applyGravity(leftWheel);
        applyGravity(rightWheel);
        applyGravity(axle);

        bool HasSurface(b2Body wheel)
        {
            probePosition.SetV(downforceDirection);
            probePosition.Multiply(wheelRadius + 0.5);
            probePosition.Add(wheel.GetPosition());
            return ShapeAt(probePosition) != null;
        }
    }

    private readonly b2Shape[] nearbyShapes = new b2Shape[1000];
    private readonly b2AABB queryBounds = new();

    public b2Shape ShapeAt(b2Vec2 position)
    {
        queryBounds.lowerBound.Set(position.x - 0.01, position.y - 0.01);
        queryBounds.upperBound.Set(position.x + 0.01, position.y + 0.01);
        int count = game.world.Query(queryBounds, nearbyShapes, nearbyShapes.Length);
        for (int i = 0; i < count; i++)
        {
            var shape = nearbyShapes[i];
            if (shape.TestPoint(shape.m_body.GetXForm(), position))
                return shape;
        }
        return null;
    }

    public Fix forwardSpeed()
    {
        UpdateWheelAxis();
        Fix speedAlongAxle = b2Math.b2Dot(axle.GetLinearVelocity(), wheelAxis);
        return HasGroundNormal() ? -speedAlongAxle : speedAlongAxle;
    }

    public void Drive()
    {
        bool wantsLeft = false;
        bool wantsRight = false;
        bool wantsJump = false;
        if (index == 0 && !finished && !game.demoGame)
        {
            wantsLeft = game.KeyDown(37);
            wantsRight = game.KeyDown(39);
            wantsJump = game.KeyDown(38);
            if (!game.multiplayerGame)
            {
                wantsLeft |= game.KeyDown("A"[0]);
                wantsRight |= game.KeyDown("D"[0]);
                wantsJump |= game.KeyDown("W"[0]);
            }
        }
        else if (index == 1 && game.multiplayerGame && !finished && !game.demoGame)
        {
            wantsLeft = game.KeyDown("A"[0]);
            wantsRight = game.KeyDown("D"[0]);
            wantsJump = game.KeyDown("W"[0]);
        }
        else
        {
            Fix column = FixMath.Floor(axle.GetPosition().x * TilesPerUnit);
            Fix row = FixMath.Floor(axle.GetPosition().y * TilesPerUnit);
            if (column != previousAiColumn || row != previousAiRow)
            {
                string tileInstruction = game.level.DirectionAt((int)column, (int)row);
                if (RaceMath.Truth(tileInstruction))
                {
                    if (tileInstruction == "be" || tileInstruction == "bd")
                    {
                        aiHandicapEnabled = tileInstruction == "be";
                    }
                    else if (tileInstruction != aiInstruction)
                    {
                        aiInstruction = tileInstruction;
                        aiInstructionFrame = game.frameNumber;
                    }
                }
            }
            string steeringInstruction = aiInstruction;
            if (steeringInstruction.Length > 0 && steeringInstruction[0] == 'i')
            {
                aiInstruction = "i r";
                foreach (ActiveObject source in game.level.activeList)
                {
                    if (source.transmitsAI && source.inheritedAI(this))
                        break;
                }
                steeringInstruction = aiInstruction switch
                {
                    "i l" => "l",
                    "i r" => "r",
                    "i n" => "n",
                    _ => aiInstruction.Slice(2)
                };
            }
            if (steeringInstruction == "r")
            {
                wantsLeft = false;
                wantsRight = true;
                wantsJump = false;
            }
            else if (steeringInstruction == "l")
            {
                wantsLeft = true;
                wantsRight = false;
                wantsJump = false;
            }
            else if (steeringInstruction == "rf")
            {
                wantsRight = forwardSpeed() > cruiseSpeed / 2;
                wantsLeft = !wantsRight;
                wantsJump = false;
            }
            else if (steeringInstruction == "lf")
            {
                wantsLeft = forwardSpeed() < -cruiseSpeed / 2;
                wantsRight = !wantsLeft;
                wantsJump = false;
            }
            else if (steeringInstruction == "ls")
            {
                wantsLeft = wheelSpin > -8;
                wantsRight = !wantsLeft;
                wantsJump = false;
            }
            else if (steeringInstruction == "rs")
            {
                wantsRight = wheelSpin < 8;
                wantsLeft = !wantsRight;
                wantsJump = false;
            }
            else if (steeringInstruction == "n")
            {
                wantsLeft = wantsRight = wantsJump = false;
            }
            else if (steeringInstruction == "j")
            {
                wantsLeft = wantsRight = false;
                wantsJump = true;
            }
            else if (steeringInstruction == "jl")
            {
                if (forwardSpeed() < 0)
                {
                    wantsJump = true;
                }
                else
                {
                    wantsRight = true;
                }
            }
            else if (steeringInstruction == "jr")
            {
                if (forwardSpeed() > 0)
                {
                    wantsJump = true;
                }
                else
                {
                    wantsLeft = true;
                }
            }
        }
        if (game.introTime < RaceContext.IntroDuration)
        {
            wantsLeft = wantsRight = wantsJump = false;
        }
        if (wantsJump && !jumpLatched)
        {
            if (leftAirTime <= 2 && rightAirTime <= 2)
            {
                UpdateWheelAxis();
                Fix jump = HasGroundNormal() ? 350 * 3 : -350 * 3;
                b2Vec2 up = axle.GetXForm().R.col2;
                Fix jumpX = up.x * jump, jumpY = up.y * jump;
                leftWheel.ApplyCenterForce(jumpX, jumpY);
                rightWheel.ApplyCenterForce(jumpX, jumpY);
                leftAirTime = MAG_TIME + 2;
                rightAirTime = MAG_TIME + 2;
                downforceDisabled = 20;
                jumpLatched = true;
                LastJumpFrame = game.frameNumber;
            }
        }
        else if (!wantsJump)
        {
            jumpLatched = false;
        }
        if (boostTime > 0)
        {
            boostTime -= 1;
        }
        Fix targetWheelSpeed = 0;
        if (wantsRight)
        {
            targetWheelSpeed = maxWheelSpeed;
            wheelSpin = FixMath.Max(wheelSpin, leftWheel.m_angularVelocity);
        }
        else if (wantsLeft)
        {
            targetWheelSpeed = -maxWheelSpeed;
            wheelSpin = FixMath.Min(wheelSpin, leftWheel.m_angularVelocity);
        }
        wheelSpin = RaceMath.MoveTowards(wheelSpin, targetWheelSpeed, wheelAcceleration);
        if (targetWheelSpeed != 0)
        {
            leftWheel.SetAngularVelocity(wheelSpin);
            rightWheel.SetAngularVelocity(wheelSpin);
        }
        else
        {
            if (leftWheel.IsSleeping() && rightWheel.IsSleeping() && axle.IsSleeping())
            {
                return;
            }
            leftWheel.m_angularVelocity = rightWheel.m_angularVelocity = RaceMath.MoveTowards(
                leftWheel.m_angularVelocity,
                0,
                0.1
            );
        }
        rightWheel.SetXForm(rightWheel.GetPosition(), leftWheel.GetAngle());
        axle.ApplyTorque(targetWheelSpeed / 5);
    }

    public void UpdateHandicap()
    {
        linearPosition = nextGate.fromLast(axle.GetPosition());
        linearPosition = (linearPosition + nextGate.lastGate.index) / game.level.gates.Count;
        linearPosition += lap - 1;
        wheelAcceleration = 0.15;
        maxWheelSpeed = 32;
        cruiseSpeed = 12;
        if (index != 0 && game.cars[0].rank != 0 && !game.multiplayerGame && aiHandicapEnabled)
        {
            Fix lead = linearPosition - game.cars[0].linearPosition;
            if (lead > 0.2)
            {
                if (lead > 1)
                {
                    lead = 1;
                }
                wheelAcceleration = 0.15 - lead * 0.1;
                maxWheelSpeed = 32 - lead * 10;
                cruiseSpeed = 12 + lead * 2;
            }
            else if (lead < -0.2)
            {
                if (lead < -1)
                {
                    lead = -1;
                }
                wheelAcceleration = 0.15 + -lead * 0.15;
                maxWheelSpeed = 32 + -lead * 10;
                cruiseSpeed = 12 - -lead * 4;
            }
        }
        if (boostTime > 0)
        {
            maxWheelSpeed += 4;
            wheelAcceleration += 0.05;
        }
    }

    public void hitLaser()
    {
        if (destructionTimer == 0)
        {
            destructionTimer = DESTROYED_ANIM_DURATION;
            LastImpactFrame = game.frameNumber;
            restorationTimer = RESTORED_ANIM_DURATION;
            if (game.onScreen(axle.GetPosition().x * 32, axle.GetPosition().y * 32))
            {
                game.PlaySound(nameof(FlipsideResources.SoundLaser));
            }
        }
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
        hash.Add(leftAirTime);
        hash.Add(rightAirTime);
        hash.Add(riderReversed);
        hash.Add(boostTime);
        hash.Add(jumpLatched);
        hash.Add(riderFrame);
        hash.Add(downforceDisabled);
        hash.Add(rank);
        hash.Add(aiInstructionFrame);
        hash.Add(wheelSpin);
        hash.Add(tileTouchLastFrame);
        hash.Add(wheelAcceleration);
        hash.Add(aiInstruction);
        hash.Add(leftGrounded);
        hash.Add(rightGrounded);
        hash.Add(aiHandicapEnabled);
        hash.Add(linearPosition);
        hash.Add(targetRiderAngleDegrees);
        hash.Add(finished);
        hash.Add(riderAngleDegrees);
        hash.Add(restorationTimer);
        hash.Add(finishFrameNumber);
        hash.Add(destructionTimer);
        hash.Add(highestLap);
        hash.Add(lap);
        hash.Add(arrowOpacity);
        hash.Add(lastAdvanceFrame);
        hash.Add(maxWheelSpeed);
        hash.Add(cruiseSpeed);
        hash.Add(index);
        hash.Add(previousAiColumn);
        hash.Add(previousAiRow);
        hash.Add((int)nextGate.index);
        if (leftGroundPoint != null)
        {
            hash.Add(leftGroundPoint.x);
            hash.Add(leftGroundPoint.y);
        }
        if (rightGroundPoint != null)
        {
            hash.Add(rightGroundPoint.x);
            hash.Add(rightGroundPoint.y);
        }
    }
}
