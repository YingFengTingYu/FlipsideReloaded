using WindEngine.Resources.Loaders;
using System.Text.Json;
using Flipside.Client.Presentation;
using Flipside.Game;
using Flipside.Game.Racing;
using WindEngine;
using WindEngine.Resources;

internal static class MotionChecks
{
    private static void CheckLapBanners()
    {
        byte[] inputs = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "track1-dual.inputs"));
        using var race = new RaceSession(1, true, 37, laps: 4);
        List<string?> banners = [];
        for (int i = 0; i < inputs.Length; i += 2)
        {
            race.Tick(inputs[i], inputs[i + 1]);
            if (race.View(0).OverlayAge == 0)
                banners.Add(race.DrawList(0)[^1].Text);
        }
        Require(banners.SequenceEqual(["3", "2", "1", "Go!", "Lap 2", "Lap 3", "Final Lap"]),
            "Intermediate laps must display the current lap number, not a finish prompt.");
    }

    public static void Run()
    {
        CheckLapBanners();
        using var original = new RaceSession(1, true, 37);
        using var smooth = new RaceSession(1, true, 37) { SmoothMotion = true };
        int[] moving = new int[2], spinning = new int[2], scrolling = new int[2];
        int turningRiders = 0, slidingPrompts = 0;
        for (int frame = 0; frame < 225; frame++)
        {
            byte a = 2, b = (byte)(frame % 73 < 45 ? 2 : 1);
            var before = new RaceDraw[2][];
            for (int seat = 0; seat < 2; seat++)
                before[seat] = smooth.DrawList(seat).ToArray();
            original.Tick(a, b);
            smooth.Tick(a, b);
            for (int seat = 0; seat < 2; seat++)
            {
                var (current, hud, prompt) = smooth.DrawLayers(seat);
                var (middle, midHud, midPrompt) = smooth.DrawLayers(seat, 0.5f);
                Require(current.Skip(hud).Take(prompt - hud).SequenceEqual(middle.Skip(midHud).Take(midPrompt - midHud)),
                    "Statistics changed between ticks.");
                if (prompt < current.Count)
                {
                    float x = current[prompt].X;
                    float prior = smooth.View(seat).OverlayAge == 0 ? x : before[seat][^1].X;
                    Require(current.Count - prompt == 2 && middle.Count - midPrompt == 2,
                        "Missing prompt artwork or text.");
                    for (int i = 0; i < 2; i++)
                        Require(middle[midPrompt + i] == (current[prompt + i] with { X = (prior + x) / 2 }),
                            "Prompt artwork and text must slide together.");
                    if (prior != x) slidingPrompts++;
                }
                Require(current[0] == middle[0], "Backdrop moved with camera.");
                Require(ReferenceEquals(original.DrawList(seat), original.DrawLayers(seat, 0.5f).Commands),
                    "Smoothing was active by default.");
                if (current[1].X != before[seat][1].X || current[1].Y != before[seat][1].Y)
                    scrolling[seat]++;
                Equal(middle[1].Y, (current[1].Y + before[seat][1].Y) / 2);
                Equal(middle[1].X, current[1].X + MathF.IEEERemainder(before[seat][1].X - current[1].X, 1781) / 2);
                string bike = "bike" + seat;
                string riderPrefix = bike + "Rider-";
                bool Rider(RaceDraw part) => part.Sprite.StartsWith(riderPrefix, StringComparison.Ordinal);
                var oldRider = before[seat].FirstOrDefault(Rider);
                var rider = current.FirstOrDefault(Rider);
                if (oldRider.Sprite is not null && rider.Sprite is not null && oldRider.Sprite != rider.Sprite)
                {
                    var shown = middle.Single(Rider);
                    var body = Chassis(middle, seat);
                    Require(shown.Sprite == rider.Sprite, "The rider changed to the wrong animation frame.");
                    Equal(shown.X, body.X);
                    Equal(shown.Y, body.Y);
                    float angle = MathF.IEEERemainder(oldRider.Rotation - rider.Rotation, MathF.Tau);
                    Equal(shown.Rotation, rider.Rotation + angle / 2);
                    if (MathF.Abs(angle) > .001f)
                        turningRiders++;
                }
                // The Flash axle has asymmetric wheel registrations, +31 and -32 source pixels.
                var chassis = current.FirstOrDefault(x => x.Sprite == bike + "ChassisNumbers");
                if (chassis.Sprite is not null)
                {
                    var wheels = current.Where(x => x.Sprite == bike + "Wheel").ToArray();
                    for (int i = 0; i < 2; i++)
                    {
                        int offset = i == 0 ? 31 : -32;
                        Require(MathF.Abs(wheels[i].X - chassis.X - offset * MathF.Cos(chassis.Rotation)) < 1.01f
                            && MathF.Abs(wheels[i].Y - chassis.Y - offset * MathF.Sin(chassis.Rotation)) < 1.01f,
                            "Wheel position differs from the Flash axle attachment.");
                    }
                }
                foreach (string part in new[] { "ChassisNumbers", "WheelLines" })
                {
                    var previous = before[seat].Where(x => x.Sprite == bike + part).ToArray();
                    var next = current.Where(x => x.Sprite == bike + part).ToArray();
                    var shown = middle.Where(x => x.Sprite == bike + part).ToArray();
                    if (previous.Length != next.Length) continue;
                    for (int i = 0; i < next.Length; i++)
                    {
                        Equal(shown[i].X, (previous[i].X + next[i].X) / 2);
                        Equal(shown[i].Y, (previous[i].Y + next[i].Y) / 2);
                        float angleDelta = MathF.IEEERemainder(previous[i].Rotation - next[i].Rotation, MathF.Tau);
                        Equal(shown[i].Rotation, next[i].Rotation + angleDelta / 2);
                        if (part == "ChassisNumbers" && (shown[i].X != next[i].X || shown[i].Y != next[i].Y
                            || MathF.Abs(angleDelta) > .001f)) moving[seat]++;
                        if (part == "WheelLines" && MathF.Abs(angleDelta) > .01f) spinning[seat]++;
                    }
                }
            }
            Require(smooth.Checksum() == original.Checksum(), "Rendering changed a simulation checksum.");
        }
        Require(moving.Concat(spinning).Concat(scrolling).All(n => n > 0),
            $"Split viewport coverage: chassis {string.Join('/', moving)}, wheels {string.Join('/', spinning)}, camera {string.Join('/', scrolling)}.");
        Require(turningRiders > 0, "No rider changed animation frame while rotating.");
        Require(slidingPrompts == 2 * 4 * 8, "Expected four ticks each way for every countdown prompt in both panes.");
        smooth.SmoothMotion = false;
        Require(smooth.DrawList(0).SequenceEqual(original.DrawList(0)), "Turning smoothing off did not restore original draws.");
        Console.WriteLine($"225 split-screen ticks with matching hashes. Verified {turningRiders} rotating rider changes, midpoint poses, wheel angles, parallax, fixed statistics and sliding prompts.");
        CheckCarEffects();
        CheckMovingTrackObjects(5, "slidingPlatform", rotate: false);
        CheckMovingTrackObjects(8, "drawbridge1", rotate: true);
        CheckTrapdoorLight();
        CheckTrailHead();
        CheckSkylineWrap();
        CheckWidePanes();
        CheckTallPanes();
        CheckTitleFrames();
    }

    private static void CheckCarEffects()
    {
        using var race = new RaceSession(1, false, 37) { SmoothMotion = true };
        var car = race.Driver(0);
        bool arrowGone = false, flash = false, fadeOut = false, fadeIn = false, recovered = false;
        while (race.Frame < 110)
            race.Tick(2, 0);
        while (race.Frame < 165)
        {
            if (race.Frame == 139)
                car.hitLaser();
            int respawns = car.RespawnCount;
            var previous = Chassis(race.DrawList(0), 0);
            var arrow = race.DrawList(0).FirstOrDefault(x => x.Sprite == "bikeArrows");
            race.Tick(2, 0);
            var (current, hud, _) = race.DrawLayers(0);
            var (middle, midHud, _) = race.DrawLayers(0, .5f);
            var next = Chassis(current, 0);
            var shown = Chassis(middle, 0);
            if (arrow.Sprite is not null)
            {
                var after = current.FirstOrDefault(x => x.Sprite == "bikeArrows");
                var visible = middle.Single(x => x.Sprite == "bikeArrows");
                Equal(visible.X, shown.X);
                Equal(visible.Y, shown.Y);
                Equal(visible.Opacity, (arrow.Opacity + after.Opacity) / 2);
                Require(current[hud] == middle[midHud], "Arrow fade shifted the statistics boundary.");
                arrowGone |= after.Sprite is null;
            }
            if (respawns != car.RespawnCount)
            {
                Require(shown == next, "Respawn interpolated across the teleport.");
                continue;
            }
            Equal(shown.White, (previous.White + next.White) / 2);
            Equal(shown.Opacity, (previous.Opacity + next.Opacity) / 2);
            flash |= next.White > previous.White;
            fadeOut |= next.Opacity < previous.Opacity;
            fadeIn |= next.Opacity > previous.Opacity;
            recovered |= next.White < previous.White;
        }
        Require(arrowGone && flash && fadeOut && fadeIn && recovered && car.RespawnCount == 1,
            "Missing start arrow, laser flash or recovery coverage.");
        Console.WriteLine("Verified start arrow fade, laser flash, destruction and respawn opacity.");
    }

    private static void CheckMovingTrackObjects(int track, string sprite, bool rotate)
    {
        const int width = 900;
        using var race = new RaceSession(track, true, 37) { SmoothMotion = true };
        int moving = 0;
        for (int frame = 0; frame < 90; frame++)
        {
            RaceDraw[] previous = race.DrawLayers(0, width: width).Commands.Where(x => x.Sprite == sprite).ToArray();
            race.Tick(0, 0);
            RaceDraw[] current = race.DrawLayers(0, width: width).Commands.Where(x => x.Sprite == sprite).ToArray();
            RaceDraw[] middle = race.DrawLayers(0, 0.5f, width).Commands.Where(x => x.Sprite == sprite).ToArray();
            Require(previous.Length != 0 && current.Length == previous.Length && middle.Length == current.Length,
                $"Missing {sprite} on track {track}.");
            for (int i = 0; i < current.Length; i++)
            {
                Equal(middle[i].X, (previous[i].X + current[i].X) / 2);
                Equal(middle[i].Y, (previous[i].Y + current[i].Y) / 2);
                float angle = MathF.IEEERemainder(previous[i].Rotation - current[i].Rotation, MathF.Tau);
                Equal(middle[i].Rotation, current[i].Rotation + angle / 2);
                if (rotate ? MathF.Abs(angle) > .001f : previous[i].X != current[i].X || previous[i].Y != current[i].Y)
                    moving++;
            }
        }
        Require(moving > 0, $"Track {track} never moved {sprite}.");
        Console.WriteLine($"Verified {sprite} moves between logic ticks on track {track}.");
    }

    private static void CheckTrapdoorLight()
    {
        const int width = 934;
        var inputs = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "track10-dual.inputs"));
        using var race = new RaceSession(10, true, 37) { SmoothMotion = true };
        RaceDraw Light(float alpha) => race.DrawLayers(0, alpha, width).Commands
            .First(x => x.Sprite is "smallGreenLight" or "smallPurpleLight");

        bool green = false, purple = false, visible = false;
        var previous = Light(1);
        for (int tick = 0; tick < 440; tick++)
        {
            race.Tick(inputs[2 * tick], inputs[2 * tick + 1]);
            var current = Light(1);
            if (current.Sprite != previous.Sprite)
            {
                var shown = Light(.5f);
                Require(shown.Sprite == current.Sprite, "The trapdoor light showed the wrong switch state.");
                float dx = shown.X - (previous.X + current.X) / 2;
                float dy = shown.Y - (previous.Y + current.Y) / 2;
                Require(float.Hypot(dx, dy) < .001f, $"The trapdoor light jumped at tick {race.Frame}.");
                green |= shown.Sprite == "smallGreenLight";
                purple |= shown.Sprite == "smallPurpleLight";
                visible |= shown.X is > 0 and < width && shown.Y is > 0 and < 199;
            }
            previous = current;
        }
        Require(green && purple && visible, "Missing a trapdoor light transition or an on-screen sample.");
        Console.WriteLine("Verified moving trapdoor lights across both color changes on track 10.");
    }

    private static void CheckTrailHead()
    {
        const uint playerColor = 0x00ffff;
        using var race = new RaceSession(1, false, 37) { SmoothMotion = true };
        bool Line(RaceDraw part) => part.IsLine && part.Rgb == playerColor && part.Opacity > 0;
        for (int frame = 0; frame < 200; frame++)
        {
            RaceView before = race.View(0);
            RaceDraw[] previous = race.DrawList(0).Where(Line).ToArray();
            race.Tick(2, 0);
            RaceView current = race.View(0);
            RaceDraw[] trail = race.DrawList(0).Where(Line).ToArray();
            if (previous.Length == 0 || trail.Length < 5)
                continue;
            RaceDraw previousHead = previous[^1];
            if (
                MathF.Abs(trail[^5].X + current.ScrollX - previousHead.EndX - before.ScrollX) > .001f ||
                MathF.Abs(trail[^3].EndX - trail[^3].X) < .2f)
                continue;

            RaceDraw[] start = race.DrawLayers(0, 0).Commands.Where(Line).ToArray();
            Require(start.Length == previous.Length, "The old trail lost segments before the clock advanced.");
            for (int i = 0; i < start.Length; i++)
            {
                Equal(start[i].X, previous[i].X);
                Equal(start[i].Y, previous[i].Y);
                Equal(start[i].EndX, previous[i].EndX);
                Equal(start[i].EndY, previous[i].EndY);
                Equal(start[i].Opacity, previous[i].Opacity);
            }
            RaceDraw head = race.DrawLayers(0, .5f).Commands.Last(Line);
            Equal(head.EndX, (trail[^3].X + trail[^3].EndX + current.ScrollX - before.ScrollX) / 2);
            Equal(head.EndY, (trail[^3].Y + trail[^3].EndY + current.ScrollY - before.ScrollY) / 2);
            Console.WriteLine("Verified the trail grows from the previous head along its sampled path.");
            return;
        }
        throw new InvalidOperationException("No moving trail head was available to test.");
    }

    private static void CheckSkylineWrap()
    {
        var inputs = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "track1-dual.inputs"));
        using var race = new RaceSession(1, true, 37) { SmoothMotion = true };
        bool left = false, right = false;
        for (int tick = 0; tick < 400; tick++)
        {
            int previous = race.View(0).ScrollX;
            race.Tick(inputs[2 * tick], inputs[2 * tick + 1]);
            int current = race.View(0).ScrollX;
            // On track 1 the city wraps when the camera crosses x = 400.
            if (tick == 0 || (previous < 400) == (current < 400))
                continue;
            left |= current < previous;
            right |= current > previous;
            foreach (int height in new[] { 200, 589 })
            foreach (float alpha in new[] { 0f, .25f, .5f, .75f, 1f })
            {
                var commands = race.DrawLayers(0, alpha, 550, height).Commands;
                CheckBackdrop(commands, 550);
                float x = 100 - (previous / 4 * (1 - alpha) + current / 4 * alpha);
                Equal(MathF.IEEERemainder(commands[1].X - x, 1781), 0);
            }
        }
        Require(left && right, "The replay did not cross the skyline seam in both directions.");
        Console.WriteLine("Verified full skyline coverage and continuous parallax across both wrap directions.");
    }

    private static void CheckWidePanes()
    {
        const int width = 1101;
        using var wide = new RaceSession(1, true, 37) { SmoothMotion = true };
        using var other = new RaceSession(1, true, 37) { SmoothMotion = true };
        int trackWidth = (int)TrackContent.Read(1).Attribute("w")! * 64;
        int leftTerrain = 0, rightTerrain = 0, edgeCars = 0, interpolatedCars = 0;
        for (int frame = 0; frame < 300; frame++)
        {
            var previous = new RaceDraw[2];
            for (int seat = 0; seat < 2; seat++)
                previous[seat] = Chassis(wide.DrawLayers(seat, width: width).Commands, seat);
            byte second = (byte)(frame % 73 < 45 ? 2 : 1);
            wide.Tick(2, second);
            other.Tick(2, second);
            for (int seat = 0; seat < 2; seat++)
            {
                int alternateWidth = seat == 0 ? 791 : 1917;
                var alternate = other.DrawLayers(seat, 0.4f, alternateWidth);
                CheckBackdrop(alternate.Commands, alternateWidth);
                var legacy = wide.DrawList(seat).ToArray();
                var (current, statistics, prompts) = wide.DrawLayers(seat, width: width);
                var (middle, midStatistics, midPrompts) = wide.DrawLayers(seat, 0.5f, width);
                var originalHud = wide.DrawLayers(seat);
                var originalMiddle = wide.DrawLayers(seat, 0.5f);
                Require(prompts - statistics == midPrompts - midStatistics, "Interpolation changed the statistics layer.");
                Require(current.Skip(statistics).SequenceEqual(legacy.Skip(originalHud.StatisticsStart))
                    && middle.Skip(midStatistics).SequenceEqual(originalMiddle.Commands.Skip(originalMiddle.StatisticsStart)),
                    "A wide pane moved the HUD.");
                CheckBackdrop(current, width);
                CheckBackdrop(middle, width);

                var chassis = Chassis(current, seat);
                var legacyChassis = Chassis(legacy, seat);
                if (chassis.Sprite is not null && legacyChassis.Sprite is not null)
                {
                    float expandLeft = chassis.X - legacyChassis.X;
                    int center = (int)FixMath.Floor(wide.Driver(seat).getCenterX() * 32);
                    int expectedScroll = Math.Clamp(center - width / 2, 0, trackWidth - width);
                    Equal(wide.View(seat).ScrollX - expandLeft, expectedScroll);
                    float originalRight = expandLeft + 550;
                    if (current.Any(x => x.Sprite?.StartsWith("tile_") == true && x.X >= 0 && x.X + 64 <= expandLeft
                        && x.Y >= 0 && x.Y < 199))
                        leftTerrain++;
                    if (current.Any(x => x.Sprite?.StartsWith("tile_") == true && x.X >= originalRight && x.X + 64 <= width
                        && x.Y >= 0 && x.Y < 199))
                        rightTerrain++;
                    var edge = Chassis(current, 1 - seat);
                    if (edge.Sprite is not null && edge.X > 33 && edge.X < width - 33 && edge.Y > 0 && edge.Y < 199
                        && (edge.X + 33 < expandLeft || edge.X - 33 > originalRight))
                    {
                        Require(current.Count(x => x.Sprite == $"bike{1 - seat}Wheel") == 2, "Wide edge car lost a wheel.");
                        edgeCars++;
                    }
                    var interpolated = Chassis(middle, seat);
                    if (previous[seat].Sprite is not null && chassis != interpolated)
                    {
                        Equal(interpolated.X, (previous[seat].X + chassis.X) / 2);
                        Equal(interpolated.Y, (previous[seat].Y + chassis.Y) / 2);
                        interpolatedCars++;
                    }
                }

                // Exercise a resize without advancing the simulation or changing the other pane.
                if (frame % 20 == 0)
                {
                    RaceDraw[] saved = current.ToArray(), savedMiddle = middle.ToArray();
                    const int extremeWidth = 4307;
                    var resized = wide.DrawLayers(seat, 0.5f, extremeWidth);
                    CheckBackdrop(resized.Commands, extremeWidth);
                    Require(resized.Commands.Count(x => x.LightRadius > 0) > 20, "The city lamps stopped repeating.");
                    CheckBackdrop(wide.DrawLayers(seat, 0, 391).Commands, 391);
                    if (frame == 0)
                        CheckBackdrop(wide.DrawLayers(seat, width: trackWidth + 99).Commands, trackWidth + 99);
                    Require(wide.DrawLayers(seat, width: width).Commands.SequenceEqual(saved)
                        && wide.DrawLayers(seat, 0.5f, width).Commands.SequenceEqual(savedMiddle),
                        "Same-frame resizing reused commands or car offsets from another width.");
                    Require(wide.DrawList(seat).SequenceEqual(legacy), "Wide rendering invalidated the original pane.");
                }
                Require(wide.View(seat) == other.View(seat), "Layout width changed the logical camera.");
            }
            Require(wide.Checksum() == other.Checksum(), "Different pane widths changed a simulation checksum.");
        }
        Require(leftTerrain > 0 && rightTerrain > 0 && edgeCars > 0 && interpolatedCars > 0,
            $"Wide pane coverage: left terrain {leftTerrain}, right terrain {rightTerrain}, edge cars {edgeCars}, Midpoints {interpolatedCars}.");
        Console.WriteLine($"300 split-screen ticks matched across widths 791, {width} and 1917. Verified terrain on each side, edge cars, midpoints and resizing up to 4307 pixels.");
    }

    private static void CheckTallPanes()
    {
        const int height = 589;
        using var race = new RaceSession(1, true, 37) { SmoothMotion = true };
        int levelHeight = (int)TrackContent.Read(1).Attribute("h")! * 64;
        int[] moving = new int[2];
        for (int frame = 0; frame < 225; frame++)
        {
            RaceDraw[] previous = Enumerable.Range(0, 2).Select(seat =>
                Chassis(race.DrawLayers(seat, height: height).Commands, seat)).ToArray();
            int[] respawns = [race.Driver(0).RespawnCount, race.Driver(1).RespawnCount];
            race.Tick(2, (byte)(frame % 73 < 45 ? 2 : 1));
            uint checksum = race.Checksum();
            for (int seat = 0; seat < 2; seat++)
            {
                RaceDraw[] normal = race.DrawList(seat).ToArray();
                var tall = race.DrawLayers(seat, height: height);
                var current = Chassis(tall.Commands, seat);
                var middle = race.DrawLayers(seat, .5f, height: height);
                var halfway = Chassis(middle.Commands, seat);

                var car = race.Driver(seat);
                Require(current.Sprite is not null, "The tall pane lost its tracked car.");
                int center = (int)FixMath.Floor(car.getCenterY() * 32);
                int expectedScroll = Math.Clamp(center - height / 2, 0, levelHeight - height);
                Equal(current.Y, (float)FixMath.Floor(car.axle.GetPosition().y * 32) - expectedScroll);
                if (previous[seat].Sprite is not null && car.RespawnCount == respawns[seat])
                {
                    Equal(halfway.Y, (previous[seat].Y + current.Y) / 2);
                    if (current.Y != previous[seat].Y)
                        moving[seat]++;
                }

                RaceDraw sky = tall.Commands[0];
                Require(sky.Y <= 0 && sky.Y + sky.ScaleY * 400 >= height,
                    "The tall pane's sky does not cover its full height.");
                RaceDraw[] saved = middle.Commands.ToArray();
                race.DrawLayers(seat, .5f, width: 769, height: levelHeight + 13);
                Require(race.DrawList(seat).SequenceEqual(normal) &&
                    race.DrawLayers(seat, .5f, height: height).Commands.SequenceEqual(saved),
                    "Changing height affected another pane or reused stale draw commands.");
            }
            Require(checksum == race.Checksum(), "Tall view projection changed race simulation.");
        }
        Require(moving.All(count => count > 0), "The tall test did not see movement in both panes.");
        Console.WriteLine("Verified tall split cameras, vertical interpolation, full sky and height changes.");
    }

    private static RaceDraw Chassis(IReadOnlyList<RaceDraw> commands, int seat) =>
        commands.FirstOrDefault(x => x.Sprite == $"bike{seat}ChassisNumbers");

    private static void CheckTitleFrames()
    {
        using var resources = new ResourceManager();
        resources.Register(new BinaryResourceLoader());
        resources.MountAssetCatalog(AssetBank.PackageName, AssetBank.CatalogName);
        using var resource = resources.Get<BinaryResource>(new ResourceId(AssetBank.PackageName, "TitleOpening")).Load();
        var opening = JsonSerializer.Deserialize<TitleRaceFrame>(resource.Value.Bytes.Span)!;
        using var demo = new RaceSession(0, false, demo: true);
        var simulated = demo.CaptureTitleFrame();
        Require(opening.LevelWidth == simulated.LevelWidth && opening.TargetX == simulated.TargetX
            && opening.LevelHeight == simulated.LevelHeight && opening.TargetY == simulated.TargetY && opening.OriginalY == simulated.OriginalY
            && opening.SkylineY == simulated.SkylineY && opening.OriginalX == simulated.OriginalX
            && opening.ForegroundStart == simulated.ForegroundStart && opening.TrailsStart == simulated.TrailsStart
            && opening.TrailsCount == simulated.TrailsCount && opening.Original.SequenceEqual(simulated.Original)
            && opening.World.SequenceEqual(simulated.World), "The installed title frame differs from the opening world.");

        var buffer = new List<RaceDraw>();
        foreach (int width in new[] { 550, 712, 934, 4307 })
            CheckBackdrop(RaceSession.DrawTitleFrame(opening, width, buffer), width);
        var wide = RaceSession.DrawTitleFrame(opening, 934, buffer);
        Require(wide.Any(x => x.Sprite?.StartsWith("tile_", StringComparison.Ordinal) == true && x.X is > 550 and < 934),
            "The first wide title frame has no track beyond the old viewport.");
        Require(wide.Count < opening.World.Length, "Wide title renders submitted the whole level.");
        var tall = RaceSession.DrawTitleFrame(opening, 550, buffer, height: 945);
        Require(tall[0] is { Sprite: "backlayer", Y: 0 } && tall[0].ScaleY * 400 == 945,
            "The installed title frame did not fill a tall viewport.");
        Require(tall.Any(x => x.Sprite?.StartsWith("tile_", StringComparison.Ordinal) == true && x.Y is > 550 and < 945),
            "The installed title frame has no terrain below the original stage.");

        for (int i = 0; i < 170; i++)
            demo.Tick(0, 0);
        simulated = demo.CaptureTitleFrame();
        int scroll = Math.Clamp(simulated.TargetX + 275 - 934 / 2, 0, simulated.LevelWidth - 934);
        var right = Chassis(RaceSession.DrawTitleFrame(simulated, 934, buffer), 0);
        Require(right.Sprite is not null, "The projected demo lost its car.");
        var worldwide = Chassis(simulated.World, 0);
        Equal(right.X, worldwide.X - scroll);
        var portrait = Chassis(RaceSession.DrawTitleFrame(simulated, 550, buffer, height: 945), 0);
        int scrollY = Math.Clamp(simulated.TargetY + 200 - 945 / 2, 0, simulated.LevelHeight - 945);
        Equal(portrait.Y, worldwide.Y - scrollY);
        RaceSession.DrawTitleFrame(simulated, 934, buffer);
        RaceDraw[] still = buffer.ToArray();
        var full = RaceSession.DrawTitleFrame(simulated, 4307, buffer);
        CheckBackdrop(full, 4307);
        Require(full.Count > still.Length, "Resizing the demo failed to widen the same snapshot.");
        demo.Tick(0, 0);
        Require(RaceSession.DrawTitleFrame(simulated, 934, buffer).SequenceEqual(still)
            && demo.DrawList(0).SequenceEqual(demo.CaptureTitleFrame().Original),
            "A later simulation tick invalidated the retained demo frame.");
        Console.WriteLine("Verified installed title opening, 16:9 and 21:9 terrain, and resize of an immutable running demo frame.");
        CheckTitleMotion(demo, opening);
    }

    private static void CheckTitleMotion(RaceSession demo, TitleRaceFrame opening)
    {
        var buffer = new List<RaceDraw>();
        var frame = demo.CaptureTitleFrame();
        Require(ReferenceEquals(RaceSession.DrawTitleFrame(frame, 550, buffer, previous: opening, interpolation: 0), frame.Original),
            "The demo panned from the uninitialized opening camera.");
        demo.SmoothMotion = true;
        var menuFrames = new TitleRaceFrame?[5];
        var menuBuffer = new List<RaceDraw>();
        bool reused = false, shrank = false;
        int horizontal = 0, vertical = 0, trails = 0;
        for (int tick = 0; tick < 120; tick++)
        {
            var previous = frame;
            demo.Tick(0, 0);
            frame = demo.CaptureTitleFrame();
            int slot = tick % menuFrames.Length;
            var retired = menuFrames[slot];
            var menu = menuFrames[slot] = demo.CaptureTitleFrame(retired);
            reused |= ReferenceEquals(menu.World, retired?.World);
            shrank |= menu.OriginalCount < menu.Original.Length;
            Require(RaceSession.DrawTitleFrame(menu, 550, menuBuffer).SequenceEqual(frame.Original),
                "Reusing a larger menu buffer exposed commands from an earlier frame.");
            if (tick > 0)
            {
                var prior = menuFrames[(tick - 1) % menuFrames.Length];
                var shown = RaceSession.DrawTitleFrame(menu, 934, menuBuffer, previous: prior, interpolation: .5f);
                var fresh = RaceSession.DrawTitleFrame(frame, 934, buffer, previous: previous, interpolation: .5f);
                Require(shown.SequenceEqual(fresh), "Recycled menu frames changed the interpolated world.");
            }
            if (frame.OriginalX != previous.OriginalX) horizontal++;
            if (frame.OriginalY != previous.OriginalY) vertical++;
            foreach (var (width, height) in new[] { (550, 400), (934, 400), (550, 945) })
            foreach (float alpha in new[] { .25f, .75f })
            {
                var expected = demo.DrawLayers(0, alpha, width, height).Commands;
                var shown = RaceSession.DrawTitleFrame(frame, width, buffer, height, previous, alpha);
                CheckBackdrop(shown, width);
                var sky = shown.First(x => x.Sprite == "midlayer");
                var reference = expected.First(x => x.Sprite == "midlayer");
                Equal(MathF.IEEERemainder(sky.X - reference.X, 1781), 0);
                Equal(sky.Y, reference.Y);
                bool TrackOrCar(RaceDraw part) => part.Sprite.StartsWith("bike0", StringComparison.Ordinal) ||
                    (part.Sprite.StartsWith("tile_", StringComparison.Ordinal) &&
                     part.X >= 0 && part.X < width && part.Y >= 0 && part.Y < height);
                Require(shown.Where(TrackOrCar).SequenceEqual(expected.Where(TrackOrCar)),
                    $"Demo track or car differed from live rendering at tick {demo.Frame}, {width}x{height}, alpha {alpha}.");
                bool Trail(RaceDraw part) => part.IsLine && part.Rgb == 0x00ffff && part.Opacity > 0;
                if (expected.LastOrDefault(Trail) is { IsLine: true } head &&
                    head.EndX > 0 && head.EndX < width && head.EndY > 0 && head.EndY < height)
                {
                    var actual = shown.Last(Trail);
                    Equal(actual.EndX, head.EndX);
                    Equal(actual.EndY, head.EndY);
                    trails++;
                }
            }
            Require(ReferenceEquals(RaceSession.DrawTitleFrame(frame, 550, buffer, previous: previous), frame.Original),
                "Disabling demo smoothing changed the original commands.");
        }
        Require(horizontal > 0 && vertical > 0 && trails > 0, "Missing moving camera or trail coverage in the demo.");
        Require(reused && shrank, "The menu did not exercise retained buffers and changing command counts.");
        Console.WriteLine($"Verified title interpolation against live race rendering across both axes and {trails} trail heads.");
    }

    private static void CheckBackdrop(IReadOnlyList<RaceDraw> commands, int width)
    {
        float skyEnd = 0, cityEnd = 0;
        foreach (RaceDraw part in commands)
        {
            if (part.Sprite == "backlayer")
            {
                float start = part.ScaleX < 0 ? part.X - 550 : part.X;
                Require(start <= skyEnd, $"Sky background has a gap at {skyEnd}.");
                skyEnd = part.ScaleX < 0 ? part.X : part.X + 550;
            }
            else if (part.Sprite == "midlayer")
            {
                Require(part.X <= cityEnd + 0.001f, $"Skyline has a gap at {cityEnd}.");
                cityEnd = part.X + 1781;
            }
        }
        Require(skyEnd >= width && cityEnd >= width, $"Backdrops do not cover the pane at width {width}.");
    }

    private static void Equal(float a, float b) => Require(MathF.Abs(a - b) < .0001f, $"Expected {b}, got {a}.");
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
