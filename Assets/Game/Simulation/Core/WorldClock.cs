using System;

namespace Game.Simulation.Core
{
    public sealed class WorldClock
    {
        public const int DefaultTicksPerSecond = 10;

        public WorldClock(int ticksPerSecond = DefaultTicksPerSecond)
        {
            if (ticksPerSecond <= 0)
                throw new ArgumentOutOfRangeException(nameof(ticksPerSecond));

            TicksPerSecond = ticksPerSecond;
        }

        public int TicksPerSecond { get; }
        public long Tick { get; private set; }
        public double ElapsedSeconds => (double)Tick / TicksPerSecond;

        public long Step()
        {
            Tick = checked(Tick + 1);
            return Tick;
        }

        public void Reset()
        {
            Tick = 0;
        }

        internal void Restore(long tick) => Tick = tick;
    }
}
