using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Plugins;
using ICities;
using CitiesHarmony.API;
using MoreVehiclesRenew2.Compat;
using MoreVehiclesRenew2.Diagnostics;
using MoreVehiclesRenew2.Patches;
using MoreVehiclesRenew2.Patching;
using MoreVehiclesRenew2.Utils;

namespace MoreVehiclesRenew2
{
    public sealed class MoreVehiclesRenew2Mod : LoadingExtensionBase, IUserMod
    {
        private MethodPatcher patcher;
        private bool isPatched = false;

        public string Name => $"{Constants.ModName} v{Constants.ModVersion}";
        public string Description => "65K Active / 131K Total Vehicles + Third-Party 64K Buffer Sync (TM:PE, IPT), Dummy Traffic Throttle, Emergency Reclaimer & Smart Logistics. By NgocDuy.";

        public void OnEnabled()
        {
            if (Compatibility.AreAnyIncompatibleModsActive())
            {
                Log.Info("More Vehicles Renew 2 cannot be started because incompatible mods were detected.");
                return;
            }

            HarmonyHelper.DoOnHarmonyReady(() =>
            {
                EnableMod();
            });
        }

        private void EnableMod()
        {
            if (isPatched)
            {
                return;
            }

            // Automatically suppress and deactivate conflicting legacy More Vehicles mods
            Compatibility.AutoDeactivateLegacyMods(this);

            Log.Info("More Vehicles Renew 2 is enabling...");

            IPatch[] array = new IPatch[]
            {
                BuildingPatch.RemoveOwnVehicle,
                BuildingPatch.IsOwnVehicle,
                BuildingPatch.RemoveGuestVehicle,
                BuildingPatch.IsGuestVehicle,
                CinematicCameraControllerPatch.GetRandomVehicle,
                CinematicCameraControllerPatch.GetVehicleWithName,
                CinematicCameraControllerPatch.GetNearestVehicle,
                EventManagerPatch.InvalidatePathsOnClosedRoads,
                OutsideConnectionAIPatch.DummyTrafficProbability,
                PathVisualizerPatch.AddPathsImpl,
                ResidentAIPatch.DoRandomMove,
                TouristAIPatch.DoRandomMove,
                VehicleManagerPatch.DataDeserialize,
                VehicleManagerPatch.DataSerialize,
                VehicleManagerPatch.DataAfterDeserialize,
                VehicleManagerPatch.UpdateData,
                VehicleManagerPatch.AirlineModified,
                VehicleManagerPatch.SimulationStepImpl,
                VehiclePatch.GetTargetFrame,
                VehicleLinkedListPatch.EndRenderingImpl,
                VehicleLinkedListPatch.PlayAudioImpl,
                VehicleLinkedListPatch.ReleaseVehicleImplementation,
                // Breakthrough 3: Emergency Vehicle Slot Reclaimer
                MoreVehiclesRenew2.Breakthroughs.EmergencySlotReclaimer.CreateVehiclePatch
            };

            patcher = new MethodPatcher(Constants.HarmonyId, array);
            HashSet<IPatch> applied = patcher.Apply();

            if (applied.Count == array.Length)
            {
                isPatched = true;
                Log.Info("More Vehicles Renew 2 successfully applied all " + applied.Count + "/" + array.Length + " patches.");
                Singleton<PluginManager>.instance.eventPluginsChanged += ModsChanged;
                VehicleManagerCustomizer.Customize();
                ThirdPartyVehicleCompat.ApplyAll();
            }
            else
            {
                Log.Error("More Vehicles Renew 2 failed to apply all patches: " + applied.Count + "/" + array.Length + " applied.");
                patcher.Revert();
                patcher = null;
                isPatched = false;
            }
        }

        public void OnDisabled()
        {
            if (patcher == null && !isPatched)
            {
                return;
            }

            try
            {
                Singleton<PluginManager>.instance.eventPluginsChanged -= ModsChanged;
                ThirdPartyVehicleCompat.Revert();
                if (patcher != null)
                {
                    patcher.Revert();
                    Log.Info("More Vehicles Renew 2 Harmony patches have been reverted.");
                }
                VehicleManagerCustomizer.Revert();
            }
            finally
            {
                patcher = null;
                isPatched = false;
                Log.Info("More Vehicles Renew 2 has been disabled.");
            }
        }

        public override void OnLevelLoaded(LoadMode mode)
        {
            if (patcher == null || (mode != LoadMode.LoadGame && mode != LoadMode.NewGame && mode != LoadMode.NewGameFromScenario))
            {
                return;
            }

            // Ensure no legacy vehicle mods are running
            Compatibility.AutoDeactivateLegacyMods(this);

            // Re-apply vehicle manager customization if needed
            if (Singleton<VehicleManager>.instance.m_vehicles.m_buffer.Length != Constants.ModdedMaxVehicleCount)
            {
                Log.Info("More Vehicles Renew 2 is re-applying vehicle manager customization after level load.");
                VehicleManagerCustomizer.Customize();
            }

            SimulationMetaData metaData = Singleton<SimulationManager>.instance.m_metaData;
            if (metaData != null)
            {
                lock (metaData)
                {
                    if (metaData.m_modOverride == null)
                    {
                        metaData.m_modOverride = new Dictionary<string, bool>();
                    }
                    // Stamp all 4 keys (More Vehicles, More Vehicles Renew, More Vehicles Renewed, More Vehicles Renew 2) for 100% bidirectional cross-mod compatibility
                    metaData.m_modOverride[Constants.MetadataModNameLegacy] = true;
                    metaData.m_modOverride[Constants.MetadataModNameRenew] = true;
                    metaData.m_modOverride[Constants.MetadataModNameRenew2] = true;
                    metaData.m_modOverride[Constants.MetadataModNameRenewed] = true;
                    Log.Info("More Vehicles Renew 2 recorded mod overrides for More Vehicles, Renew, and Renew 2 in SimulationMetaData.");
                }
            }

            // Breakthrough 4: Apply Smart Logistics Multiplier (2x freight & service vehicle capacity)
            MoreVehiclesRenew2.Breakthroughs.SmartLogisticsMultiplier.ApplyLogisticsBoost();

            // Flex third-party mod runtime buffers (TM:PE, IPT2, TransferManagerCE, RealTime, etc.)
            ThirdPartyVehicleCompat.ApplyAll();
            ThirdPartyVehicleCompat.EnsureRuntimeBuffers();
            VehicleCensusProfiler.LogCensus("OnLevelLoaded");
        }

        private void ModsChanged()
        {
            if (Compatibility.AreAnyIncompatibleModsActive())
            {
                Log.Info("More Vehicles Renew 2 detected incompatible mods enabled; disabling...");
                OnDisabled();
                return;
            }

            Compatibility.AutoDeactivateLegacyMods(this);
            ThirdPartyVehicleCompat.ApplyAll();
        }
    }
}
