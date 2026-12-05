using Flipside.Game;
using Flipside.Game.Racing;

internal static class AiChecks
{
    public static void Run()
    {
        // These contrasting cues occur on neighboring parts of the two courses.
        CheckCollision(11, "n", "l");
        CheckCollision(12, "l", "jl");
        Console.WriteLine("Solo wheel contacts share cues with the original Flash timestamp and tie-break rules.");
    }

    private static void CheckCollision(int track, string opponentCue, string otherCue)
    {
        using var race = new RaceSession(track, false, 37);
        Car opponent = race.Driver(1);
        foreach (int seat in new[] { 0, 2 })
        {
            Car other = race.Driver(seat);
            var contact = new b2ContactPoint
            {
                shape1 = other.rightWheel.GetShapeList(),
                shape2 = opponent.leftWheel.GetShapeList(),
            };
            foreach ((int firstFrame, int secondFrame, string cue) in
                new[] { (150, 151, opponentCue), (151, 150, otherCue), (151, 151, otherCue) })
            {
                other.aiInstruction = otherCue;
                other.aiInstructionFrame = firstFrame;
                opponent.aiInstruction = opponentCue;
                opponent.aiInstructionFrame = secondFrame;

                new ContactListener().Add(contact);

                if (opponent.leftContactBody != other.rightWheel || !opponent.leftGrounded)
                    throw new InvalidOperationException($"Track {track} did not process the wheel collision.");
                if (opponent.aiInstruction != cue || other.aiInstruction != cue
                    || opponent.aiInstructionFrame != 151 || other.aiInstructionFrame != 151)
                    throw new InvalidOperationException(
                        $"Track {track}: cars {seat + 1} and 2 did not share '{cue}' from frames {firstFrame}/{secondFrame}.");
            }
        }
    }
}
