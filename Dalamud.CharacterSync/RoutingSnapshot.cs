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
        private readonly string userDirectory;
        private readonly string sourceDirectory;
        private readonly ulong sourceId;
        private readonly ConcurrentDictionary<string, string> sourceFiles;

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
            if (!IsRealDirectory(source))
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
                if (IsUsableFile(path))
                    files.TryAdd(name, path);
                else
                    unavailable.Add(name);
            }
        }

        /// <summary>Looks up the source file for an alt's read or write.</summary>
        /// <param name="path">Original game file path.</param>
        /// <returns>The selected source path, or null to use the original game path.</returns>
        internal string? Resolve(string path)
        {
            if (!path.EndsWith(".DAT", StringComparison.OrdinalIgnoreCase))
                return null;

            path = NormalizeSeparators(path);
            var fileName = Path.GetFileName(path);
            if (!this.sourceFiles.TryGetValue(fileName, out var sourceFile))
                return null;

            var character = Path.GetDirectoryName(path);
            if (character == null || !CharacterDirectory.TryGetContentId(Path.GetFileName(character), out var cid) ||
                cid == this.sourceId || cid == 0 ||
                !string.Equals(Path.GetDirectoryName(character), this.userDirectory, StringComparison.OrdinalIgnoreCase))
                return null;

            if (IsRealDirectory(this.sourceDirectory) && IsUsableFile(sourceFile))
                return sourceFile;

            // Once an alt has fallen back to its own file, keep it there until the next boot.
            this.sourceFiles.TryRemove(fileName, out _);
            return null;
        }

        private static string NormalizeSeparators(string path) =>
            path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);

        private static bool IsRealDirectory(string path)
        {
            var directory = new DirectoryInfo(path);
            return directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) == 0;
        }

        private static bool IsUsableFile(string path)
        {
            try
            {
                var file = new FileInfo(path);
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
