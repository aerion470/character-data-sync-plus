using System;

using Dalamud.Hooking;

using FFXIVClientStructs.FFXIV.Client.System.File;

namespace Dalamud.CharacterSync
{
    /// <summary>
    /// Owns the FileInterface.OpenFile hook for the boot-time routing snapshot.
    /// </summary>
    internal sealed unsafe class FileRoutingHook : IDisposable
    {
        private readonly Hook<FileInterface.Delegates.OpenFile> hook;
        private volatile RoutingSnapshot? routing;

        private FileRoutingHook(nint address, RoutingSnapshot routing)
        {
            this.routing = routing;
            this.hook = Service.Interop.HookFromAddress<FileInterface.Delegates.OpenFile>(address, this.OpenFileDetour);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            this.routing = null;
            this.hook.Dispose();
        }

        /// <summary>
        /// Resolves and enables the client function using the current Dalamud interop definitions.
        /// </summary>
        /// <param name="routing">Validated boot configuration.</param>
        /// <returns>The active hook.</returns>
        internal static IDisposable Activate(RoutingSnapshot routing)
        {
            var address = FileInterface.Addresses.OpenFile.Value;
            var scanner = Service.Scanner;
            // TextSectionBase can point to Dalamud's scan copy. Hooks must target the live game's code.
            var textStart = scanner.Module.BaseAddress.ToInt64() + scanner.TextSectionOffset;
            if (address == 0 || address.ToInt64() < textStart || address.ToInt64() - textStart >= scanner.TextSectionSize)
            {
                throw new InvalidOperationException("FFXIVClientStructs could not resolve FileInterface.OpenFile inside the game code section.");
            }

            var owner = new FileRoutingHook(address, routing);
            try
            {
                owner.hook.Enable();
                return owner;
            }
            catch
            {
                owner.Dispose();
                throw;
            }
        }

        private byte OpenFileDetour(FileInterface* file, char* widePath, OpenFileMode mode)
        {
            string? replacement = null;
            try
            {
                var snapshot = this.routing;
                if (widePath != null && snapshot != null)
                {
                    replacement = snapshot.Resolve(System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(widePath));
                }
            }
            catch (Exception ex)
            {
                Service.PluginLog.Error(ex, "Could not route a character setting. Using the original path.");
            }

            // Both reads and writes use the same path and original mode. Never edit the caller's buffer.
            fixed (char* pinned = replacement)
            {
                return this.hook.OriginalDisposeSafe(file, pinned == null ? widePath : pinned, mode);
            }
        }
    }
}
