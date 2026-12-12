using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;

using Dalamud.CharacterSync.Config;

namespace Dalamud.CharacterSync
{
    /// <summary>Character data paths selected once at game boot.</summary>
    internal sealed class RoutingSnapshot
    {
        // Reuse only the path wrappers. Every routed open still refreshes both
        // metadata records, including reparse flags and file length. Never share
        // a mutable FileSystemInfo between game threads.
        [ThreadStatic]
        private static DirectoryInfo? checkedDirectory;

        [ThreadStatic]
        private static Dictionary<string, FileInfo>? checkedFiles;

        private readonly string userDirectory;
        private readonly string sourceDirectory;
        private readonly ulong sourceId;
        private readonly ConcurrentDictionary<string, string> sourceFiles;

        private readonly List<string> dropped = new();
        private volatile string? fallbackStatus;

        /// <summary>Gets the live fallback notice without polling the file system from the UI.</summary>
        internal string? FallbackStatus => this.fallbackStatus;

        private RoutingSnapshot(string userDirectory, string sourceDirectory, ulong sourceId, ConcurrentDictionary<string, string> sourceFiles)
        {
            this.userDirectory = userDirectory;
            this.sourceDirectory = sourceDirectory;
            this.sourceId = sourceId;
            this.sourceFiles = sourceFiles;
        }

        /// <summary>Captures the configured character and its usable settings files for this boot.</summary>
        /// <param name="userPath">FFXIV user directory containing the character folders.</param>
        /// <param name="config">Saved settings at startup.</param>
        /// <param name="snapshot">The file routing rules when activation succeeds.</param>
        /// <param name="reason">Startup details for the configuration window.</param>
        /// <returns>Whether any selected files can be shared.</returns>
        internal static bool TryCreate(
            string? userPath,
            CharacterSyncConfig config,
            [NotNullWhen(true)] out RoutingSnapshot? snapshot,
            out string reason)
        {
            snapshot = null;
            if (!config.IsEnabled)
            {
                reason = "Syncing is disabled in the saved settings.";
                return false;
            }

            var sourceId = config.Cid;
            if (sourceId == 0)
            {
                reason = "Select a source character and restart the game.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(userPath) || userPath.Contains('\0') || !Path.IsPathFullyQualified(NormalizeSeparators(userPath)))
            {
                reason = "The game character settings folder is unavailable.";
                return false;
            }

            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(NormalizeSeparators(userPath)));
            var source = Path.Combine(root, $"FFXIV_CHR{sourceId:X16}");
            if (!IsRealDirectory(new DirectoryInfo(source)))
            {
                reason = $"The selected source character folder is missing, inaccessible or linked: {source}";
                return false;
            }

            var files = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var unavailable = new List<string>();
            Select("ADDON.DAT", true);
            Select("HOTBAR.DAT", config.SyncHotbars);
            Select("MACRO.DAT", config.SyncMacro);
            Select("KEYBIND.DAT", config.SyncKeybind);
            Select("LOGFLTR.DAT", config.SyncLogfilter);
            Select("COMMON.DAT", config.SyncCharSettings);
            Select("CONTROL0.DAT", config.SyncKeyboardSettings);
            Select("CONTROL1.DAT", config.SyncGamepadSettings);
            Select("GS.DAT", config.SyncCardSets);

            if (files.Count == 0)
            {
                reason = $"The selected source has no usable settings files: {source}";
                return false;
            }

            snapshot = new RoutingSnapshot(root, source, sourceId, files);
            reason = $"Selected {files.Count} settings files from FFXIV_CHR{sourceId:X16} at startup.";
            if (unavailable.Count != 0)
                reason += " Skipped missing or unusable files: " + string.Join(", ", unavailable) + ".";

            return true;

            void Select(string name, bool selected)
            {
                if (!selected)
                    return;

                var path = Path.Combine(source, name);
                if (IsUsableFile(new FileInfo(path)))
                    files.TryAdd(name, path);
                else
                    unavailable.Add(name);
            }
        }

        /// <summary>Looks up the source file for an alt's read or write.</summary>
        /// <param name="path">Original game file path.</param>
        /// <returns>The selected source path, or null to use the original game path.</returns>
        internal string? Resolve(ReadOnlySpan<char> path)
        {
            if (!path.EndsWith(".DAT", StringComparison.OrdinalIgnoreCase))
                return null;

            int rootLength = this.userDirectory.Length;
            int characterStart = rootLength + (Path.EndsInDirectorySeparator(this.userDirectory) ? 0 : 1);
            const int characterLength = 25; // FFXIV_CHR followed by 16 hexadecimal digits.
            int fileSeparator = characterStart + characterLength;
            if (path.Length <= fileSeparator + 1 || !IsSeparator(path[fileSeparator]) ||
                !IsSeparator(path[characterStart - 1]) ||
                !CharacterDirectory.TryGetContentId(path.Slice(characterStart, characterLength), out var cid) ||
                cid == this.sourceId || cid == 0)
                return null;

            // The game can mix Windows and forward slashes within a single path.
            var root = path[..rootLength];
            for (int i = 0; i < root.Length; i++)
            {
                char expected = this.userDirectory[i];
                if (root[i] != expected && !(IsSeparator(expected) && IsSeparator(root[i])) &&
                    char.ToUpperInvariant(root[i]) != char.ToUpperInvariant(expected))
                    return null;
            }

            var fileName = path[(fileSeparator + 1)..];
            var lookup = this.sourceFiles.GetAlternateLookup<ReadOnlySpan<char>>();
            if (!lookup.TryGetValue(fileName, out var sourceFile))
                return null;

            if (checkedDirectory == null || checkedDirectory.FullName != this.sourceDirectory)
            {
                checkedDirectory = new DirectoryInfo(this.sourceDirectory);
                checkedFiles = new Dictionary<string, FileInfo>(9, StringComparer.Ordinal);
            }

            if (!checkedFiles!.TryGetValue(sourceFile, out var file))
            {
                file = new FileInfo(sourceFile);
                checkedFiles.Add(sourceFile, file);
            }

            if (IsRealDirectory(checkedDirectory) && IsUsableFile(file))
                return lookup.ContainsKey(fileName) ? sourceFile : null;

            // Only a failed validation takes this lock. Publish one immutable notice
            // even if several game threads drop routes at the same time.
            lock (this.dropped)
            {
                if (lookup.TryRemove(fileName, out _))
                {
                    this.dropped.Add(file.Name);
                    int remaining = this.sourceFiles.Count;
                    string state = remaining == 0 ? "Sync is inactive." : $"Files still shared: {remaining}.";
                    this.fallbackStatus = state + " Using each character's own copy of " + string.Join(", ", this.dropped) +
                        " until restart. Check the source files before restarting FFXIV.";
                }
            }

            return null;
        }

        private static bool IsSeparator(char value) => value is '/' or '\\';

        private static string NormalizeSeparators(string path) =>
            path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);

        private static bool IsRealDirectory(DirectoryInfo directory)
        {
            try
            {
                directory.Refresh();
                return directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) == 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static bool IsUsableFile(FileInfo file)
        {
            try
            {
                file.Refresh();
                return file.Exists && (file.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) == 0 &&
                    file.Length > 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
