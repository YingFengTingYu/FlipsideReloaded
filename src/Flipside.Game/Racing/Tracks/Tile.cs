#nullable disable
namespace Flipside.Game.Racing;

internal class Tile
{
    protected readonly RaceContext game;

    public b2Body body = null;

    public bool covered = false;

    public Fix column;

    public Fix row;

    public string tileName = null;

    public bool large = false;

    public Tile(RaceContext game, Fix tileColumn, Fix tileRow)
    {
        this.game = game;
        column = tileColumn;
        row = tileRow;
    }

    internal List<Fix> CurveSamples(Fix sampleCount)
    {
        List<Fix> samples = [];
        Fix sampleIndex = 0;
        while (sampleIndex <= sampleCount)
        {
            samples.Add(FixMath.Sin(sampleIndex / sampleCount * (FixMath.PI / 2)));
            sampleIndex++;
        }
        return samples;
    }

    public void makeSprite(string spriteSuffix, string prefix = "tile_")
    {
        tileName = prefix + spriteSuffix;
    }

    public void destroy()
    {
        if (body != null)
        {
            game.world.DestroyBody(body);
            body = null;
        }
    }

    public void makeSolid(string collisionCode)
    {
        Fix curveWidthInTiles = Fix.NaN;
        if (covered)
        {
            return;
        }
        b2BodyDef bodyDefinition = new b2BodyDef();
        bodyDefinition.position.Set((column + 0.5) * 64 / 32, (row + 0.5) * 64 / 32);
        body = game.world.CreateBody(bodyDefinition);
        body.SetUserData(new BodyTags { tile = this });
        if (collisionCode.Slice(0, 1) == "r" || collisionCode.Slice(0, 1) == "c")
        {
            Fix orientation = collisionCode.ToLowerInvariant()[1] - "a"[0];
            curveWidthInTiles = 1 + (int)(orientation / 4);
            orientation %= 4;
            bool isConcaveCurve = collisionCode.Slice(0, 1) == "c";
            List<Fix> verticalSamples = CurveSamples(curveWidthInTiles > 1 ? 12 : 6);
            List<Fix> horizontalSamples = verticalSamples.ToList();
            horizontalSamples.Reverse();
            bool flipX = false;
            bool flipY = false;
            bool reverseVertexOrder = false;
            if (orientation == 0)
            {
                flipX = true;
                flipY = true;
                reverseVertexOrder = true;
            }
            if (orientation == 1)
            {
                flipX = false;
                flipY = true;
                reverseVertexOrder = false;
            }
            if (orientation == 2)
            {
                flipX = true;
                flipY = false;
                reverseVertexOrder = false;
            }
            if (orientation == 3)
            {
                flipX = false;
                flipY = false;
                reverseVertexOrder = true;
            }
            if (isConcaveCurve)
            {
                reverseVertexOrder = !reverseVertexOrder;
            }
            Fix sampleIndex = 0;
            while (sampleIndex < verticalSamples.Count - 1)
            {
                Fix firstSampleIndex = reverseVertexOrder ? sampleIndex + 1 : sampleIndex;
                Fix secondSampleIndex = reverseVertexOrder ? sampleIndex : sampleIndex + 1;
                b2PolygonDef curveShape = new b2PolygonDef();
                curveShape.vertexCount = 3;
                curveShape.vertices[0].x = flipX != isConcaveCurve ? -1 : 1;
                curveShape.vertices[0].y = flipY != isConcaveCurve ? -1 : 1;
                curveShape.vertices[1].x =
                    (flipX ? -1 : 1)
                    * 64
                    * curveWidthInTiles
                    * (horizontalSamples[(int)(firstSampleIndex)] - 0.5)
                    / 32;
                curveShape.vertices[1].y =
                    (flipY ? -1 : 1)
                    * 64
                    * curveWidthInTiles
                    * (verticalSamples[(int)(firstSampleIndex)] - 0.5)
                    / 32;
                curveShape.vertices[2].x =
                    (flipX ? -1 : 1)
                    * 64
                    * curveWidthInTiles
                    * (horizontalSamples[(int)(secondSampleIndex)] - 0.5)
                    / 32;
                curveShape.vertices[2].y =
                    (flipY ? -1 : 1)
                    * 64
                    * curveWidthInTiles
                    * (verticalSamples[(int)(secondSampleIndex)] - 0.5)
                    / 32;
                curveShape.vertices[1].x +=
                    (flipX == isConcaveCurve ? -1 : 1) * 32 * (curveWidthInTiles - 1) / 32;
                curveShape.vertices[1].y +=
                    (flipY == isConcaveCurve ? -1 : 1) * 32 * (curveWidthInTiles - 1) / 32;
                curveShape.vertices[2].x +=
                    (flipX == isConcaveCurve ? -1 : 1) * 32 * (curveWidthInTiles - 1) / 32;
                curveShape.vertices[2].y +=
                    (flipY == isConcaveCurve ? -1 : 1) * 32 * (curveWidthInTiles - 1) / 32;
                curveShape.friction = 0.8;
                curveShape.restitution = 0;
                curveShape.filter.categoryBits = 32768;
                body.CreateShape(curveShape);
                sampleIndex++;
            }
            if (curveWidthInTiles > 1)
            {
                large = true;
            }
            return;
        }
        if (collisionCode.Slice(0, 1) == "v")
        {
            Fix orientation = collisionCode.ToLowerInvariant()[1] - "a"[0];
            Fix roundedCorner = orientation;
            if (orientation == 2)
            {
                roundedCorner = 3;
            }
            if (orientation == 3)
            {
                roundedCorner = 2;
            }
            List<Fix> verticalSamples = CurveSamples(curveWidthInTiles > 1 ? 12 : 6);
            List<Fix> horizontalSamples = verticalSamples.ToList();
            horizontalSamples.Reverse();
            b2PolygonDef roundedShape = new b2PolygonDef();
            var polygonVertices = new List<b2Vec2>();
            Fix corner = 0;
            while (corner < 4)
            {
                Fix signX = corner == 1 || corner == 2 ? 1 : -1;
                Fix signY = corner == 2 || corner == 3 ? 1 : -1;
                bool reverseVertexOrder = corner == 1 || corner == 3;
                if (corner == roundedCorner)
                {
                    if (reverseVertexOrder)
                    {
                        Fix sampleIndex = verticalSamples.Count - 1;
                        while (sampleIndex >= 0)
                        {
                            polygonVertices.Add(
                                new b2Vec2(
                                    signX * horizontalSamples[(int)(sampleIndex)],
                                    signY * verticalSamples[(int)(sampleIndex)]
                                )
                            );
                            sampleIndex--;
                        }
                    }
                    else
                    {
                        Fix sampleIndex = 0;
                        while (sampleIndex < verticalSamples.Count)
                        {
                            polygonVertices.Add(
                                new b2Vec2(
                                    signX * horizontalSamples[(int)(sampleIndex)],
                                    signY * verticalSamples[(int)(sampleIndex)]
                                )
                            );
                            sampleIndex++;
                        }
                    }
                }
                else
                {
                    polygonVertices.Add(new b2Vec2(signX, signY));
                }
                corner++;
            }
            roundedShape.vertices = polygonVertices.ToArray();
            roundedShape.vertexCount = polygonVertices.Count;
            roundedShape.friction = 0.8;
            roundedShape.restitution = 0;
            roundedShape.filter.categoryBits = 32768;
            body.CreateShape(roundedShape);
            return;
        }
        b2PolygonDef solidShape = new b2PolygonDef();
        if (collisionCode.Slice(0, 1) == "d")
        {
            solidShape.vertexCount = 3;
            solidShape.vertices[0] = new b2Vec2(-1, -1);
            solidShape.vertices[1] = new b2Vec2(1, 1);
            solidShape.vertices[2] = new b2Vec2(-1, 1);
        }
        else if (collisionCode.Slice(0, 1) == "u")
        {
            solidShape.vertexCount = 3;
            solidShape.vertices[0] = new b2Vec2(1, -1);
            solidShape.vertices[1] = new b2Vec2(1, 1);
            solidShape.vertices[2] = new b2Vec2(-1, 1);
        }
        else if (collisionCode.Slice(0, 2) == "td")
        {
            solidShape.vertexCount = 3;
            solidShape.vertices[0] = new b2Vec2(1, 1);
            solidShape.vertices[1] = new b2Vec2(-1, -1);
            solidShape.vertices[2] = new b2Vec2(1, -1);
        }
        else if (collisionCode.Slice(0, 2) == "tu")
        {
            solidShape.vertexCount = 3;
            solidShape.vertices[0] = new b2Vec2(-1, 1);
            solidShape.vertices[1] = new b2Vec2(-1, -1);
            solidShape.vertices[2] = new b2Vec2(1, -1);
        }
        else
        {
            solidShape.SetAsBox(1, 1);
            Tile adjacentRight = game.level.getTile(column + 1, row);
            if (
                adjacentRight != null
                && !adjacentRight.covered
                && RaceMath.IsNumeric(adjacentRight.tileName.Slice(5))
            )
            {
                solidShape.vertices[1].x += ((Fix)64 / 32);
                solidShape.vertices[2].x += ((Fix)64 / 32);
                adjacentRight.covered = true;
                Tile secondRight = game.level.getTile(column + 2, row);
                if (
                    secondRight != null
                    && !secondRight.covered
                    && RaceMath.IsNumeric(secondRight.tileName.Slice(5))
                )
                {
                    solidShape.vertices[1].x += ((Fix)64 / 32);
                    solidShape.vertices[2].x += ((Fix)64 / 32);
                    secondRight.covered = true;
                }
            }
            else
            {
                Tile adjacentBelow = game.level.getTile(column, row + 1);
                if (
                    adjacentBelow != null
                    && !adjacentBelow.covered
                    && RaceMath.IsNumeric(adjacentBelow.tileName.Slice(5))
                )
                {
                    solidShape.vertices[2].y += ((Fix)64 / 32);
                    solidShape.vertices[3].y += ((Fix)64 / 32);
                    adjacentBelow.covered = true;
                }
            }
        }
        solidShape.friction = 0.8;
        solidShape.restitution = 0;
        solidShape.filter.categoryBits = 32768;
        body.CreateShape(solidShape);
    }
}
