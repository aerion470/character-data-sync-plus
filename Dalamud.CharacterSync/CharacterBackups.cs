using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Dalamud.CharacterSync
{
    /// <summary>
    /// Keeps boot snapshots in the original Unix-seconds/character/DAT layout.
    /// </summary>
    internal static class CharacterBackups
    {
        /// <summary>
        /// Publishes a complete backup before rotating older snapshots. Zero suspends backups.
        /// </summary>
        /// <param name="gameDirectory">The game user directory containing character folders.</param>
        /// <param name="backupDirectory">The plugin's backups directory.</param>
        /// <param name="keep">Number of complete snapshots to retain.</param>
        /// <param name="warn">Reports cleanup failures that do not invalidate the new snapshot.</param>
        internal static void Create(string gameDirectory, string backupDirectory, int keep, Action<string> warn)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(keep);
            if (keep == 0)
                return;

            if (!Directory.Exists(gameDirectory))
                throw new DirectoryNotFoundException("The FFXIV character data directory is unavailable.");

            var backups = Directory.CreateDirectory(backupDirectory);
            RejectLink(backups);

            // Two clients may boot together. Keep publication and retention under the same lock.
            using var backupLock = File.Open(Path.Combine(backups.FullName, ".backup.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var staging = Directory.CreateDirectory(Path.Combine(backups.FullName, $".pending-{Guid.NewGuid():N}"));
            string published;
            try
            {
                CopyCharacters(new DirectoryInfo(gameDirectory), staging);
                long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                do
                {
                    published = Path.Combine(backups.FullName, timestamp.ToString(CultureInfo.InvariantCulture));
                    ++timestamp;
                }
                while (Path.Exists(published));

                Directory.Move(staging.FullName, published);
            }
            catch
            {
                try
                {
                    staging.Delete(true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    warn($"Could not clean up incomplete backup {staging.Name}: {ex.Message}");
                }

                throw;
            }

            try
            {
                // Keep this snapshot even if the clock moved backward.
                var prior = backups.EnumerateDirectories()
                    .Where(dir => dir.FullName != published && IsTimestamp(dir.Name))
                    .OrderByDescending(dir => long.Parse(dir.Name, CultureInfo.InvariantCulture));
                int remaining = keep - 1;
                foreach (var dir in prior)
                {
                    if (!IsSnapshot(dir))
                        continue;

                    if (remaining > 0)
                        --remaining;
                    else
                        dir.Delete(true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warn($"Backup completed. Could not finish rotating older backups: {ex.Message}");
            }
        }

        private static void CopyCharacters(DirectoryInfo game, DirectoryInfo staging)
        {
            bool copiedData = false;
            foreach (var character in game.EnumerateDirectories().Where(dir => CharacterDirectory.TryGetContentId(dir.Name, out _)))
            {
                RejectLink(character);
                var destination = staging.CreateSubdirectory(character.Name);
                foreach (var file in character.EnumerateFiles().Where(file => IsDat(file)))
                {
                    RejectLink(file);
                    using var input = file.OpenRead();
                    using var output = File.Open(Path.Combine(destination.FullName, file.Name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    input.CopyTo(output);
                    copiedData |= output.Length > 0;
                }
            }

            if (!copiedData)
                throw new IOException("No non-empty character DAT files were available to back up.");
        }

        private static bool IsSnapshot(DirectoryInfo directory)
        {
            if (IsLink(directory))
                return false;

            // Old backups have no manifest. Leave ambiguous or user-annotated directories alone.
            bool hasData = false;
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                if (entry is not DirectoryInfo character || !CharacterDirectory.TryGetContentId(character.Name, out _) || IsLink(character))
                    return false;

                foreach (var file in character.EnumerateFileSystemInfos())
                {
                    if (file is not FileInfo || !IsDat(file) || IsLink(file))
                        return false;

                    hasData = true;
                }
            }

            return hasData;
        }

        private static bool IsTimestamp(string name)
        {
            return long.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) &&
                   seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds() &&
                   name == seconds.ToString(CultureInfo.InvariantCulture);
        }

        private static bool IsDat(FileSystemInfo file) =>
            string.Equals(file.Extension, ".dat", StringComparison.OrdinalIgnoreCase);

        private static bool IsLink(FileSystemInfo entry) => (entry.Attributes & FileAttributes.ReparsePoint) != 0;

        private static void RejectLink(FileSystemInfo entry)
        {
            if (IsLink(entry))
                throw new IOException($"Cannot back up a linked file or folder: {entry.FullName}");
        }
    }
}
