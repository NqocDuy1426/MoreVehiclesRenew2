using System;
using System.Collections.Generic;
using MoreVehiclesRenew2.Utils;

namespace MoreVehiclesRenew2.Breakthroughs
{
    /// <summary>
    /// Breakthrough 4: Smart Logistics Multiplier
    /// Safely doubles freight and municipal service vehicle payload capacities
    /// (CargoTrucks, GarbageTrucks, Hearses, PostVans) within 16-bit transfer buffers.
    /// Halves the number of service/cargo vehicles needed on city roads without exceeding ushort limits.
    /// </summary>
    internal static class SmartLogisticsMultiplier
    {
        private static readonly HashSet<int> boostedPrefabIds = new HashSet<int>();

        public static void ApplyLogisticsBoost()
        {
            try
            {
                int modifiedCount = 0;
                int prefabCount = PrefabCollection<VehicleInfo>.PrefabCount();

                for (uint i = 0; i < prefabCount; i++)
                {
                    VehicleInfo info = PrefabCollection<VehicleInfo>.GetPrefab(i);
                    if (info == null || info.m_vehicleAI == null)
                    {
                        continue;
                    }

                    int instanceId = info.GetInstanceID();
                    if (boostedPrefabIds.Contains(instanceId))
                    {
                        continue;
                    }

                    bool modified = false;
                    if (info.m_vehicleAI is CargoTruckAI cargoAI)
                    {
                        if (cargoAI.m_cargoCapacity > 0 && cargoAI.m_cargoCapacity < 50000)
                        {
                            cargoAI.m_cargoCapacity = Math.Min(cargoAI.m_cargoCapacity * 2, 60000);
                            modified = true;
                        }
                    }
                    else if (info.m_vehicleAI is GarbageTruckAI garbageAI)
                    {
                        if (garbageAI.m_cargoCapacity > 0 && garbageAI.m_cargoCapacity < 50000)
                        {
                            garbageAI.m_cargoCapacity = Math.Min(garbageAI.m_cargoCapacity * 2, 60000);
                            modified = true;
                        }
                    }
                    else if (info.m_vehicleAI is PostVanAI postAI)
                    {
                        if (postAI.m_mailCapacity > 0 && postAI.m_mailCapacity < 50000)
                        {
                            postAI.m_mailCapacity = Math.Min(postAI.m_mailCapacity * 2, 60000);
                            modified = true;
                        }
                    }
                    else if (info.m_vehicleAI is HearseAI hearseAI)
                    {
                        if (hearseAI.m_corpseCapacity > 0 && hearseAI.m_corpseCapacity < 30)
                        {
                            hearseAI.m_corpseCapacity = Math.Min(hearseAI.m_corpseCapacity * 2, 30);
                            modified = true;
                        }
                    }

                    if (modified)
                    {
                        boostedPrefabIds.Add(instanceId);
                        modifiedCount++;
                    }
                }

                Log.Info("SmartLogisticsMultiplier applied 2x capacity boost to " + modifiedCount + " vehicle prefabs (Freight, Garbage, Mail & Hearse).");
            }
            catch (Exception ex)
            {
                Log.Warning("SmartLogisticsMultiplier error: " + ex.Message);
            }
        }
    }
}
