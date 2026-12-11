using System;
using Dalamud.CharacterSync.Config;

internal static class Program
{
    private static void Main()
    {
        var source = new CharacterSyncConfig { Cid = 11, SetName = "Original", BackupCount = 4 };
        var saved = source.Copy();
        Check.That(source.Matches(saved) && source.CountSelected() == 8, "copy starts clean");
        foreach (var field in typeof(CharacterSyncConfig).GetFields())
        {
            var draft = saved.Copy();
            if (field.FieldType == typeof(bool)) field.SetValue(draft, false);
            else if (field.FieldType == typeof(ulong)) field.SetValue(draft, 18UL);
            else if (field.FieldType == typeof(string)) field.SetValue(draft, "Second");
            else if (field.FieldType == typeof(int)) field.SetValue(draft, 0);
            Check.That(!draft.Matches(saved), $"detect {field.Name} edit");
            Check.That(source.Matches(saved), "editing the draft cannot change the saved or active settings");
            Check.That(draft.CountSelected() == (field.Name.StartsWith("Sync") ? 7 : 8), "optional count");
            draft = saved.Copy();
            Check.That(draft.Matches(saved), "discard returns to the last save");
        }

        saved.SyncHotbars = false;
        var swapped = saved.Copy();
        swapped.SyncHotbars = true;
        swapped.SyncMacro = false;
        Check.That(!saved.Matches(swapped) && swapped.CountSelected() == saved.CountSelected(), "same count can have different selections");
        Check.That(!saved.Matches(source) && source.SyncHotbars, "saving cannot change boot configuration");

        RoutingChecks.Run();
        BackupChecks.Run();
        MigrationChecks.Run();
        Console.WriteLine($"Passed {Check.Count} assertions across routing, backups, configuration migration and draft edits.");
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
