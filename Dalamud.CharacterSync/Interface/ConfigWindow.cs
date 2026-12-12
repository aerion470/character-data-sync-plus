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
        private bool justSaved;
        private CharacterSyncConfig? draft;
        private CharacterSyncConfig? saved;

        /// <summary>
        /// Initializes a new instance of the <see cref="ConfigWindow"/> class.
        /// </summary>
        public ConfigWindow()
            : base("Character Data Sync Plus", ImGuiWindowFlags.NoCollapse)
        {
            this.Size = new Vector2(680, 580);
            this.SizeCondition = ImGuiCond.FirstUseEver;
            this.SizeConstraints = new WindowSizeConstraints
            {
                MinimumSize = new Vector2(360, 260),
                MaximumSize = new Vector2(float.MaxValue),
            };
        }

        /// <summary>Gets or sets the actual routing state for this session.</summary>
        internal string Status { get; set; } = "Sync is inactive.";

        /// <summary>Gets or sets the current boot's routes, independent of draft changes.</summary>
        internal RoutingSnapshot? ActiveSession { get; set; }

        /// <summary>Gets or sets a value indicating whether the stored settings loaded safely.</summary>
        internal bool ConfigurationLoaded { get; set; }

        /// <inheritdoc/>
        public override void Draw()
        {
            ImGui.TextDisabled("THIS SESSION");
            if (this.ActiveSession is { } session)
            {
                if (session.FallbackStatus is { } warning)
                {
                    ImGui.TextColored(new Vector4(1f, 0.73f, 0.34f, 1f), "Source files unavailable");
                    ImGui.TextWrapped(warning);
                }
                else
                {
                    ImGui.TextUnformatted("Sync is active.");
                }
            }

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

            ContinueRow("Open original plugin backups");
            if (ImGui.Button("Open original plugin backups"))
            {
                this.OpenBackups(CharacterSyncConfigStore.LegacyBackupDirectory(Service.Interface.ConfigFile));
            }

            if (this.feedback != null)
            {
                ImGui.TextWrapped(this.feedback);
            }
        }

        private static void ContinueRow(string next)
        {
            var width = ImGui.CalcTextSize(next).X + (2 * ImGui.GetStyle().FramePadding.X);
            if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + width <=
                ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X)
            {
                ImGui.SameLine();
            }
        }

        private static void DrawCategory(string label, string file, ref bool enabled)
        {
            ImGui.TableNextColumn();
            ImGui.Checkbox(label, ref enabled);
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(file);
            }
        }

        private void DrawSettings()
        {
            // The boot configuration never changes. Saved and pending edits are separate copies.
            this.saved ??= Service.Configuration.Copy();
            var config = this.draft ??= this.saved.Copy();
            ImGui.TextDisabled("NEXT GAME START");
            ImGui.Checkbox("Enable sync", ref config.IsEnabled);
            ImGui.TextWrapped(config.Cid == 0
                ? "Choose a source character before enabling sync."
                : $"Source: {config.SetName} (FFXIV_CHR{config.Cid:X16})");

            if (Service.PlayerState.IsLoaded && Service.PlayerState.ContentId != 0)
            {
                if (ImGui.Button("Use logged-in character as source"))
                {
                    config.Cid = Service.PlayerState.ContentId;
                    config.SetName = $"{Service.PlayerState.CharacterName} on {Service.PlayerState.HomeWorld.Value.Name}";
                    this.feedback = null;
                }
            }
            else
            {
                ImGui.TextWrapped("Log in on the character you want to select as the source.");
            }

            ImGui.TextWrapped("Edits to a shared setting on an alt also change the source character's file.");
            ImGui.Separator();
            ImGui.TextUnformatted($"Shared settings    {config.CountSelected()} / 8 selected");
            ImGui.TextWrapped("HUD layouts (ADDON.DAT) are always included when sync is active.");
            int columns = ImGui.GetContentRegionAvail().X >= 32 * ImGui.GetFontSize() ? 2 : 1;
            if (ImGui.BeginTable("##sharing", columns, ImGuiTableFlags.SizingStretchSame))
            {
                DrawCategory("Hotbars", "HOTBAR.DAT", ref config.SyncHotbars);
                DrawCategory("Macros", "MACRO.DAT", ref config.SyncMacro);
                DrawCategory("Keybinds", "KEYBIND.DAT", ref config.SyncKeybind);
                DrawCategory("Chat log filters", "LOGFLTR.DAT", ref config.SyncLogfilter);
                DrawCategory("Keyboard controls", "CONTROL0.DAT", ref config.SyncKeyboardSettings);
                DrawCategory("Gamepad controls", "CONTROL1.DAT", ref config.SyncGamepadSettings);
                DrawCategory("Character settings", "COMMON.DAT", ref config.SyncCharSettings);
                DrawCategory("Card sets and Verminion", "GS.DAT", ref config.SyncCardSets);
                ImGui.EndTable();
            }

            ImGui.Separator();
            ImGui.SetNextItemWidth(8 * ImGui.GetFontSize());
            ImGui.InputInt("Backups to keep", ref config.BackupCount);
            if (config.BackupCount <= 0)
            {
                ImGui.TextWrapped(config.BackupCount < 0
                    ? "Enter a backup count of zero or more."
                    : "New backups and rotation will be off. Existing backups stay in place.");
            }

            bool changed = !config.Matches(this.saved);
            if (changed)
            {
                this.justSaved = false;
                ImGui.TextUnformatted("Unsaved changes");
            }
            else if (!this.saved.Matches(Service.Configuration))
            {
                ImGui.TextWrapped("Saved changes will apply after a full game restart.");
            }
            else if (this.justSaved)
            {
                ImGui.TextUnformatted("Settings saved.");
            }

            bool needsSource = config.IsEnabled && config.Cid == 0;
            if (needsSource)
            {
                ImGui.TextWrapped("Select a source or turn off sync before saving.");
            }

            ImGui.BeginDisabled(config.BackupCount < 0 || needsSource);
            if (ImGui.Button("Save for next restart"))
            {
                try
                {
                    config.Save();
                    this.saved = config.Copy();
                    this.justSaved = true;
                    this.feedback = null;
                }
                catch (Exception ex)
                {
                    this.justSaved = false;
                    this.feedback = $"Could not save settings. {ex.GetBaseException().Message}";
                    Service.PluginLog.Error(ex, "Could not save settings.");
                }
            }

            ImGui.EndDisabled();
            ContinueRow("Discard changes");
            ImGui.BeginDisabled(!changed);
            if (ImGui.Button("Discard changes"))
            {
                this.draft = this.saved.Copy();
                this.feedback = null;
            }

            ImGui.EndDisabled();
            ImGui.Separator();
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
