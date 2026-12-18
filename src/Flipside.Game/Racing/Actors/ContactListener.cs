#nullable disable
namespace Flipside.Game.Racing;

internal class ContactListener : b2ContactListener
{
    // Race actors copy any retained position and do not use relative velocity.
    internal override void PrepareMotion(b2ContactPoint contact, b2ManifoldPoint point) =>
        contact.shape1.m_body.GetWorldPoint(point.localPoint1, contact.position);

    internal override bool NeedsResult => false;

    public override void Persist(b2ContactPoint contact)
    {
        b2Body firstBody = contact.shape1.m_body;
        b2Body secondBody = contact.shape2.m_body;
        if (RaceMath.Truth(firstBody.m_userData) && ((BodyTags)firstBody.m_userData).contactHeld)
        {
            ((BodyTags)firstBody.m_userData).activeObject.contactHeld(contact);
        }
        if (RaceMath.Truth(secondBody.m_userData) && ((BodyTags)secondBody.m_userData).contactHeld)
        {
            ((BodyTags)secondBody.m_userData).activeObject.contactHeld(contact);
        }
    }

    public override void Add(b2ContactPoint contact)
    {
        b2Body firstBody = contact.shape1.m_body;
        b2Body secondBody = contact.shape2.m_body;
        if (RaceMath.Truth(firstBody.m_userData) && ((BodyTags)firstBody.m_userData).contactMade)
        {
            ((BodyTags)firstBody.m_userData).activeObject.contactMade(contact);
        }
        if (RaceMath.Truth(secondBody.m_userData) && ((BodyTags)secondBody.m_userData).contactMade)
        {
            ((BodyTags)secondBody.m_userData).activeObject.contactMade(contact);
        }
    }

    public override void Remove(b2ContactPoint contact)
    {
        b2Body firstBody = contact.shape1.m_body;
        b2Body secondBody = contact.shape2.m_body;
        if (RaceMath.Truth(firstBody.m_userData) && ((BodyTags)firstBody.m_userData).contactLost)
        {
            ((BodyTags)firstBody.m_userData).activeObject.contactLost(contact);
        }
        if (RaceMath.Truth(secondBody.m_userData) && ((BodyTags)secondBody.m_userData).contactLost)
        {
            ((BodyTags)secondBody.m_userData).activeObject.contactLost(contact);
        }
    }

    internal override void RemoveDestroyedPoint(b2ContactPoint contact)
    {
        // Flipside's Flash listener receives the first shape in both slots on pair
        // destruction. This affects which wheels clear their grounded state.
        var second = contact.shape2;
        contact.shape2 = contact.shape1;
        try { Remove(contact); }
        finally { contact.shape2 = second; }
    }
}
