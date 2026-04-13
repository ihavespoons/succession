namespace RimSuccession.Core
{
    public static class Constants
    {
        public const string ModId = "bengittins.rimsuccession";
        public const string HarmonyId = "com.bengittins.rimsuccession";
        public const string ModName = "Rim Succession";

        public const string DefaultServerUrl = "http://localhost:8080";

        // RimWorld tick constants.
        public const int TicksPerHour = 2500;
        public const int TicksPerDay = 60000;
        public const int TicksPerQuadrum = 900000;  // 15 days
        public const int TicksPerYear = 3600000;    // 4 quadrums

        // Event reporting.
        public const int EventFlushIntervalTicks = TicksPerHour;
        public const int EventBufferMaxSize = 50;

        // Default screenshot interval: once per in-game day.
        public const int DefaultScreenshotIntervalTicks = TicksPerDay;
    }
}
