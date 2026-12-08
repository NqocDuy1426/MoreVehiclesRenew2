using System;
using ColossalFramework;
using MoreVehiclesRenew2.Utils;
using UnityEngine;

namespace MoreVehiclesRenew2.Diagnostics
{
    /// <summary>
    /// Logs a concise breakdown of active vehicle pool usage on level load, threshold crossings,
    /// and periodic checkpoints so players can see exact fleet composition (including cargo sub-types).
    /// </summary>
    internal static class VehicleCensusProfiler
    {
        private static int lastThresholdReported = 0;
        private static int lastReportedCount = 0;
        private static float lastPeriodicReportTime = 0f;

        public static void ResetSession()
        {
            lastThresholdReported = 0;
            lastReportedCount = 0;
            lastPeriodicReportTime = 0f;
        }

        public static void CheckThresholds(VehicleManager vm)
        {
            if (vm == null) return;

            int count = vm.m_vehicleCount;
            int hitThreshold = 0;
            if (count >= 65000) hitThreshold = 65000;
            else if (count >= 64000) hitThreshold = 64000;
            else if (count >= 60000) hitThreshold = 60000;
            else if (count >= 50000) hitThreshold = 50000;

            float now = Time.realtimeSinceStartup;
            if (hitThreshold > lastThresholdReported)
            {
                lastThresholdReported = hitThreshold;
                LogCensus("Threshold-" + hitThreshold);
            }
            else if (lastReportedCount > 0 && Math.Abs(count - lastReportedCount) >= 2000 && now - lastPeriodicReportTime >= 15f)
            {
                LogCensus(count < lastReportedCount ? "Progress-Drop" : "Progress-Rise");
            }
            else if (count >= 40000 && now - lastPeriodicReportTime >= 60f && Math.Abs(count - lastReportedCount) >= 150)
            {
                LogCensus("Periodic-60s");
            }
        }

        public static void LogCensus(string trigger)
        {
            try
            {
                VehicleManager vm = Singleton<VehicleManager>.instance;
                if (vm == null || vm.m_vehicles == null || vm.m_vehicles.m_buffer == null)
                {
                    return;
                }

                Vehicle[] buffer = vm.m_vehicles.m_buffer;
                int created = 0, dummy = 0, privateCar = 0, service = 0, transit = 0, trailers = 0, ghosts = 0, blocked80 = 0;
                int cargoTruck = 0, cargoDrone = 0, cargoHub = 0, nestedCargo = 0;

                for (int i = 1; i < buffer.Length; i++)
                {
                    Vehicle.Flags flags = buffer[i].m_flags;
                    if ((flags & (Vehicle.Flags.Created | Vehicle.Flags.Deleted)) != Vehicle.Flags.Created)
                    {
                        continue;
                    }

                    created++;
                    if (buffer[i].m_blockCounter >= 80) blocked80++;
                    if (buffer[i].m_leadingVehicle != 0) trailers++;
                    if ((flags & Vehicle.Flags.DummyTraffic) != 0) dummy++;

                    VehicleInfo info = buffer[i].Info;
                    if (info == null || info.m_vehicleAI == null)
                    {
                        ghosts++;
                        continue;
                    }

                    VehicleAI ai = info.m_vehicleAI;
                    if (ai is PassengerCarAI)
                    {
                        privateCar++;
                    }
                    else if (ai is CargoTruckAI)
                    {
                        if (buffer[i].m_cargoParent != 0)
                        {
                            nestedCargo++;
                        }
                        else if (ai.GetType().Name == "CargoDroneAI")
                        {
                            cargoDrone++;
                        }
                        else
                        {
                            cargoTruck++;
                        }
                    }
                    else if (ai is CargoTrainAI || ai is CargoShipAI || ai is CargoPlaneAI)
                    {
                        cargoHub++;
                    }
                    else if (ai is BusAI || ai is TramBaseAI || ai is PassengerTrainAI ||
                             ai is PassengerShipAI || ai is PassengerPlaneAI || ai is FerryAI ||
                             ai is BlimpAI || ai is PassengerHelicopterAI || ai is CableCarBaseAI ||
                             ai is TrolleybusAI || ai is TaxiAI)
                    {
                        transit++;
                    }
                    else
                    {
                        service++;
                    }
                }

                lastReportedCount = vm.m_vehicleCount;
                lastPeriodicReportTime = Time.realtimeSinceStartup;
                if (lastReportedCount >= 65000 && lastThresholdReported < 65000) lastThresholdReported = 65000;

                int cargoTotal = cargoTruck + cargoDrone + cargoHub + nestedCargo;
                Log.Info($"[VehicleCensus:{trigger}] Active={created}/{buffer.Length} (m_vehicleCount={vm.m_vehicleCount}), Parked={vm.m_parkedCount}/{vm.m_parkedVehicles.m_buffer.Length} | Cargo={cargoTotal} (Truck={cargoTruck}, Drone={cargoDrone}, RailSeaAir={cargoHub}, Nested={nestedCargo}), Transit={transit}, Service={service}, PrivateCar={privateCar}, Dummy={dummy}, Trailers={trailers}, Blocked80+={blocked80}, Ghosts={ghosts}.");
            }
            catch (Exception ex)
            {
                Log.Warning("[VehicleCensus] Error: " + ex.Message);
            }
        }
    }
}
