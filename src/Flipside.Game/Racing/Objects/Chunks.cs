#nullable disable
namespace Flipside.Game.Racing;

internal class Chunks : ActiveObject
{
    public List<b2Body> fragments = [];

    public List<string> fragmentArt = [];

    public Chunks(RaceContext game, Fix gridX, Fix gridY)
        : base(game)
    {
        Fix vertexIndex;
        string spriteName;

        Fix column = 0;
        while (column <= 1)
        {
            Fix row = 0;
            while (row <= 1)
            {
                Fix physicsX = (gridX + 0.25 + 0.5 * column) * 64 / 32;
                Fix physicsY = (gridY + 0.25 + 0.5 * row) * 64 / 32;
                b2BodyDef bodyDefinition = new b2BodyDef();
                bodyDefinition.position.Set(physicsX, physicsY);
                b2Body fragment = CreateBody(bodyDefinition);
                fragment.SetUserData(new BodyTags { activeObject = this, chunk = this });
                b2PolygonDef fragmentShape = new b2PolygonDef();
                Fix shapeVariant = FixMath.Floor(game.NextRandom() * 4);
                switch ((int)shapeVariant)
                {
                    case 0:
                        fragmentShape.SetAsBox(0.35, 0.35);
                        spriteName = "chunkSmallBox";
                        break;
                    case 1:
                        fragmentShape.vertexCount = 4;
                        fragmentShape.vertices[0] = new b2Vec2(-0.35, -0.35);
                        fragmentShape.vertices[1] = new b2Vec2(0.35, -0.35);
                        fragmentShape.vertices[2] = new b2Vec2(0.35, 0.1);
                        fragmentShape.vertices[3] = new b2Vec2(-0.35, 0.35);
                        spriteName = "chunkCutBox";
                        break;
                    case 2:
                        fragmentShape.vertexCount = 5;
                        vertexIndex = 0;
                        while (vertexIndex < 5)
                        {
                            fragmentShape.vertices[(int)(vertexIndex)] = new b2Vec2(
                                Trig.getCos(360 * vertexIndex / 5) * 0.5,
                                Trig.getSin(360 * vertexIndex / 5) * 0.5
                            );
                            vertexIndex++;
                        }
                        spriteName = "chunkPentagon";
                        break;
                    default:
                        fragmentShape.vertexCount = 3;
                        vertexIndex = 0;
                        while (vertexIndex < 3)
                        {
                            fragmentShape.vertices[(int)(vertexIndex)] = new b2Vec2(
                                Trig.getCos(360 * vertexIndex / 3) * 0.3,
                                Trig.getSin(360 * vertexIndex / 3) * 0.3
                            );
                            vertexIndex++;
                        }
                        spriteName = "chunkTriangle";
                        break;
                }

                fragmentArt.Add(spriteName);
                fragmentShape.density = 0.05;
                fragment.CreateShape(fragmentShape);
                fragment.SetMassFromShapes();
                fragments.Add(fragment);
                row++;
            }
            column++;
        }
    }

    public override void advance()
    {
        foreach (b2Body fragment in fragments)
        {
            applyGravity(fragment);
        }
    }

    public override void render(RaceCamera camera)
    {
        Fix fragmentIndex = 0;
        while (fragmentIndex < fragments.Count)
        {
            Fix screenX = fragments[(int)(fragmentIndex)].GetPosition().x * 32 - camera.scrollX;
            Fix screenY = fragments[(int)(fragmentIndex)].GetPosition().y * 32 - camera.scrollY;
            camera.drawRotated(
                fragmentArt[(int)(fragmentIndex)],
                screenX,
                screenY,
                fragments[(int)(fragmentIndex)].GetAngle()
            );
            fragmentIndex++;
        }
    }

    internal override void WriteState(ref RaceSession.RaceHash hash)
    {
        base.WriteState(ref hash);
    }
}
