using System;
using System.Collections.Generic;
using System.IO;

using Dalamud.CharacterSync;
using Dalamud.CharacterSync.Config;

internal static class RoutingChecks
{
    private const ulong MainId = 0xAA000011112222FF;
    private const ulong AltId = 0xAA000011113333FF;

    internal static void Run()
    {
        var tmp = Directory.CreateTempSubdirectory("charsync-routing-checks-");
        try
        {
            var root = tmp.CreateSubdirectory("character settings");
            var main = root.CreateSubdirectory($"FFXIV_CHR{MainId:X16}");
            var alt = root.CreateSubdirectory($"FFXIV_CHR{AltId:X16}");
            var config = new CharacterSyncConfig { Cid = MainId };
            string InMain(string file) => Path.Combine(main.FullName, file);
            string InAlt(string file) => Path.Combine(alt.FullName, file);

            Check.That(!RoutingSnapshot.TryCreate(root.FullName, config, out _, out _), "empty source cannot activate");
            foreach (var invalidPath in new string?[] { null, "", "relative-path", root.FullName + "\0bad", Path.Combine(tmp.FullName, "absent") })
                Check.That(!RoutingSnapshot.TryCreate(invalidPath, config, out _, out _), "invalid source root cannot activate");
            File.WriteAllText(InMain("ADDON.DAT"), "source HUD");
            config.Cid = 0;
            Check.That(!RoutingSnapshot.TryCreate(root.FullName, config, out _, out _), "no chosen character cannot activate");
            config.Cid = MainId;
            config.IsEnabled = false;
            Check.That(!RoutingSnapshot.TryCreate(root.FullName, config, out _, out _), "disabled settings cannot activate");
            config.IsEnabled = true;

            var options = new Dictionary<string, Action<bool>>
            {
                ["HOTBAR.DAT"] = v => config.SyncHotbars = v,
                ["MACRO.DAT"] = v => config.SyncMacro = v,
                ["KEYBIND.DAT"] = v => config.SyncKeybind = v,
                ["LOGFLTR.DAT"] = v => config.SyncLogfilter = v,
                ["COMMON.DAT"] = v => config.SyncCharSettings = v,
                ["CONTROL0.DAT"] = v => config.SyncKeyboardSettings = v,
                ["CONTROL1.DAT"] = v => config.SyncGamepadSettings = v,
                ["GS.DAT"] = v => config.SyncCardSets = v,
            };
            foreach (string name in options.Keys)
                File.WriteAllText(InMain(name), "main " + name);

            var active = Activate(root.FullName, config);
            string[] passThrough = { InMain("HOTBAR.DAT"), InAlt("ITEMODR.DAT"), "bg/common/example.tex" };
            // Measure steady state after tiered compilation and first-use runtime initialization.
            long best = long.MaxValue;
            for (int batch = 0; batch < 5; batch++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 30000; i++)
                    active.Resolve(passThrough[i % passThrough.Length]);
                best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
            }

            Check.That(best == 0, $"30,000 steady-state pass-through decisions allocated {best} managed bytes");

            string[] matched = { InAlt("HOTBAR.DAT"), InAlt("KEYBIND.DAT"), InAlt("ADDON.DAT") };
            best = long.MaxValue;
            for (int batch = 0; batch < 4; batch++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 3000; i++)
                {
                    if (active.Resolve(matched[i % matched.Length]) == null)
                        throw new InvalidOperationException("matched route unexpectedly disabled");
                }

                best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
            }

            Console.WriteLine($"3,000 matched route decisions allocated {best} managed bytes in the best steady-state batch.");
            Check.That(active.FallbackStatus == null, "healthy routes show no fallback");
            System.Threading.Tasks.Parallel.For(0, 500, i =>
            {
                if (active.Resolve(matched[i % matched.Length]) == null)
                    throw new InvalidOperationException("concurrent routing failed");
            });

            foreach (var (name, set) in options)
            {
                set(false);
                Check.That(active.Resolve(InAlt(name)) == InMain(name), name + " enabled by its boot snapshot");
                var changed = Activate(root.FullName, config);
                Check.That(changed.Resolve(InAlt(name)) == null, name + " disabled on next boot");
                foreach (var other in options.Keys)
                {
                    if (other != name)
                        Check.That(changed.Resolve(InAlt(other)) == InMain(other), name + " does not disable " + other);
                }

                Check.That(changed.Resolve(InAlt("ADDON.DAT")) == InMain("ADDON.DAT"), "upstream ADDON is unconditional");
                set(true);
            }

            config.IsEnabled = false;
            config.Cid = AltId;
            config.SyncHotbars = false;
            File.WriteAllText(InAlt("HOTBAR.DAT"), "original alt hotbars");
            string OpenAsAlt(string file) => active.Resolve(InAlt(file)) ?? InAlt(file);
            Check.That(File.ReadAllText(OpenAsAlt("HOTBAR.DAT")) == "main HOTBAR.DAT", "alt reads the main settings after staged edits");
            File.WriteAllText(OpenAsAlt("HOTBAR.DAT"), "edited while on alt");
            Check.That(File.ReadAllText(InMain("HOTBAR.DAT")) == "edited while on alt", "alt writes update the main settings");
            Check.That(File.ReadAllText(InAlt("HOTBAR.DAT")) == "original alt hotbars", "underlying alt file is preserved");
            Check.That(active.Resolve(InMain("HOTBAR.DAT")) == null, "source character keeps its native pointer");
            Check.That(active.Resolve(InAlt("hotbar.dat").Replace('/', '\\')) == InMain("HOTBAR.DAT"), "Windows separators and case");
            Check.That(active.Resolve(InAlt("HOTBAR.DAT").Replace('\\', '/')) == InMain("HOTBAR.DAT"), "game forward slash paths");

