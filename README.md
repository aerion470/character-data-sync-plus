# Character Data Sync+

Character Data Sync+ is ChatMGP’s maintained fork of Character Data Sync by X'pahtalo, originally by goat and Franz. It shares selected FFXIV character settings through one source character. Reads and writes both go to the source files. Editing a shared hotbar on an alt, for example, changes the source character’s hotbar.

## Replace the official plugin

1. In your XIVLauncher `pluginConfigs` folder, keep a copy of `Dalamud.CharacterSync.json` and the `Dalamud.CharacterSync` folder that contains your backups. On a standard Windows install this folder is `%APPDATA%\XIVLauncher\pluginConfigs`.
2. In Dalamud, uninstall **Character Data Sync**. Keep its saved configuration and data when removing it. Remove any developer-plugin registration for the original `Dalamud.CharacterSync.dll`, then close FFXIV completely.
3. Refresh the ChatMGP desktop updater and choose **I** to install **Character Data Sync+**. For a manual install, extract **all** files from `CharacterDataSyncPlus-2.1.2.4.zip` into their own folder, such as `%USERPROFILE%\XIVDev\CharacterDataSyncPlus`. In Dalamud’s developer plugin settings, register that folder’s `CharacterDataSyncPlus.dll`. Enable the plugin and turn on **Start on Boot** for it. Leave automatic reload off for this plugin.
4. Open `/pcharsync` and check the imported character name, enabled state, options and backup count. A first install during play stays inactive for that session. Fully restart FFXIV, then open `/pcharsync` again to check the session status. The settings gear also opens this window if the command belongs to another plugin.

The fork imports from the original JSON only when `CharacterDataSyncPlus.json` does not yet exist. Future changes use the fork’s own configuration. **Open original plugin backups** opens the old backup folder. New backups and retention use `pluginConfigs/CharacterDataSyncPlus/backups`. The ChatMGP desktop updater targets the fork’s separate developer DLL. Close the game for updates so an active file route stays in place through the last save.

## Review changes before restarting

Open `/pcharsync` to see the current session separately from your next startup. If a file becomes unusable after startup, the session panel lists which files now use each character’s own copy and how many are still shared. Repair the source and restart FFXIV to resume sharing them. Opening the settings panel does not scan your character folders. The list shows how many optional categories are selected. Hover a category to see the corresponding settings file. **Discard changes** returns to the last saved source, switches and backup count. Saving updates the next startup only. Zero backups suspends new backups and retention.

## Session behaviour

- Saved changes to the source, options and enabled flag take effect at the next game start. Source selection requires logging into that character. You can inspect the settings and activation status before login.
- Available `ADDON.DAT` (HUD layouts) is always shared when active. Hotbars, macros, keybinds, chat filters, character settings, keyboard and gamepad controls, and card/Verminion sets follow the eight saved switches. Gearsets, inventory ordering, item folders, `UISAVE.DAT` and logs stay per character.
- The source must be a character folder inside the game’s settings directory. Missing, empty or linked source files are skipped. If an active source file becomes unusable, the game opens the character’s own path for that file for the rest of the session.
- With a positive backup count, startup copies each character’s top-level DAT files to a staging directory. Only a complete copy is published and counted for retention. If copying fails, syncing stays inactive and the window shows the reason. Zero suspends new backups and retention. The previous plugin’s backups stay in their original folder.
- If the maintained `FileInterface.OpenFile` address is unavailable or the hook cannot start, the plugin leaves routing inactive. The status window and Dalamud log show the error.

## Build and verify

Use .NET SDK `10.0.100` and `Dalamud.NET.Sdk/15.0.0`. The release build uses Dalamud `15.0.4.2` and FFXIVClientStructs `7.58.1.9524`. Set `DALAMUD_HOME` to the extracted stable reference archive. The archive for this build is pinned to `goatcorp/dalamud-distrib` commit `9557442814336cc766183559de2dbf290f643c14`, file `latest.zip`, SHA-256 `2ead3c5917276763cd872c9b8594c66b2e1aae1a7181e6d35aaff3e0111aef08`.

```sh
dotnet restore Dalamud.CharacterSync/Dalamud.CharacterSync.csproj --locked-mode
dotnet build Dalamud.CharacterSync/Dalamud.CharacterSync.csproj -c Release --no-restore
dotnet run --project tests/CharacterSync.Checks/CharacterSync.Checks.csproj -c Release
python tools/package_release.py --build Dalamud.CharacterSync/bin/Release --tag v2.1.2.4 --output dist
```

The checks use temporary character directories and cover read/write routing, configuration migration backup rotation and the settings draft. A client test requires a full boot of FFXIV with the fork enabled.

[Original project](https://github.com/Xpahtalo/Dalamud.CharacterSync) · [FFXIVClientStructs file interface](https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/System/File/FileInterface.cs)
