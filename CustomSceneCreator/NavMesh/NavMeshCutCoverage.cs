using System;
using System.Collections.Generic;

namespace CustomSceneCreator.NavMesh {

    /// <summary>What a bake actually did under one footprint.</summary>
    public enum NavMeshCutVerdict {
        /// <summary>No walkable ground is left inside the footprint at ground level.</summary>
        Cut,

        /// <summary>Some, or all, of the ground inside the footprint is still walkable.</summary>
        StillWalkable,

        /// <summary>The stock mesh had no ground there to begin with, so there was nothing to cut.</summary>
        NoNavMesh,
    }

    /// <summary>
    /// Answers "is this footprint cut out of the baked mesh?" by looking at the result rather than at
    /// a plan.
    ///
    /// <para>Planning a footprint alone against the stock mesh says nothing about the real bake. The
    /// bake merges footprints that touch, salvages groups one at a time, and shrinks panels where
    /// they meet a neighbour's hole, so a footprint that fails on its own is usually cut as part of
    /// a merged outline. Homesteads' Check Building Cutouts used to plan each footprint into the
    /// stock mesh in turn; every footprint overlapping an earlier one then met that one's hole and
    /// was reported as reaching "past the edge of the navmesh" - 36 of 81 buildings at Midcross
    /// (8 Nov 2026), when the bake had in fact cut all but one group.</para>
    ///
    /// <para>Each footprint is sampled at its centre and part-way to each corner. A sample only
    /// counts where the stock mesh had ground, and it is "still walkable" if the baked mesh has a
    /// face within <see cref="GroundTolerance"/> of that ground height. The height check keeps a
    /// wall walk or deck above the footprint - which is meant to stay - from being read as uncut
    /// ground.</para>
    /// </summary>
    public static class NavMeshCutCoverage {

        /// <summary>How far above or below stock ground a baked face still counts as that ground.</summary>
        public const double GroundTolerance = 1.5;

        /// <summary>A face lookup by map position.</summary>
        public sealed class Index {
            private const double Cell = 4.0;
            private readonly NavMeshData _data;
            private readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();
            private readonly Point2[][] _rings;

            public Index(NavMeshData data) {
                _data = data ?? throw new ArgumentNullException(nameof(data));
                _rings = new Point2[data.Faces.Count][];
                for (int f = 0; f < data.Faces.Count; f++) {
                    NavFace face = data.Faces[f];
                    if (face?.Vertices == null || face.Vertices.Length < 3) continue;
                    var ring = new Point2[face.Vertices.Length];
                    double minX = double.MaxValue, minY = double.MaxValue;
                    double maxX = double.MinValue, maxY = double.MinValue;
                    for (int v = 0; v < ring.Length; v++) {
                        NavVertex vertex = data.Vertices[(int)face.Vertices[v]];
                        ring[v] = new Point2(vertex.X, vertex.Y);
                        minX = Math.Min(minX, vertex.X); maxX = Math.Max(maxX, vertex.X);
                        minY = Math.Min(minY, vertex.Y); maxY = Math.Max(maxY, vertex.Y);
                    }
                    _rings[f] = ring;
                    for (int cx = CellOf(minX); cx <= CellOf(maxX); cx++) {
                        for (int cy = CellOf(minY); cy <= CellOf(maxY); cy++) {
                            long key = Key(cx, cy);
                            if (!_cells.TryGetValue(key, out List<int> list)) _cells[key] = list = new List<int>();
                            list.Add(f);
                        }
                    }
                }
            }

            /// <summary>Heights of every face covering this map position.</summary>
            public List<double> HeightsAt(Point2 point) {
                var heights = new List<double>();
                if (!_cells.TryGetValue(Key(CellOf(point.X), CellOf(point.Y)), out List<int> faces)) return heights;
                foreach (int f in faces) {
                    Point2[] ring = _rings[f];
                    if (ring == null || !NavMeshGeometry.PointInPolygon(point, ring)) continue;
                    double z;
                    try {
                        z = NavMeshGeometry.InterpolateZ(point, _data.Faces[f].Vertices, _data.Vertices);
                    } catch (NavMeshFormatException) {
                        // On the boundary of a sliver face; the vertex average is close enough.
                        z = 0;
                        foreach (uint v in _data.Faces[f].Vertices) z += _data.Vertices[(int)v].Z;
                        z /= _data.Faces[f].Vertices.Length;
                    }
                    if (!double.IsNaN(z) && !double.IsInfinity(z)) heights.Add(z);
                }
                return heights;
            }

            private static int CellOf(double value) => (int)Math.Floor(value / Cell);
            private static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;
        }

