namespace Games.MassiveServer.Services;

/// <summary>Vote state sent to clients so a bots-allowed table can switch to a coin-backed table.</summary>
public sealed class PokerRankedVoteSnapshot
{
    /// <summary>True while the table still allows bots, i.e. the vote is meaningful.</summary>
    public bool Available { get; init; }

    public int Votes { get; init; }

    public int Needed { get; init; }

    public bool LocalVoted { get; init; }

    public bool LocalCanVote { get; init; }

    /// <summary>All seated players voted; the table switches as soon as the current hand ends.</summary>
    public bool Pending { get; init; }

    /// <summary>Why voting is not possible right now (empty when it is).</summary>
    public string BlockedReason { get; init; } = string.Empty;

    public string[] VoterPlayerIds { get; init; } = [];
}

/// <summary>
/// Unanimous "no bots allowed" vote shared by every table engine. Once every seated human voted (and no bot is
/// seated) the switch is requested; the game server then loads each member's persistent coin balance and the
/// engine applies it between hands, after which the table stops allowing bots and settles real coins.
/// </summary>
internal sealed class RankedTableSwitch
{
    public const int MinimumVoters = 2;

    private readonly HashSet<Guid> _votes = [];
    private IReadOnlyDictionary<Guid, long>? _balances;

    /// <summary>Every seated player voted; waiting for balances and/or the end of the current hand.</summary>
    public bool Requested { get; private set; }

    /// <summary>Requested but the persistent balances were not loaded yet.</summary>
    public bool AwaitingBalances => Requested && _balances is null;

    public string? ToggleVote(Guid userId, bool allowBots, IReadOnlyCollection<Guid> seatedHumans, bool botsSeated)
    {
        if (!allowBots)
        {
            return "Esta mesa já vale moedas.";
        }

        if (Requested)
        {
            return "Todos votaram. A mesa passa a valer moedas ao fim desta mão.";
        }

        if (!seatedHumans.Contains(userId))
        {
            return "Sente-se à mesa para votar.";
        }

        if (botsSeated)
        {
            return "Remova os bots da mesa para votar.";
        }

        if (!_votes.Remove(userId))
        {
            _votes.Add(userId);
        }

        Evaluate(seatedHumans, botsSeated);
        return null;
    }

    /// <summary>Drops votes of players that left their seat and cancels everything when a bot sits.</summary>
    public bool Sync(IReadOnlyCollection<Guid> seatedHumans, bool botsSeated)
    {
        if (Requested)
        {
            return false;
        }

        var before = _votes.Count;
        if (botsSeated)
        {
            _votes.Clear();
        }
        else
        {
            _votes.RemoveWhere(id => !seatedHumans.Contains(id));
        }

        Evaluate(seatedHumans, botsSeated);
        return before != _votes.Count || Requested;
    }

    /// <summary>Called by the game server with the loaded balances, or null when they could not be loaded.</summary>
    public void ProvideBalances(IReadOnlyDictionary<Guid, long>? balances)
    {
        if (!Requested)
        {
            return;
        }

        if (balances is null)
        {
            Reset();
            return;
        }

        _balances = balances;
    }

    /// <summary>Loaded balances, available once requested and delivered.</summary>
    public IReadOnlyDictionary<Guid, long>? Balances => Requested ? _balances : null;

    /// <summary>Forgets stale balances (a member joined meanwhile) so the server loads them again.</summary>
    public void DiscardBalances() => _balances = null;

    /// <summary>The table switched; clears the vote.</summary>
    public void Complete() => Reset();

    public PokerRankedVoteSnapshot CreateSnapshot(
        Guid viewerUserId,
        bool allowBots,
        IReadOnlyCollection<Guid> seatedHumans,
        bool botsSeated)
    {
        if (!allowBots)
        {
            return new PokerRankedVoteSnapshot { Available = false };
        }

        var seated = seatedHumans.Contains(viewerUserId);
        var blocked = Requested
            ? string.Empty
            : botsSeated
                ? "Remova os bots da mesa para votar."
                : seatedHumans.Count < MinimumVoters
                    ? "Precisa de pelo menos 2 jogadores sentados."
                    : !seated
                        ? "Sente-se à mesa para votar."
                        : string.Empty;
        return new PokerRankedVoteSnapshot
        {
            Available = true,
            Votes = Requested ? seatedHumans.Count : seatedHumans.Count(_votes.Contains),
            Needed = seatedHumans.Count,
            LocalVoted = Requested ? seated : _votes.Contains(viewerUserId),
            LocalCanVote = !Requested && seated && !botsSeated,
            Pending = Requested,
            BlockedReason = blocked,
            VoterPlayerIds = _votes.Where(seatedHumans.Contains).Select(id => id.ToString("D")).ToArray()
        };
    }

    private void Evaluate(IReadOnlyCollection<Guid> seatedHumans, bool botsSeated)
    {
        if (!botsSeated
            && seatedHumans.Count >= MinimumVoters
            && seatedHumans.All(_votes.Contains))
        {
            Requested = true;
        }
    }

    private void Reset()
    {
        _votes.Clear();
        _balances = null;
        Requested = false;
    }
}