            foreach (var name in new[] { "GEARSET.DAT", "ITEMODR.DAT", "ITEMFDR.DAT", "UISAVE.DAT", "chat.log", "unknown.dat", "HOTBAR.DAT.bak" })
                Check.That(active.Resolve(InAlt(name)) == null, "unselected file " + name);
            foreach (var name in new[] { "prefixFFXIV_CHR1234567890ABCDEF", "FFXIV_CHR123", "FFXIV_CHR1234567890ABCDEG", "FFXIV_CHR0000000000000000" })
                Check.That(active.Resolve(Path.Combine(root.FullName, name, "HOTBAR.DAT")) == null, "invalid character " + name);
            Check.That(active.Resolve(Path.Combine(alt.FullName, "log", "HOTBAR.DAT")) == null, "nested character file");
            Check.That(active.Resolve(Path.Combine(tmp.FullName, alt.Name, "HOTBAR.DAT")) == null, "outside active root");
            Check.That(active.Resolve(Path.Combine(alt.Name, "HOTBAR.DAT")) == null, "relative game path");
            Check.That(active.Resolve(Path.Combine(root.FullName, "..", root.Name, alt.Name, "HOTBAR.DAT")) == null, "path traversal");

            config.IsEnabled = true;
            config.SyncHotbars = true;
            config.Cid = MainId;
            File.Delete(InMain("HOTBAR.DAT"));
            Check.That(active.Resolve(InAlt("HOTBAR.DAT")) == null, "deleted source file falls through for reads and writes");
            Check.That(active.FallbackStatus?.Contains("HOTBAR.DAT") == true && active.FallbackStatus.Contains("8."), "live fallback names the lost file and reports remaining count");
            var notice = active.FallbackStatus;
            var missingAtBoot = Activate(root.FullName, config);
            File.WriteAllText(InMain("HOTBAR.DAT"), "later");
            Check.That(active.Resolve(InAlt("HOTBAR.DAT")) == null, "restored file cannot re-enable a live route");
            Check.That(missingAtBoot.Resolve(InAlt("HOTBAR.DAT")) == null, "late-created file waits until restart");
            Check.That(Activate(root.FullName, config).Resolve(InAlt("HOTBAR.DAT")) == InMain("HOTBAR.DAT"), "new boot uses restored file");
            File.WriteAllText(InMain("MACRO.DAT"), "");
            File.Delete(InMain("GS.DAT"));
            Directory.CreateDirectory(InMain("GS.DAT"));
            Check.That(active.FallbackStatus == notice, "restoring a file cannot silently clear the live warning");
            System.Threading.Tasks.Parallel.For(0, 100, i => active.Resolve(InAlt(i % 2 == 0 ? "MACRO.DAT" : "GS.DAT")));
            Check.That(active.FallbackStatus?.Contains("6.") == true && active.FallbackStatus.Contains("MACRO.DAT") && active.FallbackStatus.Contains("GS.DAT"), "simultaneous losses accumulate in one warning");
            var invalid = Activate(root.FullName, config);
            Check.That(invalid.Resolve(InAlt("MACRO.DAT")) == null, "empty DAT skipped");
            Check.That(invalid.Resolve(InAlt("GS.DAT")) == null, "directory named DAT skipped");
            Check.That(invalid.Resolve(InAlt("KEYBIND.DAT")) == InMain("KEYBIND.DAT"), "other valid settings still route");

            // A redirect may never resolve through a replaced source folder or file.
            CheckLinks(tmp, main, alt, config);
        }
        finally
        {
            tmp.Delete(true);
        }
    }

    private static RoutingSnapshot Activate(string root, CharacterSyncConfig config)
    {
        if (!RoutingSnapshot.TryCreate(root, config, out var snapshot, out var reason))
            throw new InvalidOperationException(reason);
        return snapshot;
    }

    private static void CheckLinks(DirectoryInfo tmp, DirectoryInfo main, DirectoryInfo alt, CharacterSyncConfig config)
    {
        var actualFile = Path.Combine(main.FullName, "HOTBAR.DAT");
        var requested = Path.Combine(alt.FullName, "HOTBAR.DAT");
        var outside = tmp.CreateSubdirectory("outside");
        var outsideFile = Path.Combine(outside.FullName, "HOTBAR.DAT");
        File.WriteAllText(outsideFile, "outside");
        var root = main.Parent!.FullName;
        var active = Activate(root, config);
        File.Delete(actualFile);
        try
        {
            File.CreateSymbolicLink(actualFile, outsideFile);
        }
        catch (Exception ex) when (OperatingSystem.IsWindows() && (ex is UnauthorizedAccessException or IOException))
        {
            Console.WriteLine("Skipped symbolic-link checks because Windows did not grant link creation.");
            return;
        }

        Check.That(active.Resolve(requested) == null, "replaced source file cannot redirect through a link");
        Check.That(Activate(root, config).Resolve(requested) == null, "linked file excluded at boot");
        File.Delete(actualFile);
        File.WriteAllText(actualFile, "main");
        active = Activate(root, config);
        Directory.Move(main.FullName, main.FullName + ".saved");
        Directory.CreateSymbolicLink(main.FullName, outside.FullName);
        Check.That(active.Resolve(requested) == null, "replaced source folder cannot redirect through a link");
        Check.That(!RoutingSnapshot.TryCreate(root, config, out _, out _), "linked source folder cannot activate");
    }
}
