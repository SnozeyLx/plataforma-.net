namespace Games.MassiveServer.Services;

/// <summary>
/// Per-round stake of a table (coins each player puts in the pot every round) and the unanimous vote that changes
/// it: any seated player proposes a value, it applies between rounds once every seated human agreed.
/// </summary>
internal sealed class RoundStakeVote(long[] options, long defaultStake, long initialStake)
{
    private readonly HashSet<Guid> _voters = [];

    public long[] Options { get; } = options;

    public long Stake { get; private set; } = Array.IndexOf(options, initialStake) >= 0 ? initialStake : defaultStake;

    public long Proposed { get; private set; }

    public bool IsValid(long stake) => Array.IndexOf(Options, stake) >= 0;

    /// <summary>Registers (or withdraws, with <paramref name="proposed"/> ≤ 0) a vote. Returns an error, or null with the announcement to show.</summary>
    public string? Vote(Guid userId, string displayName, long proposed, out string? announcement)
    {
        announcement = null;
        if (proposed <= 0)
        {
            if (!_voters.Remove(userId))
            {
                return string.Empty;
            }

            if (_voters.Count == 0)
            {
                Proposed = 0;
            }

            return null;
        }

        if (!IsValid(proposed))
        {
            return "Valor de rodada inválido.";
        }

        if (proposed == Stake && Proposed == 0)
        {
            return "A rodada já vale " + Stake + ".";
        }

        if (proposed != Proposed)
        {
            Proposed = proposed;
            _voters.Clear();
            announcement = displayName + " propôs a rodada valendo " + proposed + ". Todos precisam concordar.";
        }

        _voters.Add(userId);
        return null;
    }

    public void Withdraw(Guid userId) => _voters.Remove(userId);

    /// <summary>
    /// Drops votes of players who left; when every seated player agreed and the table is between rounds, the new
    /// stake takes effect (<paramref name="announcement"/> says so). Returns whether anything changed.
    /// </summary>
    public bool Sync(Guid[] seatedHumans, bool betweenRounds, out string? announcement)
    {
        announcement = null;
        if (Proposed <= 0)
        {
            return false;
        }

        var removed = _voters.RemoveWhere(id => Array.IndexOf(seatedHumans, id) < 0) > 0;
        if (_voters.Count == 0)
        {
            Proposed = 0;
            return true;
        }

        if (seatedHumans.Length == 0 || seatedHumans.Any(id => !_voters.Contains(id)) || !betweenRounds)
        {
            return removed;
        }

        Stake = Proposed;
        Proposed = 0;
        _voters.Clear();
        announcement = "Todos concordaram: a rodada agora vale " + Stake + ".";
        return true;
    }

    public PokerStakeVoteSnapshot CreateSnapshot(Guid userId, bool seated, int needed) => new()
    {
        Available = seated,
        ProposedStake = Proposed,
        Votes = _voters.Count,
        Needed = needed,
        LocalVoted = _voters.Contains(userId),
        VoterPlayerIds = _voters.Select(id => id.ToString("D")).ToArray()
    };
}
