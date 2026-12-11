using System.Collections.Generic;
using UnityEngine;

namespace HighwayHeat
{
    public sealed class HighwayRoute
    {
        public const float LaneWidth = 2.8f;
        public const float RoadWidth = 10.4f;
        public const float ChunkLength = 30f;
        // Long straights: a junction only every 600 m, the first one after 300 m.
        public const float JunctionSpacing = 600f;
        public const float TurnRadius = 13f;
        public const float TurnLength = TurnRadius * Mathf.PI * 0.5f;
        internal const float BendStart = 90f;
        const float BendHalfLength = ChunkLength * 0.5f;
        const float BendRadius = 82f;
        internal const float FirstJunction = 300f;
        readonly List<Junction> junctions = new();

        readonly struct Junction
        {
            public readonly Vector3 Position;
            public readonly float Heading;
            public readonly int Choice;
            public Junction(Vector3 position, float heading, int choice)
            {
                Position = position;
                Heading = heading;
                Choice = choice;
            }
        }

        public float NextJunction => FirstJunction + junctions.Count * JunctionSpacing;
        public bool NextIsT => IsT(NextJunction);

        public static bool IsJunction(float distance) =>
            distance >= FirstJunction && Mathf.Approximately(Mathf.Repeat(distance - FirstJunction, JunctionSpacing), 0f);

        internal static int BendDirectionAtStart(float distance)
        {
            float relative = distance - FirstJunction - BendStart;
            if (relative < 0f || !Mathf.Approximately(Mathf.Repeat(relative, JunctionSpacing), 0f)) return 0;
            return BendDirection(Mathf.RoundToInt(relative / JunctionSpacing));
        }

        static int BendDirection(int junction) => (junction & 1) == 0 ? 1 : -1;

        // The first junction is a T with a tram crossing, then four-way and T alternate.
        public static bool IsT(float distance) =>
            (Mathf.RoundToInt((distance - FirstJunction) / JunctionSpacing) & 1) == 0;

        public bool NearJunction(float distance, float before, float after)
        {
            if (distance < FirstJunction - before) return false;
            float local = Mathf.Repeat(distance - FirstJunction, JunctionSpacing);
            return local <= after || local >= JunctionSpacing - before;
        }

        public void Reset() => junctions.Clear();

        public void Choose(int choice)
        {
            float entry = NextJunction;
            if (choice == 0 && NextIsT) choice = (junctions.Count & 2) == 0 ? -1 : 1;
            Sample(entry, out Vector3 position, out float heading);
            junctions.Add(new Junction(position, heading, Mathf.Clamp(choice, -1, 1)));
        }

        void Sample(float distance, out Vector3 position, out float heading)
        {
            int index = Mathf.Min(junctions.Count - 1, Mathf.FloorToInt((distance - FirstJunction) / JunctionSpacing));
            if (index < 0)
            {
                position = Vector3.forward * distance;
                heading = 0f;
                return;
            }

            Junction junction = junctions[index];
            float offset = distance - (FirstJunction + index * JunctionSpacing);
            float bend = junction.Choice == 0 ? 0f : Mathf.Min(offset / TurnRadius, Mathf.PI * 0.5f);
            Vector3 local = new(junction.Choice * TurnRadius * (1f - Mathf.Cos(bend)), 0f, TurnRadius * Mathf.Sin(bend));
            heading = junction.Heading + junction.Choice * bend;
            position = junction.Position + Turn(junction.Heading) * local;
            float turnDistance = junction.Choice == 0 ? 0f : TurnLength;
            Advance(ref position, ref heading, Mathf.Clamp(offset - turnDistance, 0f, BendStart - turnDistance), 0f);
            if (offset <= BendStart) return;

            // Opposing arcs give the road a lateral shift and restore its approach heading.
            float bendDistance = offset - BendStart;
            float curvature = BendDirection(index) / BendRadius;
            Advance(ref position, ref heading, Mathf.Min(bendDistance, BendHalfLength), curvature);
            if (bendDistance <= BendHalfLength) return;
            Advance(ref position, ref heading, Mathf.Min(bendDistance - BendHalfLength, BendHalfLength), -curvature);
            Advance(ref position, ref heading, Mathf.Max(0f, bendDistance - ChunkLength), 0f);
        }

        static void Advance(ref Vector3 point, ref float heading, float length, float curvature)
        {
            if (curvature == 0f)
            {
                point += new Vector3(Mathf.Sin(heading), 0f, Mathf.Cos(heading)) * length;
                return;
            }

            float sweep = length * curvature;
            float half = sweep * 0.5f;
            float mid = heading + half;
            float chord = 2f * Mathf.Sin(half) / curvature;
            point += new Vector3(Mathf.Sin(mid), 0f, Mathf.Cos(mid)) * chord;
            heading += sweep;
        }

        static Quaternion Turn(float heading) => Quaternion.Euler(0f, heading * Mathf.Rad2Deg, 0f);

        public Quaternion Rotation(float distance)
        {
            Sample(distance, out _, out float heading);
            return Turn(heading);
        }

        public Vector3 Point(float distance, float offset = 0f, float height = 0f)
        {
            Sample(distance, out Vector3 position, out float heading);
            return position + new Vector3(Mathf.Cos(heading) * offset, height, -Mathf.Sin(heading) * offset);
        }
    }
}
