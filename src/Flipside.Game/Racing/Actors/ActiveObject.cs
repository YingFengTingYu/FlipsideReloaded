#nullable disable
namespace Flipside.Game.Racing;

internal class ActiveObject
{
    protected readonly RaceContext game;
    private List<b2Joint> ownedJoints = [];
    private List<b2Body> ownedBodies = [];

    public bool transmitsAI = false;

    public ActiveObject(RaceContext game)
    {
        this.game = game;
    }

    public static void applyGravity(b2Body body, b2Vec2 direction = null)
    {
        b2Vec2 force = new b2Vec2();
        if (!body.IsSleeping() && !body.IsStatic())
        {
            if (direction == null)
            {
                force.x = 0;
                force.y = 10 * body.GetMass();
            }
            else
            {
                force.x = direction.x * 10 * body.m_mass;
                force.y = direction.y * 10 * body.m_mass;
            }
            body.ApplyForce(force, body.GetWorldCenter());
        }
    }

    public virtual void destroy()
    {
        Fix jointIndex = 0;
        while (jointIndex < ownedJoints.Count)
        {
            game.world.DestroyJoint(ownedJoints[(int)jointIndex]);
            jointIndex++;
        }
        ownedJoints = [];

        Fix bodyIndex = 0;
        while (bodyIndex < ownedBodies.Count)
        {
            game.world.DestroyBody(ownedBodies[(int)bodyIndex]);
            bodyIndex++;
        }
        ownedBodies = [];
    }

    public virtual void advance() { }

    public virtual void contactHeld(b2ContactPoint contact) { }

    public virtual b2Body CreateBody(b2BodyDef definition)
    {
        b2Body body = game.world.CreateBody(definition);
        ownedBodies.Add(body);
        return body;
    }

    public virtual b2Body newBody(Fix x, Fix y)
    {
        b2BodyDef definition = new b2BodyDef();
        definition.position.Set(x, y);
        return CreateBody(definition);
    }

    public virtual void contactLost(b2ContactPoint contact) { }

    public virtual void contactMade(b2ContactPoint contact) { }

    public virtual void render(RaceCamera camera) { }

    public virtual bool inheritedAI(Car car)
    {
        return false;
    }

    public virtual b2Joint makeJoint(b2JointDef definition)
    {
        b2Joint joint = game.world.CreateJoint(definition);
        ownedJoints.Add(joint);
        return joint;
    }

    public virtual void renderBack(RaceCamera camera) { }

    internal virtual void WriteState(ref RaceSession.RaceHash hash)
    {
        hash.Add(transmitsAI);
    }
}
