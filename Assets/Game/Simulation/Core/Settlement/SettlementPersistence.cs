using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Game.Simulation.Core
{
    public sealed partial class SimulationWorld
    {
        private void WriteSettlement(BinaryWriter writer)
        {
            var blocked = settlement.Map.BlockedConnections.ToArray();
            writer.Write(blocked.Length);
            foreach (var edge in blocked)
            {
                writer.Write(edge.A);
                writer.Write(edge.B);
            }
            foreach (var pair in settlement.Residents)
            {
                writer.Write(pair.Key);
                var actor = pair.Value;
                writer.Write(actor.Pose.Surface);
                writer.Write(actor.Pose.Point.X);
                writer.Write(actor.Pose.Point.Y);
                writer.Write(actor.Pose.Point.Z);
                writer.Write(actor.LastSurface);
                writer.Write(actor.FailedSteps);
                writer.Write(actor.RetryAt);
                writer.Write(actor.AvoidPortal);
                writer.Write(actor.SeenOrder.Count);
                foreach (int surface in actor.SeenOrder)
                {
                    writer.Write(surface);
                    writer.Write(actor.Visited.Contains(surface));
                }
            }
        }

        private void ReadSettlement(BinaryReader reader, HashSet<int> agentsAtSave)
        {
            Require(agentsAtSave.Count == SettlementScenario.TravelerId &&
                Enumerable.Range(1, SettlementScenario.TravelerId).All(agentsAtSave.Contains),
                "Missing settlement identities.");
            int blockers = ReadCount(reader, settlement.Map.Count * 3);
            for (int i = 0; i < blockers; ++i)
            {
                int first = reader.ReadInt32(), second = reader.ReadInt32();
                Require(settlement.Map.SetConnectionBlocked(first, second, true), "Invalid blocked connection.");
            }
            for (int id = 1; id <= SettlementScenario.TravelerId; ++id)
            {
                Require(reader.ReadInt32() == id, "Invalid settlement identity order.");
                var actor = settlement.Get(id);
                actor.Pose = SettlementScenario.ReadPose(reader, settlement.Map);
                int index = FindAgentIndex(id);
                var position = index >= 0 ? agents[index].Position : Player.Position;
                Require(position.Equals(actor.Pose.Plan), "Settlement pose differs from participant state.");
                actor.LastSurface = reader.ReadInt32();
                actor.FailedSteps = ReadCount(reader, 2);
                actor.RetryAt = ReadNonNegativeLong(reader);
                actor.AvoidPortal = reader.ReadInt32();
                Require(actor.AvoidPortal >= -1 && actor.AvoidPortal < settlement.Map.Count &&
                    (actor.RetryAt <= Tick || actor.RetryAt - Tick <= 8), "Invalid movement retry.");
                actor.Known.Clear();
                actor.Visited.Clear();
                actor.SeenOrder.Clear();
                int known = ReadCount(reader, SettlementNavigation.KnowledgeCapacity);
                for (int i = 0; i < known; ++i)
                {
                    int surface = ReadCount(reader, settlement.Map.Count - 1);
                    Require(actor.Known.Add(surface), "Repeated known surface.");
                    actor.SeenOrder.Enqueue(surface);
                    if (reader.ReadBoolean())
                        actor.Visited.Add(surface);
                }
                Require(actor.Visited.Contains(actor.LastSurface), "Invalid last observed surface.");
            }
            settlement.SetAbsent(IsTravelerPresent ? 0 : HumanPlayerId);
        }
    }
}
