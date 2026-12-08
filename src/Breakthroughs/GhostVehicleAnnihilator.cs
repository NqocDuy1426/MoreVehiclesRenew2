using System;
using System.Collections.Generic;
using System.Reflection;
using ColossalFramework;
using HarmonyLib;
using MoreVehiclesRenew2.Patching;
using MoreVehiclesRenew2.Utils;
using UnityEngine;

namespace MoreVehiclesRenew2.Breakthroughs
{
    /// <summary>
    /// Breakthrough 1: Ghost & Invisible Vehicle Annihilator
    /// Instantly dissolves invisible vehicles (missing or corrupted prefabs/AI),
    /// orphaned trailers, vehicles stranded on bulldozed roads, and permanent deadlocks
    /// to completely eliminate phantom roadblocks and restore crystal-clear traffic routes.
    /// </summary>
    internal static class GhostVehicleAnnihilator
    {
        private const int MaxUnspawnedCargoQueuePerStation = 8;
        private const byte GhostPlaneStallCycleThreshold = 12;   // 12 * 16 = 192 frames (~3s)
        private const byte UnspawnedCargoStallCycleThreshold = 150; // 150 * 16 = 2,400 frames (~40s)
        private static readonly byte[] s_unspawnedStallCycles = new byte[Constants.ModdedMaxVehicleCount];

        /// <summary>
        /// Airports DLC PassengerPlaneAI.SetAirline repurposes Emergency1|Emergency2|WaitingCargo
        /// (0x40|0x80|0x20000) as a 3-bit airline livery ID, not emergency sirens.
        /// Exclude AircraftAI here so stuck passenger planes are never misclassified as ambulances/firetrucks.
        /// </summary>
        internal static bool IsRealEmergencyVehicle(VehicleInfo info, Vehicle.Flags flags)
        {
            if ((flags & (Vehicle.Flags.Emergency1 | Vehicle.Flags.Emergency2)) == 0)
            {
                return false;
            }
            if (info == null || info.m_vehicleAI == null)
            {
                return false;
            }
            return !(info.m_vehicleAI is PassengerPlaneAI || info.m_vehicleAI is CargoPlaneAI);
        }

        internal static bool HasCitizenEnteringVehicle(ushort leaderID, Vehicle[] vehicles, CitizenManager cm)
        {
            if (cm == null || cm.m_units == null || cm.m_citizens == null || cm.m_instances == null)
            {
                return false;
            }
            CitizenUnit[] units = cm.m_units.m_buffer;
            Citizen[] citizens = cm.m_citizens.m_buffer;
            CitizenInstance[] instances = cm.m_instances.m_buffer;
            if (units == null || citizens == null || instances == null)
            {
                return false;
            }

            ushort cur = leaderID;
            int vehGuard = 0;
            while (cur != 0 && cur < vehicles.Length && vehGuard++ < 32)
            {
                uint u = vehicles[cur].m_citizenUnits;
                int unitGuard = 0;
                while (u != 0 && u < units.Length && unitGuard++ < 256)
                {
                    CitizenUnit cu = units[u];
                    for (int k = 0; k < 5; k++)
                    {
                        uint cid = cu.GetCitizen(k);
                        if (cid != 0 && cid < citizens.Length)
                        {
                            ushort ci = citizens[cid].m_instance;
                            if (ci != 0 && ci < instances.Length &&
                                (instances[ci].m_flags & CitizenInstance.Flags.EnteringVehicle) != 0)
                            {
                                return true;
                            }
                        }
                    }
                    u = cu.m_nextUnit;
                }
                cur = vehicles[cur].m_trailingVehicle;
            }
            return false;
        }

        private static bool IsCargoLineHaulAI(VehicleAI ai)
        {
            return ai is CargoTrainAI || ai is CargoShipAI || ai is CargoPlaneAI;
        }

