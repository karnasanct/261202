using System;

namespace Game.Simulation.Core
{
    public sealed class SimulationRuntime
    {
        public const int DefaultMaxTicksPerAdvance = 8;

        private readonly SimulationWorld world;
        private decimal tickCredit;

        public SimulationRuntime(SimulationWorld world, int maxTicksPerAdvance = DefaultMaxTicksPerAdvance)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            if (maxTicksPerAdvance < 1)
                throw new ArgumentOutOfRangeException(nameof(maxTicksPerAdvance));

            MaxTicksPerAdvance = maxTicksPerAdvance;
        }

        public bool IsRunning { get; private set; }
        public int Speed { get; private set; } = 1;
        public int MaxTicksPerAdvance { get; }
        public long Backlog => (long)(tickCredit / TimeSpan.TicksPerSecond);
        public double ElapsedSeconds => world.ElapsedSeconds;

        public WorldSnapshot GetSnapshot() => world.GetSnapshot();

        // Presentation needs positions for all agents and beliefs only for the inspected agent.
        public WorldSnapshot GetPresentationSnapshot(int? inspectedAgentId) =>
            world.GetPresentationSnapshot(inspectedAgentId);

        public bool MoveFoodSource(int foodId, WorldPosition newPosition) => world.MoveFoodSource(foodId, newPosition);

        public bool RemoveFoodSource(int foodId) => world.RemoveFoodSource(foodId);

        public bool DepleteFuelSource(int fuelId) => world.DepleteFuelSource(fuelId);

        public bool ReplenishFoodSource(int foodId, double amount) => world.ReplenishFoodSource(foodId, amount);

        public bool ReplenishFuelSource(int fuelId, int amount) => world.ReplenishFuelSource(fuelId, amount);

        public void ReplenishAllFoodSources() => world.ReplenishAllFoodSources();

        public void AddOrMoveDanger(int dangerId, WorldPosition position,
            double radius = SimulationWorld.DefaultDangerRadius, double intensity = SimulationWorld.DefaultDangerIntensity) =>
            world.AddOrMoveDanger(dangerId, position, radius, intensity);

        public bool RemoveDanger(int dangerId) => world.RemoveDanger(dangerId);

        public bool SetRenewalSuspended(ResourceKind kind, int id, bool suspended) =>
            world.SetRenewalSuspended(kind, id, suspended);

        public bool SetSourceDisabled(ResourceKind kind, int id, bool disabled) =>
            world.SetSourceDisabled(kind, id, disabled);

        public bool DepleteSource(ResourceKind kind, int id) => world.DepleteSource(kind, id);

        public void Run() => IsRunning = true;

        public void Pause() => IsRunning = false;

        public void SetSpeed(int speed)
        {
            if (speed != 1 && speed != 2 && speed != 5)
                throw new ArgumentOutOfRangeException(nameof(speed));

            Speed = speed;
        }

        public void Accrue(TimeSpan elapsed)
        {
            if (elapsed < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(elapsed));

            // Keep both complete ticks and fractional credit across frames and speed changes.
            if (IsRunning)
                tickCredit += (decimal)elapsed.Ticks * Speed * world.TicksPerSecond;
        }

        public int Advance(TimeSpan elapsed)
        {
            Accrue(elapsed);
            if (!IsRunning)
                return 0;

            int processed = 0;
            while (tickCredit >= TimeSpan.TicksPerSecond && processed < MaxTicksPerAdvance)
            {
                world.Step();
                tickCredit -= TimeSpan.TicksPerSecond;
                processed++;
            }

            return processed;
        }

        public bool StepOnce()
        {
            if (IsRunning)
                return false;

            world.Step();
            return true;
        }

        public void Reset()
        {
            world.Reset();
            IsRunning = false;
            Speed = 1;
            tickCredit = 0;
        }
    }
}
