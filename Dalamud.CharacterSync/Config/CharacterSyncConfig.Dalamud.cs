using Dalamud.Configuration;

namespace Dalamud.CharacterSync.Config
{
    /// <summary>Persists the character sync settings through Dalamud.</summary>
    public partial class CharacterSyncConfig : IPluginConfiguration
    {
        /// <summary>
        /// Save the configuration.
        /// </summary>
        public void Save() => Service.Interface.SavePluginConfig(this);
    }
}
