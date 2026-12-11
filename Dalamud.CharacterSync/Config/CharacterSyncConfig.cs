using System.Diagnostics.CodeAnalysis;

namespace Dalamud.CharacterSync.Config
{
    /// <summary>
    /// Plugin configuration.
    /// </summary>
    [SuppressMessage("StyleCop.CSharp.OrderingRules", "SA1201:Elements should appear in the correct order", Justification = "Personal choice.")]
    [SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1401:Fields should be private", Justification = "Easier ImGui ref usage.")]
    public partial class CharacterSyncConfig
    {
        /// <summary>Gets or sets the saved configuration version.</summary>
        public int Version { get; set; } = 0;

        /// <summary>
        /// Gets or sets a value indicating whether the plugin is enabled.
        /// </summary>
        public bool IsEnabled = true;

        /// <summary>
        /// Gets or sets a value indicating whether to sync the HOTBAR.DAT file.
        /// </summary>
        public bool SyncHotbars = true;

        /// <summary>
        /// Gets or sets a value indicating whether to sync the MACRO.DAT file.
        /// </summary>
        public bool SyncMacro = true;

        /// <summary>
        /// Gets or sets a value indicating whether to sync the KEYBIND.DAT file.
        /// </summary>
        public bool SyncKeybind = true;

        /// <summary>
        /// Gets or sets a value indicating whether to sync the LOGFLTR.DAT file.
        /// </summary>
        public bool SyncLogfilter = true;

        /// <summary>
        /// Gets or sets a value indicating whether to sync the COMMON.DAT file.
        /// </summary>
        public bool SyncCharSettings = true;

        /// <summary>
        /// Gets or sets a value indicating whether to sync the CONTROL0.DAT file.
        /// </summary>
        public bool SyncKeyboardSettings = true;

        /// <summary>
        /// Gets or sets a value indicating whether to sync the CONTROL1.DAT file.
        /// </summary>
        public bool SyncGamepadSettings = true;

        /// <summary>
        /// Gets or sets a value indicating whether to sync the GS.DAT file.
        /// </summary>
        public bool SyncCardSets = true;

        /// <summary>
        /// Gets or sets the Character ID, the value after CHR_*.
        /// </summary>
        public ulong Cid;

        /// <summary>
        /// Gets or sets the "set name".
        /// </summary>
        public string SetName = string.Empty;

        /// <summary>
        /// Gets or sets the number of backups to keep.
        /// </summary>
        public int BackupCount = 7;

        /// <summary>Creates an independent settings draft. All members are value types or strings.</summary>
        /// <returns>A copy that is safe to edit before saving.</returns>
        internal CharacterSyncConfig Copy() => (CharacterSyncConfig)this.MemberwiseClone();

        /// <summary>Counts optional categories, excluding the automatic HUD layout.</summary>
        /// <returns>The number of optional selections.</returns>
        internal int CountSelected() =>
            (this.SyncHotbars ? 1 : 0) + (this.SyncMacro ? 1 : 0) +
            (this.SyncKeybind ? 1 : 0) + (this.SyncLogfilter ? 1 : 0) +
            (this.SyncCharSettings ? 1 : 0) + (this.SyncCardSets ? 1 : 0) +
            (this.SyncKeyboardSettings ? 1 : 0) + (this.SyncGamepadSettings ? 1 : 0);

        /// <summary>Compares all settings editable in the configuration window.</summary>
        /// <param name="other">The saved settings or the startup snapshot.</param>
        /// <returns>True when the editable settings match.</returns>
        internal bool Matches(CharacterSyncConfig other) =>
            this.IsEnabled == other.IsEnabled && this.Cid == other.Cid &&
            this.SetName == other.SetName && this.BackupCount == other.BackupCount &&
            this.SyncHotbars == other.SyncHotbars && this.SyncMacro == other.SyncMacro &&
            this.SyncKeybind == other.SyncKeybind && this.SyncLogfilter == other.SyncLogfilter &&
            this.SyncCharSettings == other.SyncCharSettings && this.SyncCardSets == other.SyncCardSets &&
            this.SyncKeyboardSettings == other.SyncKeyboardSettings && this.SyncGamepadSettings == other.SyncGamepadSettings;
    }
}
