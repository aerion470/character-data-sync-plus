using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

using Dalamud.CharacterSync;

internal static class BackupChecks
{
    private const string Main = "FFXIV_CHR1234567890ABCDEF";
    private const string Alt = "FFXIV_CHR0000000000000010";

    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("charsync-backup-checks-");
        try
        {
            var game = root.CreateSubdirectory("game");
            var backups = root.CreateSubdirectory("backups");
            var main = game.CreateSubdirectory(Main);
            var alt = game.CreateSubdirectory(Alt);
            File.WriteAllText(Path.Combine(main.FullName, "HOTBAR.DAT"), "main hotbars");
            File.WriteAllText(Path.Combine(alt.FullName, "addon.dat"), "alt HUD");
            File.WriteAllText(Path.Combine(main.FullName, "chat.log"), "ignore");
            game.CreateSubdirectory("FFXIV_CHRnotes");
            var warnings = new List<string>();

            void Backup(int count) => CharacterBackups.Create(game.FullName, backups.FullName, count, warnings.Add);

            foreach (var name in new[] { "100", "200", "300", "500" })
            {
                var legacyCharacter = backups.CreateSubdirectory(Path.Combine(name, Main));
                File.WriteAllText(Path.Combine(legacyCharacter.FullName, "HOTBAR.DAT"), "legacy " + name);
            }

            var unrelated = backups.CreateSubdirectory("notes");
            var ambiguous = backups.CreateSubdirectory("250");
            var interrupted = backups.CreateSubdirectory(".pending-ours");
            File.WriteAllText(Path.Combine(ambiguous.FullName, "keep.txt"), "user data");

            Backup(0);
            Check.That(backups.EnumerateDirectories().Count() == 7, "zero retention leaves old backups untouched");
            bool negativeRejected = false;
            try
            {
                Backup(-1);
            }
            catch (ArgumentOutOfRangeException)
            {
                negativeRejected = true;
            }

            Check.That(negativeRejected && backups.EnumerateDirectories().Count() == 7, "negative retention preserves the prior snapshots");

            Backup(2);
            var retained = backups.GetDirectories().Where(d => Directory.Exists(Path.Combine(d.FullName, Main))).ToArray();
            Check.That(retained.Length == 2, "retention trims all excess complete snapshots");
            Check.That(File.ReadAllText(Path.Combine(backups.FullName, "500", Main, "HOTBAR.DAT")) == "legacy 500", "retention keeps newest legacy snapshot");
            var newest = retained.Single(d => d.Name != "500");
            Check.That(File.ReadAllText(Path.Combine(newest.FullName, Main, "HOTBAR.DAT")) == "main hotbars", "main DAT backed up");
            Check.That(File.ReadAllText(Path.Combine(newest.FullName, Alt, "addon.dat")) == "alt HUD", "alt DAT backed up including lowercase extension");
            Check.That(!File.Exists(Path.Combine(newest.FullName, Main, "chat.log")) && !Directory.Exists(Path.Combine(newest.FullName, "FFXIV_CHRnotes")), "limited to character DAT files");
            Check.That(Directory.Exists(unrelated.FullName) && Directory.Exists(interrupted.FullName) &&
                       File.Exists(Path.Combine(ambiguous.FullName, "keep.txt")), "retention preserves unrelated and partial folders");

            var before = backups.GetDirectories().Select(d => d.Name).Order().ToArray();
            using (var busy = File.Open(Path.Combine(alt.FullName, "addon.dat"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                ExpectIoFailure(() => Backup(1), "in-use source causes backup failure");
            }

            Check.That(before.SequenceEqual(backups.GetDirectories().Select(d => d.Name).Order()), "failed copy cleans staging and preserves all prior snapshots");
            using (var busy = File.Open(Path.Combine(backups.FullName, ".backup.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                ExpectIoFailure(() => Backup(1), "simultaneous boot cannot rotate another client's backups");
            }

            var empty = root.CreateSubdirectory("empty");
            var emptyCharacter = empty.CreateSubdirectory(Main);
            File.WriteAllText(Path.Combine(emptyCharacter.FullName, "HOTBAR.DAT"), string.Empty);
            ExpectIoFailure(() => CharacterBackups.Create(empty.FullName, backups.FullName, 1, warnings.Add), "empty source cannot replace a backup");
            ExpectIoFailure(() => CharacterBackups.Create(Path.Combine(root.FullName, "absent"), backups.FullName, 1, warnings.Add), "missing source cannot replace a backup");
            Check.That(before.SequenceEqual(backups.GetDirectories().Select(d => d.Name).Order()), "failed source validation preserves backups");

            // Occupy all candidate names for the next minute. A new backup must skip them.
            var collisionRoot = root.CreateSubdirectory("collision");
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            for (int i = 0; i <= 60; i++)
            {
                var collision = collisionRoot.CreateSubdirectory((now + i).ToString(CultureInfo.InvariantCulture));
                File.WriteAllText(Path.Combine(collision.FullName, "keep.txt"), "manual backup");
            }

            CharacterBackups.Create(game.FullName, collisionRoot.FullName, 1, warnings.Add);
            var afterCollision = collisionRoot.GetDirectories();
            Check.That(afterCollision.Length == 62 && afterCollision.Count(d => File.Exists(Path.Combine(d.FullName, "keep.txt"))) == 61,
                "colliding timestamps never merge or overwrite");
            var committed = afterCollision.Single(d => File.Exists(Path.Combine(d.FullName, Alt, "addon.dat")));
            Check.That(long.Parse(committed.Name, CultureInfo.InvariantCulture) > now + 60, "backup published to a fresh numeric name");
            Check.That(warnings.Count == 0, string.Join(Environment.NewLine, warnings));

            var rotation = root.CreateSubdirectory("rotation");
            var protectedDirectory = rotation.CreateSubdirectory(Path.Combine("100", Main));
            var protectedDat = Path.Combine(protectedDirectory.FullName, "HOTBAR.DAT");
            File.WriteAllText(protectedDat, "older backup");
            try
            {
                if (OperatingSystem.IsWindows())
                    File.SetAttributes(protectedDat, FileAttributes.ReadOnly);
                else
                {
                    File.SetUnixFileMode(protectedDirectory.FullName, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                    // A privileged Unix process can bypass filesystem write permissions.
                    var probe = Path.Combine(protectedDirectory.FullName, "probe");
                    try
                    {
                        File.WriteAllText(probe, string.Empty);
                        File.Delete(probe);
                        Console.WriteLine("Skipped the permission-denied retention check (filesystem permits writes).");
                        return;
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }

                CharacterBackups.Create(game.FullName, rotation.FullName, 1, warnings.Add);
                Check.That(warnings.Count == 1 && File.ReadAllText(protectedDat) == "older backup", "retention failures report a warning and preserve the busy snapshot");
                var latest = rotation.GetDirectories().Single(d => d.Name != "100");
                Check.That(File.ReadAllText(Path.Combine(latest.FullName, Alt, "addon.dat")) == "alt HUD", "rotation errors do not invalidate the published backup");
            }
            finally
            {
                if (OperatingSystem.IsWindows())
                    File.SetAttributes(protectedDat, FileAttributes.Normal);
                else
                    File.SetUnixFileMode(protectedDirectory.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static void ExpectIoFailure(Action action, string message)
    {
        try
        {
            action();
        }
        catch (IOException)
        {
            return;
        }

        throw new InvalidOperationException(message);
    }
}
