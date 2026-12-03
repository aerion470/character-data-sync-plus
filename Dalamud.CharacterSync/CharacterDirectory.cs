using System;
using System.Globalization;

namespace Dalamud.CharacterSync
{
    /// <summary>Recognizes the game's per-character save directory names.</summary>
    internal static class CharacterDirectory
    {
        /// <summary>Reads the hexadecimal content ID from an exact character directory name.</summary>
        /// <param name="name">Directory name without its parent path.</param>
        /// <param name="cid">Content ID when parsing succeeds.</param>
        /// <returns>Whether the entire name has the expected format.</returns>
        internal static bool TryGetContentId(ReadOnlySpan<char> name, out ulong cid)
        {
            const string prefix = "FFXIV_CHR";
            cid = 0;
            return name.Length == prefix.Length + 16 &&
                name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                ulong.TryParse(name[prefix.Length..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out cid);
        }
    }
}
