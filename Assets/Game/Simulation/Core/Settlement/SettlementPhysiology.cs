using System;

namespace Game.Simulation.Core
{
    public static class SettlementPhysiology
    {
        public const double FoodRecovery = 0.24;

        // Normalized need changes per simulated second at 1x.
        public static double Hunger(double seconds) => (0.8 / (6 * 3600)) * seconds;
        public static double AwakeFatigue(double seconds, bool active, bool work) =>
            (0.75 / (14 * 3600)) * seconds * (work ? 1.25 : active ? 1.07 : 1);
        public static double RestRecovery(double seconds, double fatigue) =>
            Math.Min(fatigue, (fatigue >= 0.5 ? 0.12 : 0.09) / 3600 * seconds);
    }
}
