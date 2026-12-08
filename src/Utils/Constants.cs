namespace MoreVehiclesRenew2.Utils
{
    internal static class Constants
    {
        public const string ModName = "More Vehicles Renew 2";
        public const string ModVersion = "2.1.0";
        public const string HarmonyId = "com.cities_skylines.ngocduy.morevehiclesrenew2";
        public const string CompatHarmonyId = "com.cities_skylines.ngocduy.morevehiclesrenew2.compat";

        public const string MetadataModNameLegacy = "User/More Vehicles";
        public const string MetadataModNameRenew = "User/More Vehicles Renew";
        public const string MetadataModNameRenew2 = "User/More Vehicles Renew 2";
        public const string MetadataModNameRenewed = "User/More Vehicles Renewed";

        public const int VanillaMaxVehicleCount = 16384;
        public const int VanillaMaxParkedVehicleCount = 32768;

        public const int ModdedMaxVehicleCount = 65536;
        public const int ModdedMaxParkedVehicleCount = 65536;

        public const int DummyTrafficSoftCap = 45000;
        public const int DummyTrafficHardCap = 54000;
        public const int EmergencyReclaimSoftThreshold = 64000;
        public const int EmergencyReclaimCriticalThreshold = 65450;
    }
}
