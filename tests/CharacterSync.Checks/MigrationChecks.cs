using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

using Dalamud.CharacterSync.Config;

internal static class MigrationChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("charsync-migration-");
        try
        {
            var fork = new FileInfo(Path.Combine(root.FullName, "CharacterDataSyncPlus.json"));
            var legacy = Path.Combine(root.FullName, "Dalamud.CharacterSync.json");
            var oldBackup = Path.Combine(CharacterSyncConfigStore.LegacyBackupDirectory(fork), "123", "FFXIV_CHR0000000000000001", "HOTBAR.DAT");
            Directory.CreateDirectory(Path.GetDirectoryName(oldBackup)!);
            File.WriteAllText(oldBackup, "existing backup");
            var defaults = CharacterSyncConfigStore.Load(fork);
            Check.That(defaults.Cid == 0 && !File.Exists(fork.FullName), "fresh installation leaves unconfigured files untouched");

            const string existing = """
                {
                    "$type": "Dalamud.CharacterSync.Config.CharacterSyncConfig, Dalamud.CharacterSync",
                    "Cid": 18446744073709551615,
                    "SetName": "Your main on Coeurl",
                    "Version": 0,
                    "BackupCount": 11,
                    "IsEnabled": false,
                    "SyncHotbars": false,
                    "SyncMacro": true,
                    "SyncKeybind": false,
                    "SyncLogfilter": true,
                    "SyncCharSettings": false,
                    "SyncKeyboardSettings": true,
                    "SyncGamepadSettings": false,
                    "SyncCardSets": true,
                    "AdditionalField": { "example": true }
                }
                """;
            File.WriteAllText(legacy, existing);
            var clients = new CharacterSyncConfig[8];
            Parallel.For(0, clients.Length, i => clients[i] = CharacterSyncConfigStore.Load(fork));
            Check.That(clients.All(c => c.Cid == ulong.MaxValue), "concurrent first imports preserve the full-width content ID");
            var settings = clients[0];
            Check.That(settings.SetName == "Your main on Coeurl" && settings.Version == 0 && settings.BackupCount == 11 && !settings.IsEnabled,
                "selected character, enabled state and backup preference imported");
            Check.That(!settings.SyncHotbars && settings.SyncMacro && !settings.SyncKeybind && settings.SyncLogfilter
                && !settings.SyncCharSettings && settings.SyncKeyboardSettings && !settings.SyncGamepadSettings && settings.SyncCardSets,
                "all eight synchronization choices imported");
            var saved = File.ReadAllText(fork.FullName);
            using (var imported = JsonDocument.Parse(saved))
            {
                var fields = imported.RootElement;
                Check.That(fields.EnumerateObject().First().Name == "$type" && fields.GetProperty("$type").GetString() ==
                    "Dalamud.CharacterSync.Config.CharacterSyncConfig, CharacterDataSyncPlus", "migrated file names the fork assembly");
                Check.That(fields.GetProperty("AdditionalField").GetProperty("example").GetBoolean(), "import preserves additional JSON fields");
            }

            Check.That(File.ReadAllText(legacy) == existing && File.ReadAllText(oldBackup) == "existing backup",
                "official settings and backup were preserved");
            Check.That(!root.EnumerateFiles("*.tmp").Any(), "no migration staging files left");
            File.WriteAllText(legacy, "broken official file");
            Check.That(CharacterSyncConfigStore.Load(fork).Cid == ulong.MaxValue && File.ReadAllText(fork.FullName) == saved,
                "existing fork settings take precedence over later legacy edits");

            File.WriteAllText(fork.FullName, "null");
            File.WriteAllText(legacy, existing);
            ExpectInvalid(() => CharacterSyncConfigStore.Load(fork));
            Check.That(File.ReadAllText(fork.FullName) == "null", "malformed fork file cannot be replaced by legacy defaults");
            File.Delete(fork.FullName);
            const string invalid = """{ "Cid": "invalid character ID" }""";
            File.WriteAllText(legacy, invalid);
            ExpectInvalid(() => CharacterSyncConfigStore.Load(fork));
            Check.That(!File.Exists(fork.FullName) && File.ReadAllText(legacy) == invalid, "malformed import leaves both configurations untouched");
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static void ExpectInvalid(Action load)
    {
        try
        {
            load();
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return;
        }

        throw new InvalidOperationException("Expected malformed configuration to fail.");
    }
}
