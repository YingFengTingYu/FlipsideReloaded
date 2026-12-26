using System.Diagnostics;
using System.Globalization;
using System.Text;
using Flipside.Client.Presentation;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    private readonly List<(string Name, int Points)> board = [];
    private string scoreName = "";
    private int scorePage;
    private bool boardLoaded;
    private bool scoreSaveFailed;

    private ScreenItemOverride? ScoreItem(string key)
    {
        if (key == "score-save-status")
            return new ScreenItemOverride(Label: onlineStrings["scores.save-failed"], Visible: scoreSaveFailed);

        string? label = key switch
        {
            "totalScore" or "entry-_score_text" => totalScore.ToString(),
            "levelScore" => levelScore.ToString(),
            "player1Score" => (connection is null ? playerOneWins : onlineScore.PlayerOneWins).ToString(),
            "player2Score" => (connection is null ? playerTwoWins : onlineScore.PlayerTwoWins).ToString(),
            "entry-_name_text" => scoreName,
            _ => null,
        };
        if (label is not null)
            return new ScreenItemOverride(Label: label);
        if (!key.StartsWith("board-", StringComparison.Ordinal))
            return null;
        string[] parts = key.Split('-');
        int index = scorePage * 10 + int.Parse(parts[2]);
        return new ScreenItemOverride(
            Label: index >= board.Count
                ? ""
                : parts[1] switch
                {
                    "rank" => (index + 1).ToString(),
                    "points" => board[index].Points.ToString(),
                    _ => board[index].Name,
                }
        );
    }

    private static List<(string Name, int Points)>? DecodeBoard(ReadOnlyMemory<byte> bytes)
    {
        var rows = new List<(string Name, int Points)>();
        foreach (string line in Encoding.UTF8.GetString(bytes.Span).Split('\n'))
        {
            var parts = line.Split('\t');
            if (parts.Length == 2 && parts[0].Length is > 0 and <= 12
                && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int points))
                rows.Add((parts[0], points));
        }
        // Keep readable rows from older hand-edited boards.
        return rows.Count > 0 || bytes.IsEmpty ? rows : null;
    }

    private bool LoadBoard()
    {
        if (boardLoaded)
            return true;
        if (Storage?.UserData is not { } storage)
            return false;

        try
        {
            if (storage.OpenSave("scores.txt", DecodeBoard).Read(out var source) is { } rows)
                board.AddRange(rows);
            ReportSaveSource("save.board", source);
            boardLoaded = true;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
        {
            Trace.TraceWarning("Could not read Flipside scores. " + error.Message);
            ReportSave("save.board", "save.read-error");
            return false;
        }
    }

    private bool TrySaveLocalScore()
    {
        if (Storage?.UserData is not { } storage || !LoadBoard())
        {
            scoreSaveFailed = true;
            return false;
        }

        var savedBoard = board.Append((Name: scoreName, Points: totalScore))
            .OrderByDescending(row => row.Points).Take(100).ToArray();
        var text = string.Join('\n', savedBoard.Select(row => FormattableString.Invariant($"{row.Name}\t{row.Points}")));
        try
        {
            storage.OpenSave("scores.txt", DecodeBoard).Write(Encoding.UTF8.GetBytes(text));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or InvalidDataException)
        {
            Trace.TraceWarning("Could not save Flipside scores. " + error.Message);
            scoreSaveFailed = true;
            return false;
        }

        board.Clear();
        board.AddRange(savedBoard);
        scoreSaveFailed = false;
        scorePage = 0;
        return true;
    }
}
