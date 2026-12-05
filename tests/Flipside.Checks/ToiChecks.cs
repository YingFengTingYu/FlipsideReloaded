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
        Console.WriteLine("PASS fixed-point TOI tie for a circle on coplanar static faces.");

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
