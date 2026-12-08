using System;
using System.Reflection;
using MoreVehiclesRenew2.Utils;

namespace MoreVehiclesRenew2.Compat
{
    /// <summary>
    /// Ensures third-party mods' static/runtime vehicle lookup buffers match the 65,536 capacity.
    /// Non-invasive buffer sizing only — does NOT Harmony-patch any Vehicle AI (vanilla or modded).
    /// </summary>
    internal static class ThirdPartyVehicleCompat
    {
        public static void ApplyAll()
        {
            EnsureRuntimeBuffers();
        }

        public static void EnsureRuntimeBuffers()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = asm.GetName().Name;
                if (name == "TrafficManager")
                {
                    EnsureTMPEExtVehicleBuffer(asm);
                }
                else if (name == "ImprovedPublicTransport2" || name == "ImprovedPublicTransport")
                {
                    EnsureIPTCachedVehicleBuffer(asm);
                }
            }
        }

        public static void Revert()
        {
            // No Harmony patches are registered on third-party AI methods.
        }

        private static void EnsureTMPEExtVehicleBuffer(Assembly tmpeAsm)
        {
            try
            {
                Type evmType = tmpeAsm.GetType("TrafficManager.Manager.Impl.ExtVehicleManager");
                if (evmType == null) return;

                FieldInfo instField = evmType.GetField("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                PropertyInfo instProp = evmType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                object inst = instField != null ? instField.GetValue(null) : (instProp != null ? instProp.GetValue(null, null) : null);
                if (inst == null) return;

                FieldInfo extField = evmType.GetField("<ExtVehicles>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    ?? evmType.GetField("_extVehicles", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                PropertyInfo extProp = evmType.GetProperty("ExtVehicles", BindingFlags.Public | BindingFlags.Instance);

                Array oldArr = extField != null ? extField.GetValue(inst) as Array : (extProp != null ? extProp.GetValue(inst, null) as Array : null);
                if (oldArr == null || oldArr.Length >= Constants.ModdedMaxVehicleCount)
                {
                    return;
                }

                Type extVehicleType = null;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (a.GetName().Name == "TMPE.API")
                    {
                        extVehicleType = a.GetType("TrafficManager.API.Traffic.Data.ExtVehicle");
                        if (extVehicleType != null) break;
                    }
                }
                extVehicleType = extVehicleType ?? tmpeAsm.GetType("TrafficManager.API.Traffic.Data.ExtVehicle");
                if (extVehicleType == null) return;

                Array newArr = Array.CreateInstance(extVehicleType, Constants.ModdedMaxVehicleCount);
                Array.Copy(oldArr, newArr, oldArr.Length);

                ConstructorInfo ctor = extVehicleType.GetConstructor(new[] { typeof(ushort) });
                if (ctor != null)
                {
                    for (int i = oldArr.Length; i < Constants.ModdedMaxVehicleCount; i++)
                    {
                        newArr.SetValue(ctor.Invoke(new object[] { (ushort)i }), i);
                    }
                }

                if (extField != null) extField.SetValue(inst, newArr);
                else if (extProp != null && extProp.CanWrite) extProp.SetValue(inst, newArr, null);

                Log.Info($"[ThirdPartyCompat] Expanded TM:PE ExtVehicleManager.ExtVehicles buffer: {oldArr.Length} -> {Constants.ModdedMaxVehicleCount}.");
            }
            catch (Exception ex)
            {
                Log.Warning("[ThirdPartyCompat] EnsureTMPEExtVehicleBuffer warning: " + ex.Message);
            }
        }

        private static void EnsureIPTCachedVehicleBuffer(Assembly iptAsm)
        {
            try
            {
                Type cachedType = iptAsm.GetType("ImprovedPublicTransport2.Data.CachedVehicleData")
                    ?? iptAsm.GetType("ImprovedPublicTransport.Data.CachedVehicleData");
                if (cachedType == null) return;

                FieldInfo field = cachedType.GetField("m_cachedVehicleData", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                if (field == null) return;

                Array oldArr = field.GetValue(null) as Array;
                if (oldArr != null && oldArr.Length < Constants.ModdedMaxVehicleCount)
                {
                    Type elem = oldArr.GetType().GetElementType();
                    Array newArr = Array.CreateInstance(elem, Constants.ModdedMaxVehicleCount);
                    Array.Copy(oldArr, newArr, oldArr.Length);
                    field.SetValue(null, newArr);
                    Log.Info($"[ThirdPartyCompat] Expanded {cachedType.FullName}.m_cachedVehicleData: {oldArr.Length} -> {Constants.ModdedMaxVehicleCount}.");
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[ThirdPartyCompat] EnsureIPTCachedVehicleBuffer warning: " + ex.Message);
            }
        }
    }
}
