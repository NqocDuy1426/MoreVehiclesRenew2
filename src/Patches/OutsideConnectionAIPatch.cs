using System;
using System.Collections.Generic;
using System.Reflection;
using ColossalFramework;
using HarmonyLib;
using MoreVehiclesRenew2.Patching;
using MoreVehiclesRenew2.Utils;

namespace MoreVehiclesRenew2.Patches
{
    internal static class OutsideConnectionAIPatch
    {
        private sealed class OutsideConnectionAI_DummyTrafficProbability : PatchBase
        {
            protected override MethodInfo GetMethod()
            {
                return typeof(OutsideConnectionAI).GetMethod("DummyTrafficProbability", BindingFlags.Static | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            }

            private static IEnumerable<CodeInstruction> Transform(IEnumerable<CodeInstruction> instructions)
            {
                return CodeProcessor.ReplaceOperands(instructions, Constants.VanillaMaxVehicleCount, Constants.ModdedMaxVehicleCount);
            }

            /// <summary>
            /// Dynamic Dummy Traffic Throttle: preserves 64K active slots for real city traffic
            /// by tapering pass-through outside traffic above 45K and halting it above 54K.
            /// </summary>
            private static void Postfix(ref int __result)
            {
                if (__result <= 0)
                {
                    return;
                }

                VehicleManager vm = Singleton<VehicleManager>.instance;
                if (vm == null)
                {
                    return;
                }

                int count = vm.m_vehicleCount;
                if (count >= Constants.DummyTrafficHardCap)
                {
                    __result = 0;
                    return;
                }

                if (count > Constants.DummyTrafficSoftCap)
                {
                    int span = Constants.DummyTrafficHardCap - Constants.DummyTrafficSoftCap;
                    int remaining = Constants.DummyTrafficHardCap - count;
                    __result = Math.Max(0, (__result * remaining) / span);
                }
            }
        }

        public static IPatch DummyTrafficProbability { get; } = new OutsideConnectionAI_DummyTrafficProbability();
    }
}
