using System;
using System.Reflection;
using ColossalFramework;
using ColossalFramework.Math;
using HarmonyLib;
using MoreVehiclesRenew2.Patching;
using MoreVehiclesRenew2.Utils;
using UnityEngine;

namespace MoreVehiclesRenew2.Breakthroughs
{
    /// <summary>
    /// Breakthrough 3: Emergency Slot Reclaimer
    /// Prevents city logistics from failing when approaching the 65,535 vehicle ceiling.
    /// If all slots are full, surgically frees 1 stagnant/deadlocked vehicle so that
    /// essential service/cargo vehicles can always spawn without dropping deliveries.
    /// </summary>
    internal static class EmergencySlotReclaimer
    {
        private static int searchCursor = 1;

        private sealed class VehicleManager_CreateVehicle : PatchBase
        {
            protected override MethodInfo GetMethod()
            {
                return typeof(VehicleManager).GetMethod(
                    "CreateVehicle",
                    BindingFlags.Instance | BindingFlags.Public,
                    null,
                    new Type[]
                    {
                        typeof(ushort).MakeByRefType(),
                        typeof(Randomizer).MakeByRefType(),
                        typeof(VehicleInfo),
                        typeof(Vector3),
                        typeof(TransferManager.TransferReason),
                        typeof(bool),
                        typeof(bool)
                    },
                    null);
            }

            private static void Prefix(VehicleManager __instance)
            {
                try
                {
                    int count = __instance.m_vehicleCount;
                    if (count >= Constants.EmergencyReclaimCriticalThreshold)
                    {
                        ReclaimStagnantSlot(__instance, critical: true);
                    }
                    else if (count >= Constants.EmergencyReclaimSoftThreshold)
                    {
                        ReclaimStagnantSlot(__instance, critical: false);
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning("EmergencySlotReclaimer Prefix warning: " + ex.Message);
                }
            }
        }

        private static bool IsProtectedRealTransit(VehicleInfo info, Vehicle.Flags flags)
        {
            if (GhostVehicleAnnihilator.IsRealEmergencyVehicle(info, flags))
            {
                return true;
            }
            if ((flags & Vehicle.Flags.DummyTraffic) != 0)
            {
                // Pass-through dummy traffic (even on rails/ships) is never essential city transit
                return false;
            }
            if (info == null || info.m_vehicleAI == null)
            {
                return false;
            }
            // Do not protect permanently unspawned Airports DLC SetAirline ghost planes (no path, no WaitingSpace)
            if (info.m_vehicleAI is PassengerPlaneAI &&
                (flags & (Vehicle.Flags.Spawned | Vehicle.Flags.WaitingPath | Vehicle.Flags.WaitingSpace)) == 0)
            {
                return false;
            }
            return info.m_vehicleAI is TrainAI ||
                   info.m_vehicleAI is AircraftAI ||
                   info.m_vehicleAI is ShipAI ||
                   info.m_vehicleAI is TramBaseAI ||
                   info.m_vehicleAI is BusAI ||
                   info.m_vehicleAI is TrolleybusAI ||
                   info.m_vehicleAI is FerryAI ||
                   info.m_vehicleAI is BlimpAI ||
                   info.m_vehicleAI is CableCarBaseAI ||
                   info.m_vehicleAI is PassengerHelicopterAI ||
                   info.m_vehicleAI is TaxiAI;
        }

        private static void ReclaimStagnantSlot(VehicleManager vm, bool critical = false)
        {
            Vehicle[] buffer = vm.m_vehicles.m_buffer;
            int total = buffer.Length;
            int maxScan = critical ? 4096 : 1024;
            int scanned = 0;
            ushort fallbackCandidate = 0;

            while (scanned < maxScan)
            {
                if (++searchCursor >= total)
                {
                    searchCursor = 1;
                }
                scanned++;

                ushort id = (ushort)searchCursor;
                Vehicle.Flags flags = buffer[id].m_flags;
                if ((flags & (Vehicle.Flags.Created | Vehicle.Flags.Deleted)) != Vehicle.Flags.Created)
                {
                    continue;
                }

                // Resolve leading locomotive/tractor cleanly before evaluating
                ushort leader = buffer[id].m_leadingVehicle != 0 ? buffer[id].GetFirstVehicle(id) : id;
                if (leader == 0 || leader >= total)
                {
                    leader = id;
                }
                Vehicle.Flags leaderFlags = buffer[leader].m_flags;
                if ((leaderFlags & (Vehicle.Flags.Created | Vehicle.Flags.Deleted)) != Vehicle.Flags.Created)
                {
                    continue;
                }

                // Priority 1: Broken/invisible vehicles or orphaned trailers
                VehicleInfo info = buffer[leader].Info;
                if (info == null || info.m_prefabDataIndex < 0 || info.m_vehicleAI == null)
                {
                    vm.ReleaseVehicle(leader);
                    return;
                }

                // Priority 2: Pass-through Dummy Traffic (reclaim immediately when >= 64,000)
                if ((leaderFlags & Vehicle.Flags.DummyTraffic) != 0)
                {
                    vm.ReleaseVehicle(leader);
                    return;
                }

                if (IsProtectedRealTransit(info, leaderFlags))
                {
                    continue;
                }

                bool isStagnantGhostPlane = info.m_vehicleAI is PassengerPlaneAI &&
                                            buffer[leader].m_cargoParent == 0 &&
                                            buffer[leader].m_path == 0 &&
                                            (leaderFlags & (Vehicle.Flags.Spawned | Vehicle.Flags.WaitingPath | Vehicle.Flags.WaitingSpace)) == 0;

                bool isStalledNoPath = buffer[leader].GetLastFrameVelocity().sqrMagnitude < 0.0001f &&
                                       buffer[leader].m_path == 0 &&
                                       (leaderFlags & Vehicle.Flags.WaitingPath) == 0;
                int blockThreshold = critical ? 120 : 200;

                if (buffer[leader].m_blockCounter >= blockThreshold || isStalledNoPath || isStagnantGhostPlane)
                {
                    vm.ReleaseVehicle(leader);
                    return;
                }

                // Track a stagnant private car as critical-tier fallback if full 65,535 buffer has no dummy/deadlock
                if (critical && fallbackCandidate == 0 && info.m_vehicleAI is PassengerCarAI && buffer[leader].m_blockCounter >= 40)
                {
                    fallbackCandidate = leader;
                }
            }

            if (critical && fallbackCandidate != 0)
            {
                vm.ReleaseVehicle(fallbackCandidate);
            }
        }

        public static IPatch CreateVehiclePatch { get; } = new VehicleManager_CreateVehicle();
    }
}
