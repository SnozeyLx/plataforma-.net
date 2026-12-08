using Games.MassiveServer.Services;

namespace Games.MassiveServer.Tests;

internal static class TableTestSupport
{
    /// <summary>Seconds of the start countdown an idle table runs before the first deal.</summary>
    public const float StartCountdownSeconds = 5f;

    /// <summary>Runs an idle table's start countdown out: the first tick arms it, the second ends it (shuffle begins).</summary>
    public static void StartIdleTable(this ITableGameEngine engine)
    {
        engine.Tick(0.01f);
        engine.Tick(StartCountdownSeconds + 0.01f);
    }
}
