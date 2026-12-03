using System;
using System.IO;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.CharacterSync.Config;
using Dalamud.Interface.Windowing;

namespace Dalamud.CharacterSync.Interface
{
    /// <summary>
    /// Main configuration window.
    /// </summary>
    internal class ConfigWindow : Window
    {
        private string? feedback;

        /// <summary>
        /// Initializes a new instance of the <see cref="ConfigWindow"/> class.
        /// </summary>
        public ConfigWindow()
            : base("Character Data Sync Plus", ImGuiWindowFlags.NoCollapse)
        {
            this.Size = new Vector2(680, 580);
            this.SizeCondition = ImGuiCond.FirstUseEver;
        }

        /// <summary>Gets or sets the actual routing state for this session.</summary>
        internal string Status { get; set; } = "Sync is inactive.";

        /// <summary>Gets or sets a value indicating whether the stored settings loaded safely.</summary>
        internal bool ConfigurationLoaded { get; set; }

        /// <inheritdoc/>
        public override void Draw()
        {
            ImGui.TextWrapped(this.Status);
            ImGui.Separator();
            if (this.ConfigurationLoaded)
            {
                this.DrawSettings();
            }

            if (ImGui.Button("Open backups folder"))
            {
                this.OpenBackups(Path.Combine(Service.Interface.GetPluginConfigDirectory(), "backups"));
            }

            ImGui.SameLine();
            if (ImGui.Button("Open original plugin backups"))
            {
                this.OpenBackups(CharacterSyncConfigStore.LegacyBackupDirectory(Service.Interface.ConfigFile));
            }

            if (this.feedback != null)
            {
                ImGui.TextWrapped(this.feedback);
            }
        }

        private void DrawSettings()
        {
            var config = Service.Configuration;
            ImGui.TextWrapped("Saved changes take effect after a full game restart. Other characters read and write the selected source files. Changing a synced setting on an alt also changes the source character's file.");
            ImGui.Checkbox("Enable sync", ref config.IsEnabled);
            ImGui.TextWrapped(config.Cid == 0
                ? "Select a source character to start syncing."
                : $"Selected source: {config.SetName} (FFXIV_CHR{config.Cid:X16})");

            if (Service.PlayerState.IsLoaded && Service.PlayerState.ContentId != 0)
            {
                if (ImGui.Button("Select the logged-in character as source"))
                {
                    config.Cid = Service.PlayerState.ContentId;
                    config.SetName = $"{Service.PlayerState.CharacterName} on {Service.PlayerState.HomeWorld.Value.Name}";
                    this.feedback = "Source selected. Save your changes for the next restart.";
                }
            }
            else
            {
                ImGui.TextWrapped("Log in on the character you want to select as the source.");
            }

            ImGui.Separator();
            ImGui.Checkbox("Sync Hotbars", ref config.SyncHotbars);
            ImGui.Checkbox("Sync Macros", ref config.SyncMacro);
            ImGui.Checkbox("Sync Keybinds", ref config.SyncKeybind);
            ImGui.Checkbox("Sync Chatlog Settings", ref config.SyncLogfilter);
            ImGui.Checkbox("Sync Character Settings", ref config.SyncCharSettings);
            ImGui.Checkbox("Sync Keyboard Settings", ref config.SyncKeyboardSettings);
            ImGui.Checkbox("Sync Gamepad Settings", ref config.SyncGamepadSettings);
            ImGui.Checkbox("Sync Card Sets and Verminion Settings", ref config.SyncCardSets);
            ImGui.TextWrapped("HUD layouts (ADDON.DAT) are included whenever sync is active.");

            ImGui.Separator();
            ImGui.InputInt("Backups to keep (0 turns off new backups)", ref config.BackupCount);
            if (ImGui.Button("Save for next restart"))
            {
                if (config.BackupCount < 0)
                {
                    this.feedback = "Enter a backup count of zero or more.";
                    return;
                }

                try
                {
                    config.Save();
                    this.feedback = "Settings saved for the next game restart.";
                }
                catch (Exception ex)
                {
                    this.feedback = $"Could not save settings. {ex.GetBaseException().Message}";
                    Service.PluginLog.Error(ex, "Could not save settings.");
                }
            }
        }

        private void OpenBackups(string path)
        {
            try
            {
                if (!Directory.Exists(path))
                {
                    this.feedback = $"No backups directory was found at {path}.";
                    return;
                }

                Utility.Util.OpenLink(path);
                this.feedback = null;
            }
            catch (Exception ex)
            {
                this.feedback = $"Could not open backups. {ex.GetBaseException().Message}";
                Service.PluginLog.Error(ex, "Could not open backups.");
            }
        }
    }
}
