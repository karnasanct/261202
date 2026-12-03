using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;

namespace Game.Simulation.Core
{
    public sealed class SettlementScenario
    {
        public const int ResidentCount = 50;
        public const int TravelerId = ResidentCount + 1;
        public const int HomeCount = 18;
        internal const int Format = 0x31534C56;

        private SettlementScenario(SettlementMap map, byte[] identity)
        {
            Map = map;
            Identity = identity;
        }

        internal byte[] Identity { get; }
        public SettlementMap Map { get; }
        internal SurfacePose[][] Homes { get; } = new SurfacePose[HomeCount][];
        internal List<(WorldEntityKind Kind, int Id, SurfacePose Pose)> Sites { get; } =
            new List<(WorldEntityKind, int, SurfacePose)>();

        public static SettlementScenario Read(byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes, false));
            if (reader.ReadInt32() != Format)
                throw new InvalidDataException("Unknown settlement navigation format.");
            int vertices = ReadCount(reader, 100_000);
            var points = new Vector3[vertices];
            for (int i = 0; i < points.Length; ++i)
                points[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            int triangles = ReadCount(reader, 300_000);
            var indices = new int[triangles];
            for (int i = 0; i < indices.Length; ++i)
                indices[i] = reader.ReadInt32();
            using var sha = SHA256.Create();
            var scenario = new SettlementScenario(new SettlementMap(points, indices), sha.ComputeHash(bytes));
            if (reader.ReadInt32() != HomeCount)
                throw new InvalidDataException("Settlement residence table is incomplete.");
            for (int i = 0; i < HomeCount; ++i)
            {
                var candidates = new SurfacePose[ReadCount(reader, 12)];
                if (candidates.Length < 4)
                    throw new InvalidDataException("A residence has insufficient spawn space.");
                for (int j = 0; j < candidates.Length; ++j)
                    candidates[j] = ReadPose(reader, scenario.Map);
                scenario.Homes[i] = candidates;
            }
            int sites = ReadCount(reader, 24);
            if (sites != 6)
                throw new InvalidDataException("Settlement public site table is incomplete.");
            var ids = new HashSet<(WorldEntityKind, int)>();
            for (int i = 0; i < sites; ++i)
            {
                var kind = (WorldEntityKind)reader.ReadInt32();
                int id = reader.ReadInt32();
                if ((kind != WorldEntityKind.Food && kind != WorldEntityKind.Fuel && kind != WorldEntityKind.Rest) ||
                    id <= 0 || !ids.Add((kind, id)))
                    throw new InvalidDataException("Invalid settlement site.");
                scenario.Sites.Add((kind, id, ReadPose(reader, scenario.Map)));
            }
            if (!ids.SetEquals(new[] { (WorldEntityKind.Food, 1), (WorldEntityKind.Food, 2),
                (WorldEntityKind.Fuel, 1), (WorldEntityKind.Fuel, 2), (WorldEntityKind.Rest, 100),
                (WorldEntityKind.Rest, 101) }))
                throw new InvalidDataException("Unknown settlement site identifiers.");
            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Unexpected settlement navigation data.");
            return scenario;
        }

        internal static SurfacePose ReadPose(BinaryReader reader, SettlementMap map)
        {
            int surface = reader.ReadInt32();
            float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) ||
                !map.TryOnSurface(surface, x, z, out var pose) || Math.Abs(y - pose.Point.Y) > 0.015f)
                throw new InvalidDataException("Invalid settlement surface position.");
            return new SurfacePose(surface, new Vector3(x, y, z));
        }

        private static int ReadCount(BinaryReader reader, int maximum)
        {
            int count = reader.ReadInt32();
            return count >= 0 && count <= maximum ? count : throw new InvalidDataException("Invalid settlement data size.");
        }
    }
}
