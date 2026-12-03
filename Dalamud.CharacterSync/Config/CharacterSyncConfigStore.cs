using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Dalamud.CharacterSync.Config
{
    /// <summary>Loads the fork configuration and imports a previous installation on first use.</summary>
    internal static class CharacterSyncConfigStore
    {
        private const string LegacyName = "Dalamud.CharacterSync";

        private static readonly JsonSerializerOptions Options = new()
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            WriteIndented = true,
        };

        /// <summary>Locates existing backups kept by the original plugin.</summary>
        /// <param name="forkConfigFile">The fork configuration path provided by Dalamud.</param>
        /// <returns>The legacy backup directory.</returns>
        internal static string LegacyBackupDirectory(FileInfo forkConfigFile) =>
            Path.Combine(forkConfigFile.DirectoryName!, LegacyName, "backups");

        /// <summary>Reads saved settings, atomically importing a legacy file if needed.</summary>
        /// <param name="forkConfigFile">The fork configuration path provided by Dalamud.</param>
        /// <returns>The settings for this installation.</returns>
        internal static CharacterSyncConfig Load(FileInfo forkConfigFile)
        {
            if (forkConfigFile.Name.Equals(LegacyName + ".json", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The fork and official plugin must have separate configurations.");
            }

            var forkJson = ReadIfPresent(forkConfigFile.FullName);
            if (forkJson != null)
            {
                return ReadSettings(forkJson);
            }

            var legacyPath = Path.Combine(forkConfigFile.DirectoryName!, LegacyName + ".json");
            var legacyJson = ReadIfPresent(legacyPath);
            if (legacyJson == null)
            {
                return new CharacterSyncConfig();
            }

            var imported = ReadSettings(legacyJson);
            // Dalamud writes its assembly-qualified type metadata first. Keep the other fields.
            legacyJson.Insert(0, "$type", $"{typeof(CharacterSyncConfig).FullName}, {Path.GetFileNameWithoutExtension(forkConfigFile.Name)}");
            var staging = forkConfigFile.FullName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, legacyJson, Options);
                    stream.Flush(true);
                }

                try
                {
                    File.Move(staging, forkConfigFile.FullName);
                }
                catch (IOException) when (File.Exists(forkConfigFile.FullName))
                {
                    // Another game client completed its import first. Use the winner's settings.
                    return ReadSettings(ReadIfPresent(forkConfigFile.FullName)
                        ?? throw new IOException("The fork configuration disappeared during import."));
                }
            }
            finally
            {
                File.Delete(staging);
            }

            return imported;
        }

        private static JsonObject? ReadIfPresent(string path)
        {
            try
            {
                // ReadAllText also handles the BOM used by some editors.
                return JsonNode.Parse(File.ReadAllText(path)) as JsonObject
                    ?? throw new InvalidDataException($"Expected a JSON object in {Path.GetFileName(path)}.");
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }

        private static CharacterSyncConfig ReadSettings(JsonObject json)
        {
            // Always bind to our known configuration class. Never resolve a JSON-supplied type.
            json.Remove("$type");
            return json.Deserialize<CharacterSyncConfig>(Options)
                ?? throw new InvalidDataException("Character sync configuration was empty.");
        }
    }
}
