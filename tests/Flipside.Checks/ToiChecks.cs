using Flipside.Game.Racing;

internal static class ToiChecks
{
    public static void Run()
    {
        var world = new b2World(new b2AABB
        {
            lowerBound = new b2Vec2(-10, -10),
            upperBound = new b2Vec2(10, 10),
        }, new b2Vec2(), false);

        b2Shape tire = Circle(), otherTire = Circle();
        b2Shape tile = Box(0, 0, 1);
        var first = Contact(tile, tire);
        var samePlane = Contact(Box(0, 0, 2), tire);
        var offsetPlane = Contact(Box(0, 0.125, 2), tire);
        var differentNormal = Contact(Box(-1.125, 1.5, 1), tire);
        var differentCircle = Contact(tile, otherTire);

        Require(b2World.IsCoincidentImpact(samePlane, first, 2),
            "A coplanar contact two raw units earlier displaced the first contact.");
        Require(!b2World.IsCoincidentImpact(samePlane, first, 3),
            "The tie window hid a contact more than two raw units earlier.");
        Require(!b2World.IsCoincidentImpact(offsetPlane, first, 2),
            "Parallel contacts on different planes were merged.");
        Require(!b2World.IsCoincidentImpact(differentNormal, first, 2),
            "Contacts along different face normals were merged.");
        Require(!b2World.IsCoincidentImpact(differentCircle, first, 2),
            "Contacts belonging to different wheels were merged.");
        Require(b2World.IsCoincidentImpact(samePlane, first, 0),
            "An equal impact time displaced the first contact.");
        CheckContactCallbacks(tile, tire);
        CheckContactReuse(tile, tire, otherTire);
        CheckPairReuse();
        Console.WriteLine("PASS fixed-point TOI ties, contact reuse and broad-phase pair capacity.");

        b2Shape Circle()
        {
            var b = world.CreateBody(new b2BodyDef { position = new b2Vec2(0, 1.5) });
            var shape = b.CreateShape(new b2CircleDef { radius = 0.515625, density = 1 });
            b.SetMassFromShapes();
            return shape;
        }

        b2Shape Box(Fix x, Fix y, Fix halfWidth)
        {
            var body = world.CreateBody(new b2BodyDef { position = new b2Vec2(x, y) });
            var definition = new b2PolygonDef();
            definition.SetAsBox(halfWidth, 1);
            return body.CreateShape(definition);
        }
    }

    private sealed class PointListener : b2ContactListener
    {
        public b2Vec2? AddedAt, PersistedAt;
        public Fix RelativeX, RelativeY;

        public override void Add(b2ContactPoint point)
        {
            AddedAt = point.position;
            RelativeX = point.velocity.x;
            RelativeY = point.velocity.y;
        }

        public override void Persist(b2ContactPoint point) => PersistedAt = point.position;
    }

    private static void CheckContactCallbacks(b2Shape tile, b2Shape tire)
    {
        var listener = new PointListener();
        var contact = new b2PolyAndCircleContact(tile, tire);
        var body = tire.m_body;
        body.m_linearVelocity.Set(3, -2);
        body.m_angularVelocity = -1;
        contact.Update(listener);
        var point = contact.GetManifolds()[0].points[0];
        var velocity = body.GetLinearVelocityFromLocalPoint(point.localPoint2);
        Require(listener.RelativeX == velocity.x && listener.RelativeY == velocity.y,
            "The contact listener lost the relative velocity.");
        var start = listener.AddedAt ?? throw new InvalidOperationException("Missing contact callback.");
        Fix priorX = start.x;
        body.m_xf.position.x += 0.125;
        contact.Update(listener);
        Require(listener.PersistedAt is { } next && next.x != priorX && start.x == priorX,
            "The second callback changed an earlier contact position.");
        body.m_xf.position.x -= 0.125;
        body.m_linearVelocity.SetZero();
        body.m_angularVelocity = 0;
    }

    private static void CheckPairReuse()
    {
        var broadPhase = new b2BroadPhase(new b2AABB
        {
            lowerBound = new b2Vec2(-1, -1),
            upperBound = new b2Vec2(1, 1),
        }, new b2PairCallback());
        var pairs = broadPhase.m_pairManager;
        const int count = b2Settings.b2_maxPairs;
        // Distinct pairs with valid proxy indices, issued in reversed order on reuse.
        static (uint A, uint B) Pair(int i) => ((uint)(i / 256), (uint)(256 + i % 256));

        for (int i = 0; i < count; i++)
        {
            var (a, b) = Pair(i);
            pairs.AddBufferedPair(a, b);
        }
        pairs.Commit();
        Require(pairs.m_pairCount == count && pairs.m_freePair == b2Pair.b2_nullPair,
            "The last broad-phase slot did not terminate the free list.");
        for (int i = 0; i < count; i += 2)
        {
            var (a, b) = Pair(i);
            pairs.RemoveBufferedPair(b, a);
        }
        pairs.Commit();
        Require(pairs.m_pairCount == count / 2, "Removing alternating pairs corrupted the hash chains.");
        for (int i = 0; i < count; i++)
        {
            var (a, b) = Pair(i);
            pairs.AddBufferedPair(b, a);
        }
        pairs.Commit();
        Require(pairs.m_pairCount == count && pairs.m_freePair == b2Pair.b2_nullPair,
            "Refilling the broad phase lost free slots or duplicated pairs.");
    }

    private static void CheckContactReuse(b2Shape tile, b2Shape tire, b2Shape otherTire)
    {
        var pool = new b2Contact.Pool();
        var old = b2Contact.Create(tile, tire, pool);
        old.Update(null);
        old.m_flags |= b2Contact.e_toiFlag | b2Contact.e_islandFlag;
        old.m_toi = 0.5;
        old.m_node1.other = tire.m_body;
        old.GetManifolds()[0].points[0].normalImpulse = 42;
        b2Contact.Destroy(old, pool);
        Require(old.m_shape1 == null && old.m_shape2 == null && old.m_node1.other == null,
            "A pooled contact retained a detached shape or body.");

        otherTire.m_isSensor = true;
        otherTire.m_restitution = 0.75;
        var reused = b2Contact.Create(otherTire, tile, pool);
        Require(ReferenceEquals(old, reused) && reused.GetShape1() == tile && reused.GetShape2() == otherTire,
            "A reversed pair lost its canonical shape order.");
        Require(reused.m_flags == b2Contact.e_nonSolidFlag && reused.m_toi.IsNaN &&
            reused.m_manifoldCount == 0 && reused.m_restitution == 0.75,
            "The contact retained stale collision flags, material or impact time.");
        reused.Update(null);
        Require(reused.m_manifoldCount == 1 && reused.GetManifolds()[0].points[0].normalImpulse == 0,
            "The new pair inherited a warm-start impulse.");
        b2Contact.Destroy(reused, pool);

        var otherWorld = b2Contact.Create(tile, tire, new b2Contact.Pool());
        Require(!ReferenceEquals(reused, otherWorld), "A contact leaked between worlds.");
    }

    private static b2Contact Contact(b2Shape polygon, b2Shape circle)
    {
        var contact = new b2PolyAndCircleContact(polygon, circle);
        contact.Update(null);
        Require(contact.m_manifoldCount == 1, "The test shape did not touch the circle.");
        return contact;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
