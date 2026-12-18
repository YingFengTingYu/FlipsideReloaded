using System.Runtime.InteropServices;
using Flipside.Game.Racing;

namespace Flipside.Game;

public sealed partial class RaceSession
{
    private MotionSnapshot? motion;

    /// <summary>Retain the previous world poses and camera positions. Simulation stays at 25 Hz.</summary>
    public bool SmoothMotion
    {
        get => motion is not null;
        set
        {
            if (value == SmoothMotion)
                return;
            motion = value ? new MotionSnapshot(CarCount, PlayerViews, game.level.activeList.Count) : null;
            foreach (var drawing in originalDrawings.Concat(resizedDrawings))
                if (drawing is not null)
                    drawing.Frame = -1;
        }
    }

    private readonly record struct CarPose(DrawSpan Parts, int Respawns, Fix X, Fix Y);
    private readonly record struct CameraPose(int X, int Y, int TargetX, int TargetY);

    private sealed class MotionSnapshot(int carCount, int playerViews, int actorCount)
    {
        // Store poses in world pixels so the same snapshot can be projected into any pane width.
        public readonly RaceCamera World = new(0, 0, false);
        public readonly CarPose[] Cars = new CarPose[carCount];
        public readonly CameraPose[] Cameras = new CameraPose[playerViews];
        public readonly ActorSpans[] Actors = new ActorSpans[actorCount];
        public readonly DrawSpan[] Trails = new DrawSpan[2 * carCount];
        public bool HasPrevious;
    }

    private void CapturePreviousMotion()
    {
        if (motion is not { } snapshot)
            return;
        var world = snapshot.World;
        world.Commands.Clear();
        var actors = game.level.activeList;
        for (int i = 0; i < actors.Count; i++)
        {
            var actor = actors[i];
            int start = world.Commands.Count;
            actor.renderBack(world);
            snapshot.Actors[i].Back = new(start, world.Commands.Count - start);
            start = world.Commands.Count;
            if (actor is Car car)
            {
                var (x, y) = car.DrawParts(world, true);
                snapshot.Cars[(int)car.index] = new(new(start, world.Commands.Count - start), car.RespawnCount, x, y);
            }
            else
            {
                actor.render(world);
                snapshot.Actors[i].Front = new(start, world.Commands.Count - start);
            }
        }
        DrawTrails(world, snapshot.Trails);
        for (int seat = 0; seat < PlayerViews; seat++)
        {
            var camera = game.Cameras[seat];
            snapshot.Cameras[seat] = new(camera.scrollX, camera.scrollY, camera.TargetScrollX, camera.TargetScrollY);
        }
        snapshot.HasPrevious = true;
    }

    private (int X, int Y) PreviousScroll(int player, RaceCamera camera)
    {
        var before = motion!.Cameras[player];
        return (camera.Width == RaceCamera.OriginalWidth ? before.X : camera.VisualScrollX(before.TargetX, camera.Width),
            camera.Height == camera.StageHeight ? before.Y : camera.VisualScrollY(before.TargetY, camera.Height));
    }

    private (IReadOnlyList<RaceDraw> Commands, int StatisticsStart, int PromptStart)
        Interpolate(DrawingPane drawing, int seat, float alpha)
    {
        var camera = drawing.Camera;
        var current = camera.Commands;
        if (motion is not { HasPrevious: true } snapshot)
            return (current, drawing.StatisticsStart, drawing.PromptStart);
        var (previousX, previousY) = PreviousScroll(seat, camera);
        // A respawn moves the tracked car and its camera immediately.
        if (drawing.Cars[seat].Respawns != snapshot.Cars[seat].Respawns)
            return (current, drawing.StatisticsStart, drawing.PromptStart);

        float weight = 1 - alpha;
        float dx = (camera.scrollX - previousX) * weight, dy = (camera.scrollY - previousY) * weight;
        float bx = MathF.IEEERemainder(SkylineX(Track, previousX) - SkylineX(Track, camera.scrollX), SkylineWidth) * weight;
        float by = (SkylineY(previousY, camera.Height) - SkylineY(camera.scrollY, camera.Height)) * weight;
        // All actor spans precede the variable-length trails. Finish writing
        // those spans before appending anything that could resize the list.
        var commands = drawing.Interpolated;
        commands.EnsureCapacity(current.Count);
        CollectionsMarshal.SetCount(commands, drawing.TrailsStart);
        var output = CollectionsMarshal.AsSpan(commands);
        for (int i = 0; i < output.Length; i++)
        {
            RaceDraw part = current[i];
            if (i < drawing.SkylineStart)
                output[i] = part;
            else if (i < drawing.SkylineEnd)
                output[i] = part with { X = part.X + bx, Y = part.Y + by };
            else if (part.IsLine)
                output[i] = ShiftLine(part, dx, dy);
            else
                output[i] = part with { X = part.X + dx, Y = part.Y + dy };
        }

        ReadOnlySpan<RaceDraw> previous = CollectionsMarshal.AsSpan(snapshot.World.Commands);
        ReadOnlySpan<RaceDraw> latest = CollectionsMarshal.AsSpan(current);
        for (int i = 0; i < drawing.Actors.Length; i++)
        {
            var before = snapshot.Actors[i];
            var after = drawing.Actors[i];
            if (before.Back.Count == after.Back.Count)
                BlendParts(previous[before.Back.Range], latest[after.Back.Range], output[after.Back.Range],
                    previousX, previousY, weight);
            // A trapdoor's indicator keeps its slot when the switch changes its color.
            if (before.Front.Count == after.Front.Count)
                BlendParts(previous[before.Front.Range], latest[after.Front.Range], output[after.Front.Range],
                    previousX, previousY, weight, matchBySlot: game.level.activeList[i] is Trapdoor);
        }

        for (int id = 0; id < CarCount; id++)
        {
            CarSpan now = drawing.Cars[id];
            var before = snapshot.Cars[id];
            bool respawned = now.Respawns != before.Respawns;
            // Car parts keep their slots even when the rider changes animation frame.
            if (!respawned && Car.InRenderBounds(before.X - previousX, before.Y - previousY, camera))
                BlendParts(previous[before.Parts.Range], latest[now.Parts.Range], output[now.Parts.Range],
                    previousX, previousY, weight, matchBySlot: true);
        }

        var scroll = (X: camera.scrollX - dx, Y: camera.scrollY - dy);
        for (int i = 0; i < drawing.Trails.Length; i++)
        {
            var trail = latest[drawing.Trails[i].Range];
            if (drawing.Cars[i / 2].Respawns != snapshot.Cars[i / 2].Respawns)
            {
                foreach (var segment in trail)
                    commands.Add(ShiftLine(segment, dx, dy));
            }
            else
                BlendTrail(previous[snapshot.Trails[i].Range], trail, commands, scroll, alpha, dx, dy);
        }

        int offset = commands.Count - drawing.TrailsEnd;
        for (int i = drawing.TrailsEnd; i < drawing.StatisticsStart; i++)
        {
            RaceDraw part = latest[i];
            commands.Add(part.LightRadius > 0
                ? part with { X = part.X + bx, Y = part.Y + by }
                : part with { X = part.X + dx, Y = part.Y + dy });
        }
        commands.AddRange(latest[drawing.StatisticsStart..drawing.PromptStart]);
        for (int i = drawing.PromptStart; i < latest.Length; i++)
        {
            RaceDraw part = latest[i];
            commands.Add(part with { X = part.X + (drawing.PreviousPromptX - part.X) * weight });
        }

        // The single-player start arrow is the last car part and disappears at zero opacity.
        // Keep it attached to the chassis for the last fraction of its fade.
        var player = drawing.Cars[0].Parts;
        var prior = snapshot.Cars[0].Parts;
        if (player.Count > 0 && prior.Count > player.Count && previous[prior.Range][^1] is { Sprite: "bikeArrows" } arrow)
        {
            int end = player.Start + player.Count;
            var chassis = drawing.Interpolated[end - 1];
            drawing.Interpolated.Insert(end, arrow with { X = chassis.X, Y = chassis.Y, Opacity = arrow.Opacity * weight });
            offset++;
        }
        return (drawing.Interpolated, drawing.StatisticsStart + offset, drawing.PromptStart + offset);
    }

