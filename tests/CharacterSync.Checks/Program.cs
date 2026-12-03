using System;

internal static class Program
{
    private static void Main()
    {
        RoutingChecks.Run();
        BackupChecks.Run();
        MigrationChecks.Run();
        Console.WriteLine($"Passed {Check.Count} assertions across routing, backups, and configuration migration.");
    }
}

internal static class Check
{
    internal static int Count { get; private set; }

    internal static void That(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);

        Count++;
    }
}
