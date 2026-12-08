using System;
using System.Collections.Generic;
using System.Linq;
using ColossalFramework;
using ColossalFramework.PlatformServices;
using ColossalFramework.Plugins;
using ICities;

namespace MoreVehiclesRenew2.Utils
{
    internal static class Compatibility
    {
        // Incompatible mods that break vehicle tracking
        private static readonly ulong[] IncompatibleModIds = new ulong[]
        {
            583429740uL // Very old broken Traffic Manager: President Edition
        };

        // Old More Vehicles variants that shouldn't run concurrently
        public static readonly ulong[] LegacyMoreVehiclesIds = new ulong[]
        {
            1764208250uL, // Original More Vehicles (dymanoid)
            2933830206uL, // More Vehicles Renewed (t1a2l)
            3684679695uL, // More Vehicles Renewed re-upload
            3811805425uL  // More Vehicles Renewed alternate upload
        };

        public static bool AreAnyIncompatibleModsActive()
        {
            HashSet<ulong> activeMods = new HashSet<ulong>();
            foreach (PluginManager.PluginInfo p in Singleton<PluginManager>.instance.GetPluginsInfo())
            {
                if (p.isEnabled)
                {
                    activeMods.Add(p.publishedFileID.AsUInt64);
                }
            }
            return IncompatibleModIds.Any(id => activeMods.Contains(id));
        }

        private static bool IsConflictingVehiclePlugin(PluginManager.PluginInfo p, IUserMod selfMod)
        {
            if (p == null || p.userModInstance == selfMod)
            {
                return false;
            }
            ulong id = p.publishedFileID.AsUInt64;
            if (LegacyMoreVehiclesIds.Contains(id))
            {
                return true;
            }
            if (!string.IsNullOrEmpty(p.name) &&
                p.name.IndexOf("morevehicles", StringComparison.OrdinalIgnoreCase) >= 0 &&
                p.name.IndexOf("Renew 2", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return true;
            }
            if (p.userModInstance is IUserMod userMod)
            {
                string typeName = userMod.GetType().FullName ?? "";
                string modName = userMod.Name ?? "";
                if (!typeName.StartsWith("MoreVehiclesRenew2.", StringComparison.Ordinal) &&
                    (modName.IndexOf("More Vehicles", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     typeName.IndexOf("MoreVehicles", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return true;
                }
            }
            return false;
        }

        public static List<string> GetActiveConflictingVehicleMods(IUserMod selfMod)
        {
            List<string> conflicts = new List<string>();
            foreach (PluginManager.PluginInfo p in Singleton<PluginManager>.instance.GetPluginsInfo())
            {
                if (p.isEnabled && IsConflictingVehiclePlugin(p, selfMod))
                {
                    ulong id = p.publishedFileID.AsUInt64;
                    conflicts.Add(id != 0 ? (p.name + " (Workshop ID: " + id + ")") : p.name);
                }
            }
            return conflicts;
        }

        /// <summary>
        /// Automatically disables any active legacy More Vehicles mods so that switching
        /// to More Vehicles Renew 2 requires zero manual uninstallation and causes no crashes.
        /// </summary>
        public static void AutoDeactivateLegacyMods(IUserMod selfMod)
        {
            try
            {
                foreach (PluginManager.PluginInfo p in Singleton<PluginManager>.instance.GetPluginsInfo())
                {
                    if (p.isEnabled && IsConflictingVehiclePlugin(p, selfMod))
                    {
                        ulong id = p.publishedFileID.AsUInt64;
                        p.isEnabled = false;
                        Log.Info($"[Compatibility] Automatically deactivated legacy conflicting mod '{p.name}' (ID: {id}) to ensure seamless transition to More Vehicles Renew 2.");
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[Compatibility] AutoDeactivateLegacyMods warning: " + ex.Message);
            }
        }
    }
}
