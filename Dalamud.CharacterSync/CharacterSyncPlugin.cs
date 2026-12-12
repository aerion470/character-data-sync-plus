using System;
using System.IO;
using System.Linq;

using Dalamud.CharacterSync.Config;
using Dalamud.CharacterSync.Interface;
using Dalamud.Game.Command;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

using FFXIVClientStructs.FFXIV.Client.System.Framework;

namespace Dalamud.CharacterSync
{
    /// <summary>
    /// Maintains character settings routing for one game session.
    /// </summary>
    internal sealed class CharacterSyncPlugin : IDalamudPlugin
    {
        private const string Command = "/pcharsync";
        private const string LegacyName = "Dalamud.CharacterSync";
        private readonly ConfigWindow configWindow = new();
        private readonly WindowSystem windowSystem = new("CharacterDataSyncPlus");
        private CommandInfo? commandInfo;
        private IDisposable? fileHook;

        /// <summary>
        /// Initializes a new instance of the <see cref="CharacterSyncPlugin"/> class.
        /// </summary>
        /// <param name="interf">Plugin interface.</param>
        /// <param name="logger">Plugin logger.</param>
        public CharacterSyncPlugin(IDalamudPluginInterface interf, IPluginLog logger)
        {
            interf.Create<Service>();
            Service.PluginLog = logger;
            this.windowSystem.AddWindow(this.configWindow);
            interf.UiBuilder.Draw += this.windowSystem.Draw;
            interf.UiBuilder.OpenConfigUi += this.OnOpenConfigUi;
            interf.UiBuilder.OpenMainUi += this.OnOpenConfigUi;

            try
            {
                Service.Configuration = CharacterSyncConfigStore.Load(interf.ConfigFile);
                this.configWindow.ConfigurationLoaded = true;
            }
            catch (Exception ex)
            {
                this.SetFailure("Could not load your saved configuration. Saving is disabled", ex);
            }

            try
            {
                if (IsLegacyPluginInstalled(interf))
                {
                    this.configWindow.Status += " Remove the original Character Data Sync plugin, keep its saved data, then restart FFXIV. Use the fork's settings gear while both are installed.";
                    return;
                }

                var info = new CommandInfo(this.OnChatCommand)
                {
                    HelpMessage = "Open the Character Data Sync Plus configuration.",
                    ShowInHelp = true,
                };
                if (!Service.CommandManager.AddHandler(Command, info))
                {
                    this.configWindow.Status += " Another plugin owns /pcharsync. Remove the conflict and restart FFXIV.";
                    return;
                }

                this.commandInfo = info;
                if (!this.configWindow.ConfigurationLoaded)
                {
                    return;
                }

                if (!Service.Configuration.IsEnabled)
                {
                    this.configWindow.Status = "Sync is disabled in your saved settings.";
                    return;
                }

                if (interf.Reason != PluginLoadReason.Boot || Service.ClientState.IsLoggedIn)
                {
                    this.configWindow.Status = "Sync is inactive for this session. Review your settings, then restart FFXIV.";
                    Service.NotificationManager.AddNotification(new Notification
                    {
                        Content = this.configWindow.Status + " Open /pcharsync for settings.",
                        MinimizedText = "Restart FFXIV to enable sync",
                        Type = NotificationType.Warning,
                        InitialDuration = TimeSpan.FromSeconds(20),
                    });
                    return;
                }

                this.StartAtBoot();
            }
            catch (Exception ex)
            {
                this.SetFailure("Could not activate syncing", ex);
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            Service.Interface.UiBuilder.OpenConfigUi -= this.OnOpenConfigUi;
            Service.Interface.UiBuilder.OpenMainUi -= this.OnOpenConfigUi;
            Service.Interface.UiBuilder.Draw -= this.windowSystem.Draw;
            this.windowSystem.RemoveAllWindows();
            if (this.commandInfo != null &&
                Service.CommandManager.Commands.TryGetValue(Command, out var registered) &&
                ReferenceEquals(registered, this.commandInfo))
            {
                Service.CommandManager.RemoveHandler(Command);
            }

            this.fileHook?.Dispose();
        }

        private static bool IsLegacyPluginInstalled(IDalamudPluginInterface interf)
        {
            if (interf.InstalledPlugins.Any(plugin => string.Equals(plugin.InternalName, LegacyName, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            // InstalledPlugins may still be filling during boot, especially for dev plugins.
            // Check the configured install location for a packaged fork, or the standard one for a dev install.
            var installRoot = interf.IsDev
                ? Path.Combine(interf.ConfigFile.Directory!.Parent!.FullName, "installedPlugins")
                : interf.AssemblyLocation.Directory!.Parent!.Parent!.FullName;
            var legacy = new DirectoryInfo(Path.Combine(installRoot, LegacyName));
            return legacy.Exists && legacy.EnumerateDirectories().Any(version =>
                File.Exists(Path.Combine(version.FullName, LegacyName + ".dll")));
        }

        private void OnOpenConfigUi() => this.configWindow.IsOpen = true;

        private void OnChatCommand(string command, string arguments) => this.configWindow.Toggle();

        private void SetFailure(string operation, Exception error)
        {
            Service.PluginLog.Error(error, operation);
            this.configWindow.Status = $"Sync is inactive. {operation}. {error.GetBaseException().Message}";
        }

        private unsafe void StartAtBoot()
        {
            var framework = Framework.Instance();
            var gameDirectory = framework == null ? string.Empty : framework->UserPathString;
            if (string.IsNullOrWhiteSpace(gameDirectory) || !Path.IsPathFullyQualified(gameDirectory))
            {
                this.configWindow.Status = "Sync is inactive. FFXIV did not provide a valid character data directory at startup.";
                return;
            }

            try
            {
                CharacterBackups.Create(
                    gameDirectory,
                    Path.Combine(Service.Interface.GetPluginConfigDirectory(), "backups"),
                    Service.Configuration.BackupCount,
                    warning => Service.PluginLog.Warning(warning));
            }
            catch (Exception ex)
            {
                this.SetFailure("The startup backup failed", ex);
                return;
            }

            if (!RoutingSnapshot.TryCreate(gameDirectory, Service.Configuration, out var snapshot, out var reason))
            {
                this.configWindow.Status = "Sync is inactive. " + reason;
                return;
            }

            this.fileHook = FileRoutingHook.Activate(snapshot);
            this.configWindow.ActiveSession = snapshot;
            this.configWindow.Status = reason;
        }
    }
}
