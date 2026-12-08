namespace Games.MassiveServer.Services;

/// <summary>
/// Start of a game at an idle table: once enough players are seated, a short countdown runs before the first deal,
/// so the others get a chance to sit down too. Anyone joining or leaving restarts it (or cancels it when the table
/// stops being playable). Rounds that follow a finished one start straight away; latecomers then wait in line.
/// </summary>
internal sealed class TableStartCountdown(float seconds = TableStartCountdown.DefaultSeconds)
{
    public const float DefaultSeconds = 5f;

    private float _remaining = -1f;
    private long _roster = -1;
    private long _seenRoster = -1;
    private int _shownSecond = -1;

    public bool Running => _remaining >= 0f;

    /// <summary>Seconds left for the snapshot (0 when not counting).</summary>
    public float Remaining => Running ? _remaining : 0f;

    /// <summary>
    /// One call per tick while the table waits for players: runs the countdown, keeps the dealer line in step
    /// ("começa em Ns" / why it can't start yet) and calls <paramref name="start"/> when it ends.
    /// Returns true when the snapshot changed.
    /// </summary>
    public bool Advance(bool playable, long roster, float deltaSeconds, string waitingMessage, ref string dealerMessage, Action start)
    {
        var rosterChanged = roster != _seenRoster;
        _seenRoster = roster;
        if (Tick(playable, roster, deltaSeconds))
        {
            _shownSecond = -1;
            start();
            return true;
        }

        if (Running)
        {
            var second = (int)Math.Ceiling(_remaining);
            if (second == _shownSecond && !rosterChanged)
            {
                return false;
            }

            _shownSecond = second;
            dealerMessage = Message(_remaining);
            return true;
        }

        _shownSecond = -1;
        if (rosterChanged && !string.IsNullOrEmpty(waitingMessage))
        {
            dealerMessage = waitingMessage;
        }

        return rosterChanged;
    }

    /// <summary>
    /// Advances the countdown while the table waits for players. <paramref name="roster"/> identifies who is seated
    /// (e.g. <see cref="RosterOf"/>); a change restarts it. Returns true once, when the game should start.
    /// </summary>
    public bool Tick(bool playable, long roster, float deltaSeconds)
    {
        if (!playable)
        {
            Cancel();
            return false;
        }

        if (!Running || roster != _roster)
        {
            _remaining = seconds;
            _roster = roster;
            return false;
        }

        _remaining -= deltaSeconds;
        if (_remaining > 0f)
        {
            return false;
        }

        Cancel();
        return true;
    }

    public void Cancel()
    {
        _remaining = -1f;
        _roster = -1;
    }

    /// <summary>Bit per occupied seat: joining or leaving changes it.</summary>
    public static long RosterOf(IEnumerable<bool> occupiedSeats)
    {
        long roster = 0;
        var index = 0;
        foreach (var occupied in occupiedSeats)
        {
            if (occupied)
            {
                roster |= 1L << index;
            }

            index++;
        }

        return roster;
    }

    public static string Message(float remaining) =>
        "A partida começa em " + Math.Max(1, (int)Math.Ceiling(remaining)) + "s · quem quiser jogar, sente-se!";
}
