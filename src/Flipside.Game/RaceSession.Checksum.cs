using Flipside.Game.Racing;

namespace Flipside.Game;

public sealed partial class RaceSession
{
    public uint Checksum()
    {
        var hash = new RaceHash();
        hash.Add(Frame);
        hash.Add(Track);
        hash.Add(TotalLaps);
        hash.Add(game.CompletedAt);
        hash.Add(Winner);
        hash.Add(game.RandomState);
        hash.Add(game.level.FinishDelay);
        hash.Add(game.forceDisabled);
        hash.Add(game.forceLastFrame);
        hash.Add(game.forceLastSound);
        hash.Add(game.acceleratorLastSound);
        foreach (bool value in game.Buttons)
            hash.Add(value);
        foreach (var actor in game.level.activeList)
            actor.WriteState(ref hash);
        for (var body = game.world.GetBodyList(); body != null; body = body.GetNext())
        {
            if (body.IsStatic())
                continue;
            var p = body.GetPosition();
            var v = body.GetLinearVelocity();
            hash.Add(p.x);
            hash.Add(p.y);
            hash.Add(body.GetAngle());
            hash.Add(v.x);
            hash.Add(v.y);
            hash.Add(body.GetAngularVelocity());
            hash.Add(body.m_force.x);
            hash.Add(body.m_force.y);
            hash.Add(body.m_torque);
            hash.Add(body.m_sleepTime);
            hash.Add(body.m_flags);
        }
        for (var contact = game.world.m_contactList; contact != null; contact = contact.GetNext())
        {
            hash.Add(contact.m_flags);
            hash.Add(contact.m_manifoldCount);
            for (int i = 0; i < contact.m_manifoldCount; i++)
            {
                var manifold = contact.GetManifolds()[i];
                hash.Add(manifold.normal.x);
                hash.Add(manifold.normal.y);
                hash.Add(manifold.pointCount);
                for (int j = 0; j < manifold.pointCount; j++)
                {
                    var point = manifold.points[j];
                    hash.Add(point.id.key);
                    hash.Add(point.normalImpulse);
                    hash.Add(point.tangentImpulse);
                    hash.Add(point.separation);
                }
            }
        }
        for (var joint = game.world.GetJointList(); joint != null; joint = joint.GetNext())
        {
            hash.Add(joint.m_type);
            switch (joint)
            {
                case b2RevoluteJoint hinge:
                    hash.Add(hinge.m_pivotForce.x);
                    hash.Add(hinge.m_pivotForce.y);
                    hash.Add(hinge.m_motorForce);
                    hash.Add(hinge.m_limitForce);
                    hash.Add(hinge.m_limitState);
                    hash.Add(hinge.m_limitPositionImpulse);
                    break;
                case b2PrismaticJoint slide:
                    hash.Add(slide.m_force);
                    hash.Add(slide.m_torque);
                    hash.Add(slide.m_motorForce);
                    hash.Add(slide.m_limitForce);
                    hash.Add(slide.m_limitState);
                    hash.Add(slide.m_limitPositionImpulse);
                    break;
            }
        }
        return hash.Value;
    }

    internal struct RaceHash
    {
        public uint Value = 2166136261;

        public RaceHash() { }

        public void Add(bool value) => Add(value ? 1u : 0u);

        public void Add(int value) => Add(unchecked((uint)value));

        public void Add(uint value)
        {
            unchecked
            {
                Value = (Value ^ value) * 16777619;
            }
        }

        public void Add(Fix value)
        {
            var bits = (UInt128)value.Raw;
            Add((uint)bits);
            Add((uint)(bits >> 32));
            Add((uint)(bits >> 64));
            Add((uint)(bits >> 96));
        }

        public void Add(string? value)
        {
            Add(value?.Length ?? -1);
            if (value != null)
                foreach (char c in value)
                    Add((int)c);
        }
    }
}
