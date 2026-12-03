using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Game.Simulation.Core
{
    public sealed partial class SimulationWorld
    {
        private Dictionary<int, ResearchResident> researchResidents;
        private bool[] researchMovedScratch = Array.Empty<bool>();

        public CognitiveResearchMode ResearchMode { get; private set; }
        public event Action<CognitiveActivity> CognitiveActivityRecorded;
        public event Action CognitiveObservationReset;
        public const int CognitiveTraceCapacity = ResearchResident.TraceLimit;
        public const int CognitiveBeliefCapacity = ResearchResident.BeliefLimit;

        public static SimulationWorld CreateSettlementResearch(SettlementScenario scenario, int seed = 42,
            CognitiveResearchMode mode = CognitiveResearchMode.Adaptive)
        {
            var world = CreateSettlement(scenario, seed);
            world.EnableCognitiveResearch(mode);
            return world;
        }

        internal void EnableCognitiveResearch(CognitiveResearchMode mode)
        {
            if (mode != CognitiveResearchMode.Off && mode != CognitiveResearchMode.Baseline && mode != CognitiveResearchMode.Adaptive && mode != CognitiveResearchMode.Assisted)
                throw new ArgumentOutOfRangeException(nameof(mode));
            ResearchMode = mode;
            researchResidents = mode == CognitiveResearchMode.Off ? null : new Dictionary<int, ResearchResident>();
        }

        public IReadOnlyList<CognitiveTrace> GetCognitiveTrace(int residentId) =>
            FindResearchResident(residentId)?.History.ToArray() ?? Array.Empty<CognitiveTrace>();

        public IReadOnlyList<CognitiveBelief> GetCognitiveBeliefs(int residentId) =>
            FindResearchResident(residentId)?.Beliefs.ToArray() ?? Array.Empty<CognitiveBelief>();

        private ResearchResident BeginCognitiveResearch(AgentState self, AgentMemory memory, long tick)
        {
            if (researchResidents == null || self.Id == HumanPlayerId)
                return null;
            if (!researchResidents.TryGetValue(self.Id, out var resident))
                researchResidents.Add(self.Id, resident = new ResearchResident(ResearchMode == CognitiveResearchMode.Adaptive || ResearchMode == CognitiveResearchMode.Assisted));
            resident.Begin(self, memory.Entries, tick);
            if (ResearchMode == CognitiveResearchMode.Assisted)
                ApplyReasoning(resident);
            return resident;
        }

        private ResearchResident FindResearchResident(int id) =>
            researchResidents != null && researchResidents.TryGetValue(id, out var resident) ? resident : null;

        private void RecordResearchAmount(int actor, int amount)
        {
            var state = FindResearchResident(actor);
            if (state != null)
                state.Amount = amount;
        }

        private void RecordResearchClaim(int actor, int desired)
        {
            var state = FindResearchResident(actor);
            if (state != null)
                state.ClaimAmount = desired;
        }

        private void RecordResearchHelp(HelpOffer offer, long tick, CognitiveOutcome outcome, bool reachedRecipient)
        {
            SetHelpObservation(FindResearchResident(offer.Sender), tick, offer.Id, offer.Recipient, outcome);
            if (reachedRecipient)
                SetHelpObservation(FindResearchResident(offer.Recipient), tick, offer.Id, offer.Sender, outcome);
        }

        private static void SetHelpObservation(ResearchResident state, long tick, long id, int peer, CognitiveOutcome outcome)
        {
            if (state == null || state.Tick != tick)
                return;
            state.RecordSocial(new CognitiveSocialEvent("Help", id, peer, outcome));
        }

        private void ObserveResearchTrade(TradeRecord record)
        {
            var responder = FindResearchResident(record.ResponderId);
            if (responder != null && responder.Tick == record.Tick)
            {
                if (responder.Intent.AcceptedOfferId == record.OfferId || responder.TradeEventId == 0)
                {
                    responder.TradeEventId = record.OfferId;
                    responder.TradeReason = record.Reason;
                }
                responder.RecordSocial(new CognitiveSocialEvent("Trade", record.OfferId, record.ProposerId,
                    record.Accepted ? CognitiveOutcome.Success : CognitiveOutcome.Refused));
            }
            if (record.Accepted || record.Reason == TradeOutcomeReason.RefusedInsufficientUtility)
            {
                var proposer = FindResearchResident(record.ProposerId);
                if (proposer != null && proposer.Tick == record.Tick)
                    proposer.RecordSocial(new CognitiveSocialEvent("Trade", record.OfferId, record.ResponderId,
                        record.Accepted ? CognitiveOutcome.Success : CognitiveOutcome.Refused));
            }
        }

        private void WriteCognitiveResearch(BinaryWriter writer, bool stability)
        {
            writer.Write((int)ResearchMode);
            // Observer history is transient. Only state that can change a later choice belongs in the slot.
            int count = ResearchMode != CognitiveResearchMode.Baseline ? researchResidents.Count : 0;
            writer.Write(count);
            if (count == 0)
                return;
            foreach (var pair in researchResidents.OrderBy(entry => entry.Key))
            {
                var state = pair.Value;
                writer.Write(pair.Key);
                writer.Write((int)state.Goal.Kind);
                writer.Write(state.Goal.Target);
                writer.Write(state.Goal.Since);
                writer.Write(state.Beliefs.Count);
                foreach (var belief in state.Beliefs)
                {
                    writer.Write((int)belief.Kind);
                    writer.Write((int)belief.Entity);
                    writer.Write(belief.Target);
                    writer.Write(belief.Reliability);
                    writer.Write(belief.EvidenceTick);
                }
                if (ResearchMode == CognitiveResearchMode.Assisted)
                    WriteReasoning(writer, state);
                if (stability)
                    WriteStability(writer, state);
            }
        }

        private void ReadCognitiveResearch(BinaryReader reader, HashSet<int> ids, CognitiveResearchMode expected, bool stability)
        {
            var mode = ReadEnum<CognitiveResearchMode>(reader);
            Require(mode == expected && mode != CognitiveResearchMode.Off, "Save belongs to a different research configuration.");
            EnableCognitiveResearch(mode);
            int count = ReadCount(reader, mode != CognitiveResearchMode.Baseline ? ids.Count - 1 : 0);
            for (int i = 0; i < count; ++i)
            {
                int id = reader.ReadInt32();
                Require(id != HumanPlayerId && ids.Contains(id) && !researchResidents.ContainsKey(id), "Invalid research resident.");
                var kind = ReadEnum<CognitiveGoalKind>(reader);
                int target = ReadNonNegativeInt(reader);
                long since = ReadNonNegativeLong(reader);
                Require(since <= Tick, "Invalid goal activation tick.");
                var state = new ResearchResident(true) { Goal = new CognitiveGoal(kind, target, since) };
                int beliefs = ReadCount(reader, ResearchResident.BeliefLimit);
                var keys = new HashSet<(CognitiveEvidenceKind, WorldEntityKind, int)>();
                for (int j = 0; j < beliefs; ++j)
                {
                    var proposition = ReadEnum<CognitiveEvidenceKind>(reader);
                    var entity = ReadEnum<WorldEntityKind>(reader);
                    int subject = reader.ReadInt32();
                    double reliability = ReadNonNegativeDouble(reader);
                    long tick = ReadNonNegativeLong(reader);
                    Require(subject > 0 && (entity == WorldEntityKind.Food || entity == WorldEntityKind.Fuel ||
                        (entity == WorldEntityKind.Rest && proposition == CognitiveEvidenceKind.Route)) &&
                        reliability <= 1 && tick > 0 && tick <= Tick && Tick - tick <= ResearchResident.BeliefLifetime &&
                        keys.Add((proposition, entity, subject)), "Invalid research proposition.");
                    state.Beliefs.Add(new CognitiveBelief(proposition, entity, subject, reliability, tick));
                }
                if (mode == CognitiveResearchMode.Assisted)
                    ReadReasoning(reader, state);
                if (stability)
                    ReadStability(reader, state, ids, id);
                researchResidents.Add(id, state);
            }
        }

        private static void WriteStability(BinaryWriter writer, ResearchResident state)
        {
            writer.Write(state.PursuitSeen);
            if (state.PursuitSeen != 0)
            {
                var offer = state.Pursuit.AdvertisedOffer;
                writer.Write(state.Pursuit.Position.X);
                writer.Write(state.Pursuit.Position.Y);
                writer.Write(offer.OfferId);
                writer.Write(offer.ProposerId);
                writer.Write((int)offer.OfferedKind);
                writer.Write(offer.OfferedQuantity);
                writer.Write((int)offer.RequestedKind);
                writer.Write(offer.RequestedQuantity);
                writer.Write(offer.CreatedTick);
                writer.Write(offer.ExpiresAtTick);
            }
            var route = state.Recovery;
            writer.Write((int)route.Action);
            writer.Write(route.Target);
            writer.Write(route.Stalled);
            writer.Write(route.Surface);
            writer.Write(route.CameFrom);
            writer.Write(route.Portal);
            writer.Write(route.SearchSurface);
            writer.Write(route.BestDistance);
            writer.Write(route.RepickExplore);
            writer.Write(route.Deferred.Count);
            foreach (var item in route.Deferred)
            {
                writer.Write((int)item.Action);
                writer.Write(item.Target);
                writer.Write(item.Tick);
            }
        }

        private void ReadStability(BinaryReader reader, ResearchResident state, HashSet<int> ids, int self)
        {
            state.PursuitSeen = ReadNonNegativeLong(reader);
            if (state.PursuitSeen != 0)
            {
                var position = new WorldPosition(ReadNonNegativeDouble(reader), ReadNonNegativeDouble(reader));
                var offer = new TradeOffer(reader.ReadInt64(), reader.ReadInt32(),
                    ReadEnum<ResourceKind>(reader), reader.ReadInt32(), ReadEnum<ResourceKind>(reader),
                    reader.ReadInt32(), ReadNonNegativeLong(reader), ReadNonNegativeLong(reader));
                Require(ids.Contains(offer.ProposerId) && offer.ProposerId != self && offer.IsValid &&
                    offer.CreatedTick <= state.PursuitSeen && state.PursuitSeen <= Tick &&
                    state.PursuitSeen <= offer.ExpiresAtTick && new WorldBounds(WorldWidth, WorldHeight).Clamp(position).Equals(position), "Invalid observed offer.");
                state.Pursuit = new PeerObservation(offer.ProposerId, position, offer);
            }
            var route = state.Recovery;
            route.Action = ReadEnum<AgentActionType>(reader);
            route.Target = ReadNonNegativeInt(reader);
            route.Stalled = ReadCount(reader, RouteRecovery.Timeout - 1);
            route.Surface = reader.ReadInt32();
            route.CameFrom = reader.ReadInt32();
            route.Portal = reader.ReadInt32();
            route.SearchSurface = reader.ReadInt32();
            route.BestDistance = reader.ReadSingle();
            route.RepickExplore = reader.ReadBoolean();
            int surfaceLimit = settlement.Map.Count;
            Require(route.Surface >= -1 && route.Surface < surfaceLimit && route.CameFrom >= -1 &&
                route.CameFrom < surfaceLimit && route.Portal >= -1 && route.Portal < surfaceLimit &&
                route.SearchSurface >= -1 && route.SearchSurface < surfaceLimit &&
                float.IsFinite(route.BestDistance) && route.BestDistance >= 0, "Invalid route progress.");
            int count = ReadCount(reader, RouteRecovery.EvidenceLimit);
            var keys = new HashSet<(AgentActionType, int)>();
            for (int i = 0; i < count; ++i)
            {
                var action = ReadEnum<AgentActionType>(reader);
                int target = reader.ReadInt32();
                long tick = ReadNonNegativeLong(reader);
                Require((action == AgentActionType.SeekFood || action == AgentActionType.SeekFuel ||
                    action == AgentActionType.SeekRest || action == AgentActionType.ApproachPeer) &&
                    target > 0 && tick > 0 && tick <= Tick && Tick - tick < RouteRecovery.RetryDelay &&
                    keys.Add((action, target)), "Invalid route recovery evidence.");
                route.Deferred.Add((action, target, tick));
            }
        }
    }
}