        /// <summary>
        /// Purges two chronic unspawned vehicle leaks on save load:
        /// 1. PassengerPlaneAI immortal ghosts caused by SetAirline setting WaitingCargo (131072), which tricks
        ///    vanilla AircraftAI.SimulationStep into skipping ReleaseVehicle after Unspawn/PathFailed.
        /// 2. Deadlocked unspawned cargo station queues (> 8 waiting leaders per station or orphaned source)
        ///    holding tens of thousands of nested CargoTrucks and CitizenUnits.
        /// </summary>
        public static void CleanupStaleUnspawnedOnLoad(VehicleManager vm)
        {
            try
            {
                BuildingManager bm = Singleton<BuildingManager>.instance;
                CitizenManager cm = Singleton<CitizenManager>.instance;
                if (vm == null || vm.m_vehicles == null || vm.m_vehicles.m_buffer == null || bm == null || bm.m_buildings == null)
                {
                    return;
                }

                Array.Clear(s_unspawnedStallCycles, 0, s_unspawnedStallCycles.Length);

                Vehicle[] vehicles = vm.m_vehicles.m_buffer;
                Building[] buildings = bm.m_buildings.m_buffer;
                var perStationCargoCount = new Dictionary<ushort, int>();
                int purgedGhostPlanes = 0;
                int purgedCargoBacklog = 0;

                for (int i = 1; i < vehicles.Length; i++)
                {
                    Vehicle.Flags flags = vehicles[i].m_flags;
                    if ((flags & (Vehicle.Flags.Created | Vehicle.Flags.Deleted)) != Vehicle.Flags.Created)
                    {
                        continue;
                    }
                    if (vehicles[i].m_leadingVehicle != 0 || vehicles[i].m_cargoParent != 0)
                    {
                        continue;
                    }
                    if ((flags & (Vehicle.Flags.Spawned | Vehicle.Flags.WaitingPath)) != 0)
                    {
                        continue;
                    }

                    VehicleInfo info = vehicles[i].Info;
                    if (info == null || info.m_vehicleAI == null)
                    {
                        continue;
                    }

                    // 1. Airports DLC SetAirline WaitingCargo immortal ghost planes
                    if (info.m_vehicleAI is PassengerPlaneAI && vehicles[i].m_path == 0 && (flags & Vehicle.Flags.WaitingSpace) == 0)
                    {
                        if (!HasCitizenEnteringVehicle((ushort)i, vehicles, cm))
                        {
                            vm.ReleaseVehicle((ushort)i);
                            purgedGhostPlanes++;
                        }
                        continue;
                    }

                    // 2. Excess unspawned cargo train/ship/plane backlog queued at depots/stations
                    // Note: Queued cargo trains/ships waiting to spawn already have m_path != 0 once pathfind completes.
                    if (IsCargoLineHaulAI(info.m_vehicleAI) &&
                        (flags & (Vehicle.Flags.WaitingSpace | Vehicle.Flags.WaitingCargo | Vehicle.Flags.WaitingLoading)) != 0)
                    {
                        ushort src = vehicles[i].m_sourceBuilding;
                        bool validSrc = src != 0 && src < buildings.Length && (buildings[src].m_flags & Building.Flags.Created) != 0;
                        if (!validSrc)
                        {
                            vm.ReleaseVehicle((ushort)i);
                            purgedCargoBacklog++;
                            continue;
                        }

                        int queued;
                        perStationCargoCount.TryGetValue(src, out queued);
                        queued++;
                        perStationCargoCount[src] = queued;
                        if (queued > MaxUnspawnedCargoQueuePerStation)
                        {
                            vm.ReleaseVehicle((ushort)i);
                            purgedCargoBacklog++;
                        }
                    }
                }

                // 3. Clean up any orphaned unspawned nested cargo whose parent vehicle no longer exists
                int purgedOrphanNested = 0;
                for (int i = 1; i < vehicles.Length; i++)
                {
                    Vehicle.Flags flags = vehicles[i].m_flags;
                    if ((flags & (Vehicle.Flags.Created | Vehicle.Flags.Deleted | Vehicle.Flags.Spawned)) != Vehicle.Flags.Created)
                    {
                        continue;
                    }
                    ushort parent = vehicles[i].m_cargoParent;
                    if (parent != 0 && (parent >= vehicles.Length || (vehicles[parent].m_flags & Vehicle.Flags.Created) == 0))
                    {
                        vm.ReleaseVehicle((ushort)i);
                        purgedOrphanNested++;
                    }
                }

                if (purgedGhostPlanes > 0 || purgedCargoBacklog > 0 || purgedOrphanNested > 0)
                {
                    Log.Info($"[SaveLoadSanitizer] Purged {purgedGhostPlanes} unspawned ghost passenger planes, {purgedCargoBacklog} excess unspawned cargo station backlog leaders, and {purgedOrphanNested} orphaned nested cargo.");
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[SaveLoadSanitizer] CleanupStaleUnspawnedOnLoad warning: " + ex.Message);
            }
        }

        /// <summary>
        /// Called from VehicleManager.SimulationStepImpl on the slice of 4,096 vehicles being simulated.
        /// Cycles through all 65,536 vehicle slots every 16 frames.
        /// </summary>
        public static void InspectAndCleanFrameSlice(int startVehicle, int endVehicle)
        {
            try
            {
                VehicleManager vm = Singleton<VehicleManager>.instance;
                NetManager nm = Singleton<NetManager>.instance;
                PathManager pm = Singleton<PathManager>.instance;
                BuildingManager bm = Singleton<BuildingManager>.instance;
                if (vm == null || nm == null || pm == null || bm == null) return;

                Vehicle[] vehicles = vm.m_vehicles.m_buffer;
                CitizenManager cm = Singleton<CitizenManager>.instance;
                int max = Math.Min(endVehicle, vehicles.Length);

                for (int i = startVehicle; i < max; i++)
                {
                    if (i == 0) continue;
                    Vehicle.Flags flags = vehicles[i].m_flags;
                    if ((flags & (Vehicle.Flags.Created | Vehicle.Flags.Deleted)) != Vehicle.Flags.Created)
                    {
                        s_unspawnedStallCycles[i] = 0;
                        continue;
                    }

                    // 1. INVISIBLE VEHICLE ANNIHILATION: Missing or corrupted prefab / AI
                    // When Info is null, the vehicle cannot render a 3D mesh (100% invisible)
                    // and its AI never runs to move it, permanently blocking all traffic behind it!
                    VehicleInfo info = vehicles[i].Info;
                    if (info == null || info.m_prefabDataIndex < 0 || info.m_vehicleAI == null)
                    {
                        s_unspawnedStallCycles[i] = 0;
                        vm.ReleaseVehicle((ushort)i);
                        continue;
                    }

                    // 2. ORPHANED TRAILER ANNIHILATION
                    // If a trailer's leader is destroyed or nonexistent, it sits paralyzed forever.
                    if (vehicles[i].m_leadingVehicle != 0)
                    {
                        s_unspawnedStallCycles[i] = 0;
                        ushort leader = vehicles[i].m_leadingVehicle;
                        if (leader >= vehicles.Length || (vehicles[leader].m_flags & Vehicle.Flags.Created) == 0)
                        {
                            vm.ReleaseVehicle((ushort)i);
                            continue;
                        }
                        // Valid trailers are governed by their leader
                        continue;
                    }

                    // 2b. UNSPAWNED STALL CLEANUP (Airports SetAirline ghost planes & chronic cargo station queues)
                    // Advances when unspawned, not nested in another vehicle, and not waiting for a path.
                    uint path = vehicles[i].m_path;
                    if (vehicles[i].m_cargoParent == 0 &&
                        (flags & (Vehicle.Flags.Spawned | Vehicle.Flags.WaitingPath)) == 0)
                    {
                        if (info.m_vehicleAI is PassengerPlaneAI && path == 0 && (flags & Vehicle.Flags.WaitingSpace) == 0)
                        {
                            if (s_unspawnedStallCycles[i] < 255) s_unspawnedStallCycles[i]++;
                            if (s_unspawnedStallCycles[i] >= GhostPlaneStallCycleThreshold &&
                                !HasCitizenEnteringVehicle((ushort)i, vehicles, cm))
                            {
                                s_unspawnedStallCycles[i] = 0;
                                vm.ReleaseVehicle((ushort)i);
                                continue;
                            }
                        }
                        else if (IsCargoLineHaulAI(info.m_vehicleAI) &&
                                 (flags & (Vehicle.Flags.WaitingSpace | Vehicle.Flags.WaitingCargo | Vehicle.Flags.WaitingLoading)) != 0)
                        {
                            if (s_unspawnedStallCycles[i] < 255) s_unspawnedStallCycles[i]++;
                            if (s_unspawnedStallCycles[i] >= UnspawnedCargoStallCycleThreshold)
                            {
                                s_unspawnedStallCycles[i] = 0;
                                vm.ReleaseVehicle((ushort)i);
                                continue;
                            }
                        }
                        else
                        {
                            s_unspawnedStallCycles[i] = 0;
                        }
                    }
                    else
                    {
                        s_unspawnedStallCycles[i] = 0;
                    }

                    // 3. DESTROYED ROAD SEGMENT DETECTION
                    // Require actual deadlock (m_blockCounter >= 40 && zero velocity) before releasing vehicles whose path
                    // references a non-Created segment, so road upgrades/edits never wipe active moving traffic before repath.
                    if (path != 0 &&
                        vehicles[i].m_blockCounter >= 40 &&
                        vehicles[i].GetLastFrameVelocity().sqrMagnitude < 0.0001f &&
                        !IsRealEmergencyVehicle(info, flags) &&
                        !(info.m_vehicleAI is TrainAI || info.m_vehicleAI is AircraftAI || info.m_vehicleAI is ShipAI || info.m_vehicleAI is TramBaseAI) &&
                        pm.m_pathUnits != null && pm.m_pathUnits.m_buffer != null && path < (uint)pm.m_pathUnits.m_buffer.Length)
                    {
                        int posIdx = vehicles[i].m_pathPositionIndex >> 1;
                        if (posIdx >= 0 && posIdx < pm.m_pathUnits.m_buffer[path].m_positionCount)
                        {
                            ushort segment = pm.m_pathUnits.m_buffer[path].GetPosition(posIdx).m_segment;
                            if (segment > 0 && segment < nm.m_segments.m_buffer.Length &&
                                (nm.m_segments.m_buffer[segment].m_flags & NetSegment.Flags.Created) == 0)
                            {
                                s_unspawnedStallCycles[i] = 0;
                                vm.ReleaseVehicle((ushort)i);
                                continue;
                            }
                        }
                    }

                    // 4. PERMANENT DEADLOCK / STALLED ROADBLOCK CLEARING
                    // Detect vehicles stuck for >= 80 frames with zero velocity
                    if (vehicles[i].m_blockCounter >= 80 && vehicles[i].GetLastFrameVelocity().sqrMagnitude < 0.0001f)
                    {
                        // Protect active emergency vehicles with sirens blaring (excludes Airports SetAirline planes)
                        if (IsRealEmergencyVehicle(info, flags))
                        {
                            continue;
                        }

                        // Protect public transport, trains, aircraft, ships from being despawned
                        if (info.m_vehicleAI is TrainAI || info.m_vehicleAI is AircraftAI || info.m_vehicleAI is ShipAI || info.m_vehicleAI is TramBaseAI)
                        {
                            continue;
                        }

                        // Check if destination building is destroyed or non-existent
                        ushort target = vehicles[i].m_targetBuilding;
                        if (target != 0 && target < bm.m_buildings.m_buffer.Length &&
                            (bm.m_buildings.m_buffer[target].m_flags & Building.Flags.Created) == 0)
                        {
                            vm.ReleaseVehicle((ushort)i);
                            continue;
                        }

                        // Check if vehicle has no path and cannot spawn / pathfind
                        if (path == 0 && (flags & Vehicle.Flags.WaitingPath) == 0)
                        {
                            vm.ReleaseVehicle((ushort)i);
                            continue;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("InspectAndCleanFrameSlice error: " + ex.Message);
            }
        }
    }
}
