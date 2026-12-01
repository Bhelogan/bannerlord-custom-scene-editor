using System;
using System.Collections.Generic;

namespace CustomSceneCreator.NavMesh {

    /// <summary>One thing a bake may cut: a building's footprint, a wall's optional buffer, or a drawn cutout.</summary>
    public sealed class NavMeshCutItem {
        public Point2[] Corners = Array.Empty<Point2>();

        /// <summary>Which placed object this belongs to; items sharing an owner are one structure.</summary>
        public int Owner = -1;

        /// <summary>Optional ground in front of a wall: cut when it fits, left out alone when it does not.</summary>
        public bool IsBuffer;

        /// <summary>A drawn outline, cut only inside [MinZ, MaxZ].</summary>
        public bool IsDrawn;
        public double MinZ, MaxZ;

        public string Label = "";

        /// <summary>Why a buffer is left out; empty while it is kept.</summary>
        public string Dropped = "";
    }

    /// <summary>
    /// Decides which optional wall buffers a bake keeps.
    ///
    /// <para>A buffer is ground in front of a wall that attackers should not stand on. It is only worth
    /// having if it costs nothing else, so it is tested on its own and dropped on its own, and the wall's
    /// own cut never depends on it.</para>
    ///
    /// <para>Two tests. A buffer reaching within <c>gapClearance</c> of a building that stands apart from
    /// its wall would close the lane between them - the gateway case. Something joined to the wall (the
    /// next panel, an attached gatehouse) has no lane to close and is ignored. Then the cut is simulated
    /// with every remaining buffer, and any buffer the simulated bake could not remove (it would split
    /// the ground, or runs off the navmesh) is left out too.</para>
    /// </summary>
    public static class NavMeshBufferResolver {

        public const double DefaultGapClearance = 1.5;
        public const double DefaultAttachTolerance = 0.5;

        public static void Resolve(NavMeshData stock, IList<NavMeshCutItem> items, IList<NavMeshRampPath>? ramps,
                                   double gapClearance = DefaultGapClearance,
                                   double attachTolerance = DefaultAttachTolerance) =>
            Resolve(stock, items, ramps, out _, gapClearance, attachTolerance);

        /// <summary>
        /// As <see cref="Resolve(NavMeshData, IList{NavMeshCutItem}, IList{NavMeshRampPath}, double, double)"/>,
        /// also handing back the simulated cut (ramps not built) when it already is the final one - no
        /// buffer was dropped by the simulation - so a preview need not simulate the same bake twice.
        /// </summary>
        public static void Resolve(NavMeshData stock, IList<NavMeshCutItem> items, IList<NavMeshRampPath>? ramps,
                                   out NavMeshData? finalCut,
                                   double gapClearance = DefaultGapClearance,
                                   double attachTolerance = DefaultAttachTolerance) {
            finalCut = null;
            bool any = false;
            foreach (NavMeshCutItem item in items) {
                if (!item.IsBuffer) continue;
                item.Dropped = "";
                any = true;
            }
            if (!any || stock == null) return;

            foreach (NavMeshCutItem buffer in items) {
                if (!buffer.IsBuffer) continue;
                foreach (NavMeshCutItem other in items) {
                    if (ReferenceEquals(other, buffer) || other.IsBuffer || other.IsDrawn) continue;
                    if (other.Owner == buffer.Owner) continue;
                    if (NavMeshCutCoverage.Distance(buffer.Corners, other.Corners) > gapClearance) continue;

                    bool joined = false;
                    foreach (NavMeshCutItem wall in items) {
                        if (wall.IsBuffer || wall.Owner != buffer.Owner) continue;
                        if (NavMeshCutCoverage.Distance(wall.Corners, other.Corners) <= attachTolerance) {
                            joined = true;
                            break;
                        }
                    }
                    if (joined) continue;

                    buffer.Dropped = "it would close the gap to " + (other.Label.Length > 0 ? other.Label : "a building");
                    break;
                }
            }

            try {
                var request = new NavMeshBakeRequest { KeepBackup = false, BuildRamps = false };
                Fill(request, items);
                if (ramps != null) request.Ramps.AddRange(ramps);
                NavMeshData simulated = stock.Clone();
                NavMeshBaker.Bake(simulated, request);

                var stockIndex = new NavMeshCutCoverage.Index(stock);
                var bakedIndex = new NavMeshCutCoverage.Index(simulated);
                bool droppedHere = false;
                foreach (NavMeshCutItem buffer in items) {
                    if (!buffer.IsBuffer || buffer.Dropped.Length > 0) continue;
                    if (NavMeshCutCoverage.Judge(stockIndex, bakedIndex, buffer.Corners, out _, out _)
                        != NavMeshCutVerdict.StillWalkable) continue;
                    buffer.Dropped = "the bake could not cut it without splitting the walkable ground";
                    droppedHere = true;
                }
                if (!droppedHere) finalCut = simulated;
            } catch (Exception ex) {
                // Without the simulation a buffer could take its wall down with it, so all of them go.
                foreach (NavMeshCutItem buffer in items) {
                    if (buffer.IsBuffer && buffer.Dropped.Length == 0)
                        buffer.Dropped = "its check failed (" + ex.Message + ")";
                }
            }
        }

        /// <summary>Adds every item the bake should cut: flat ones merged, drawn ones in their band, dropped buffers not at all.</summary>
        public static void Fill(NavMeshBakeRequest request, IEnumerable<NavMeshCutItem> items) {
            foreach (NavMeshCutItem item in items) {
                if (item.IsBuffer && item.Dropped.Length > 0) continue;
                if (item.IsDrawn) {
                    request.HeightLimitedCutouts.Add(new NavMeshHeightLimitedCutout {
                        Label = item.Label,
                        Corners = item.Corners,
                        MinZ = item.MinZ,
                        MaxZ = item.MaxZ,
                    });
                } else {
                    request.Cutouts.Add(item.Corners);
                }
            }
        }
    }
}