        /// <summary>
        /// Judges one footprint. <paramref name="walkableSamples"/> is how many of the counted
        /// samples are still walkable, and <paramref name="countedSamples"/> how many had stock
        /// ground under them.
        /// </summary>
        public static NavMeshCutVerdict Judge(Index stock, Index baked, IList<Point2> footprint,
                                              out int walkableSamples, out int countedSamples) =>
            Judge(stock, baked, footprint, null, 0.0, double.NaN, double.NaN,
                  out walkableSamples, out countedSamples);

        /// <summary>
        /// Judges one footprint, skipping samples within <paramref name="keepClearance"/> of a
        /// passage the bake deliberately keeps open (<see cref="NavMeshBaker.KeptPassages"/>).
        ///
        /// <para>With a height band (a drawn cutout), the ground compared is the stock face inside
        /// [<paramref name="minZ"/>, <paramref name="maxZ"/>] rather than the lowest one, so a cutout
        /// drawn on a deck is judged on the deck.</para>
        /// </summary>
        public static NavMeshCutVerdict Judge(Index stock, Index baked, IList<Point2> footprint,
                                              IList<Point2[]>? keptPassages, double keepClearance,
                                              double minZ, double maxZ,
                                              out int walkableSamples, out int countedSamples) {
            walkableSamples = 0;
            countedSamples = 0;
            if (stock == null || baked == null || footprint == null || footprint.Count < 3)
                return NavMeshCutVerdict.NoNavMesh;
            bool banded = !double.IsNaN(minZ) && !double.IsNaN(maxZ);

            foreach (Point2 sample in Samples(footprint)) {
                if (keptPassages != null && IsNear(sample, keptPassages, keepClearance)) continue;

                List<double> ground = stock.HeightsAt(sample);
                double groundZ = double.NaN;
                foreach (double z in ground) {
                    if (banded && (z < minZ - 0.5 || z > maxZ + 0.5)) continue;
                    if (double.IsNaN(groundZ) || z < groundZ) groundZ = z;   // lowest = the terrain
                }
                if (double.IsNaN(groundZ)) continue;
                countedSamples++;

                foreach (double z in baked.HeightsAt(sample)) {
                    if (Math.Abs(z - groundZ) <= GroundTolerance) { walkableSamples++; break; }
                }
            }

            if (countedSamples == 0) return NavMeshCutVerdict.NoNavMesh;
            return walkableSamples == 0 ? NavMeshCutVerdict.Cut : NavMeshCutVerdict.StillWalkable;
        }

        /// <summary>
        /// The shortest distance between two polygons in plan; 0 when they overlap or touch.
        /// </summary>
        public static double Distance(IList<Point2> a, IList<Point2> b) {
            if (a == null || b == null || a.Count < 2 || b.Count < 2) return double.MaxValue;
            if (NavMeshGeometry.PolygonsIntersect(a, b)) return 0.0;
            double best = double.MaxValue;
            for (int i = 0; i < a.Count; i++) best = Math.Min(best, PointToRing(a[i], b));
            for (int i = 0; i < b.Count; i++) best = Math.Min(best, PointToRing(b[i], a));
            return best;
        }

        private static bool IsNear(Point2 point, IList<Point2[]> polygons, double clearance) {
            foreach (Point2[] polygon in polygons) {
                if (polygon == null || polygon.Length < 3) continue;
                if (NavMeshGeometry.PointInPolygon(point, polygon)) return true;
                if (PointToRing(point, polygon) <= clearance) return true;
            }
            return false;
        }

        private static double PointToRing(Point2 p, IList<Point2> ring) {
            double best = double.MaxValue;
            for (int i = 0; i < ring.Count; i++) {
                Point2 a = ring[i], b = ring[(i + 1) % ring.Count];
                double dx = b.X - a.X, dy = b.Y - a.Y;
                double lengthSquared = dx * dx + dy * dy;
                double t = lengthSquared < 1e-12 ? 0.0
                    : Math.Max(0.0, Math.Min(1.0, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSquared));
                double ex = a.X + t * dx - p.X, ey = a.Y + t * dy - p.Y;
                best = Math.Min(best, Math.Sqrt(ex * ex + ey * ey));
            }
            return best;
        }

        /// <summary>The centre, and points 60% of the way from it to each corner (at most 12).</summary>
        private static IEnumerable<Point2> Samples(IList<Point2> footprint) {
            double cx = 0, cy = 0;
            foreach (Point2 p in footprint) { cx += p.X; cy += p.Y; }
            cx /= footprint.Count;
            cy /= footprint.Count;
            var centre = new Point2(cx, cy);

            // A concave outline (an L-shaped footprint) can have its centroid outside itself.
            if (NavMeshGeometry.PointInPolygon(centre, footprint)) yield return centre;

            int step = Math.Max(1, footprint.Count / 12);
            for (int i = 0; i < footprint.Count; i += step) {
                var point = new Point2(cx + (footprint[i].X - cx) * 0.6, cy + (footprint[i].Y - cy) * 0.6);
                if (NavMeshGeometry.PointInPolygon(point, footprint)) yield return point;
            }
        }
    }
}