    private static void BlendParts(ReadOnlySpan<RaceDraw> before, ReadOnlySpan<RaceDraw> after,
        Span<RaceDraw> output, int scrollX, int scrollY, float weight, bool matchBySlot = false)
    {
        int count = Math.Min(before.Length, after.Length);
        for (int i = 0; i < count; i++)
        {
            RaceDraw a = before[i], b = after[i];
            if ((!matchBySlot && a.Sprite != b.Sprite) || a.IsLine != b.IsLine)
                continue;
            RaceDraw blended = b with
            {
                X = b.X + (a.X - scrollX - b.X) * weight,
                Y = b.Y + (a.Y - scrollY - b.Y) * weight,
                Rotation = b.Rotation + MathF.IEEERemainder(a.Rotation - b.Rotation, MathF.Tau) * weight,
                ScaleX = b.ScaleX + (a.ScaleX - b.ScaleX) * weight,
                ScaleY = b.ScaleY + (a.ScaleY - b.ScaleY) * weight,
                Opacity = b.Opacity + (a.Opacity - b.Opacity) * weight,
                White = b.White + (a.White - b.White) * weight,
            };
            output[i] = b.IsLine ? blended with
            {
                EndX = b.EndX + (a.EndX - scrollX - b.EndX) * weight,
                EndY = b.EndY + (a.EndY - scrollY - b.EndY) * weight,
            } : blended;
        }
    }

    private static RaceDraw ShiftLine(RaceDraw part, float dx, float dy) => part with
    {
        X = part.X + dx, Y = part.Y + dy, EndX = part.EndX + dx, EndY = part.EndY + dy
    };

    private static void BlendTrail(ReadOnlySpan<RaceDraw> before, ReadOnlySpan<RaceDraw> after,
        List<RaceDraw> output, (float X, float Y) scroll, float alpha, float dx = 0, float dy = 0)
    {
        // Each physics step adds one sample. Reveal the new path in order while
        // the older segments fade at the positions where the car drew them.
        int shared = Math.Max(0, after.Length - StepsPerTick);
        int removed = before.Length - shared;
        for (int i = 0; i < removed; i++)
        {
            RaceDraw segment = before[i];
            output.Add(segment with
            {
                X = segment.X - scroll.X,
                Y = segment.Y - scroll.Y,
                EndX = segment.EndX - scroll.X,
                EndY = segment.EndY - scroll.Y,
                Opacity = segment.Opacity * (1 - alpha),
            });
        }
        for (int i = 0; i < shared; i++)
        {
            int older = removed + i;
            float start = older >= 0 ? before[older].Opacity : 0;
            RaceDraw segment = ShiftLine(after[i], dx, dy);
            output.Add(segment with { Opacity = start + (segment.Opacity - start) * alpha });
        }
        for (int i = shared; i < after.Length; i++)
        {
            float length = Math.Min(StepsPerTick * alpha - (StepsPerTick - after.Length + i), 1);
            if (length <= 0)
                break;
            RaceDraw segment = ShiftLine(after[i], dx, dy);
            output.Add(segment with
            {
                EndX = segment.X + (segment.EndX - segment.X) * length,
                EndY = segment.Y + (segment.EndY - segment.Y) * length,
            });
        }
    }
}
