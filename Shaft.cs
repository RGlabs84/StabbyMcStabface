using System.Collections.Generic;
using UnityEngine;

namespace StabbyMcStabface
{
    /// <summary>
    /// The shaft of a polearm model as a line: where it runs, which way, and how long the model is along it. A box around
    /// the whole model is not enough: a shaft modelled at a slant, or a head that is a mesh of its own, tilts the box's long
    /// side, and a hand half a metre down the shaft then misses it.
    /// </summary>
    internal static class Shaft
    {
        private const float Radius = 0.03f;   // a shaft is thinner than this; a blade or a head reaches further out

        /// <summary>
        /// The line in the space of <paramref name="space"/>: <paramref name="centre"/> on the shaft, midway along the model,
        /// <paramref name="axis"/> a unit vector along it, <paramref name="length"/> the model's extent along it.
        /// From the vertices when the meshes can be read (a line fitted to the points, then again to the points close to
        /// it, so a blade does not lean it); otherwise from the longest single mesh's own long side.
        /// </summary>
        internal static bool Of(GameObject model, Transform space, out Vector3 centre, out Vector3 axis, out float length, out string how)
        {
            centre = axis = Vector3.zero;
            length = 0f;
            how = "nothing to measure";
            var points = new List<Vector3>();
            bool readable = true;
            MeshFilter longest = null;
            float longestSize = 0f;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (!mesh) continue;
                Matrix4x4 toSpace = space.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Vector3 size = mesh.bounds.size;
                Vector3 along = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
                float extent = toSpace.MultiplyVector(along * Vector3.Dot(size, along)).magnitude;
                if (extent > longestSize) { longestSize = extent; longest = filter; }
                if (!readable) continue;
                if (!mesh.isReadable) { readable = false; continue; }
                foreach (Vector3 v in mesh.vertices) points.Add(toSpace.MultiplyPoint3x4(v));
            }

            if (readable && points.Count >= 8)
            {
                how = $"from {points.Count} vertices";
                return Fit(points, out centre, out axis, out length);
            }
            if (longest == null) return false;
            Matrix4x4 m = space.worldToLocalMatrix * longest.transform.localToWorldMatrix;
            Bounds b = longest.sharedMesh.bounds;
            Vector3 s = b.size;
            Vector3 l = s.x >= s.y && s.x >= s.z ? Vector3.right : s.y >= s.z ? Vector3.up : Vector3.forward;
            Vector3 a = m.MultiplyPoint3x4(b.center - l * Vector3.Dot(s, l) / 2f);
            Vector3 z = m.MultiplyPoint3x4(b.center + l * Vector3.Dot(s, l) / 2f);
            centre = (a + z) / 2f;
            axis = (z - a).normalized;
            length = Vector3.Distance(a, z);
            how = $"from the mesh '{longest.sharedMesh.name}' (its vertices cannot be read)";
            return length > 0.01f;
        }

        private static bool Fit(List<Vector3> all, out Vector3 centre, out Vector3 axis, out float length)
        {
            List<Vector3> kept = all;
            Vector3 mean = Mean(kept);
            axis = Principal(kept, mean);
            for (int pass = 0; pass < 4; pass++)
            {
                var distances = new List<float>(all.Count);
                foreach (Vector3 p in all) distances.Add(Across(p, mean, axis));
                var sorted = new List<float>(distances);
                sorted.Sort();
                // the first pass keeps the nearest fifth; once the line has settled on the shaft, only the shaft itself
                float keep = pass == 0 ? Mathf.Max(Radius, sorted[sorted.Count / 5]) : Radius;
                var near = new List<Vector3>();
                for (int i = 0; i < all.Count; i++)
                    if (distances[i] <= keep) near.Add(all[i]);
                if (near.Count < 8) break;
                kept = near;
                mean = Mean(kept);
                axis = Principal(kept, mean, axis);
            }
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (Vector3 p in all)
            {
                float d = Vector3.Dot(p - mean, axis);
                if (d < lo) lo = d;
                if (d > hi) hi = d;
            }
            centre = mean + axis * ((lo + hi) / 2f);
            length = hi - lo;
            return length > 0.01f;
        }

        private static float Across(Vector3 p, Vector3 mean, Vector3 axis)
        {
            Vector3 d = p - mean;
            return (d - Vector3.Dot(d, axis) * axis).magnitude;
        }

        private static Vector3 Mean(List<Vector3> points)
        {
            Vector3 sum = Vector3.zero;
            foreach (Vector3 p in points) sum += p;
            return sum / points.Count;
        }

        // the direction the points spread furthest along (power iteration on their covariance)
        private static Vector3 Principal(List<Vector3> points, Vector3 mean, Vector3? start = null)
        {
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (Vector3 p in points)
            {
                Vector3 d = p - mean;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z;
                yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
            Vector3 v = start ?? new Vector3(1f, 0.7f, 0.4f);
            for (int i = 0; i < 40; i++)
            {
                Vector3 n = new Vector3(xx * v.x + xy * v.y + xz * v.z, xy * v.x + yy * v.y + yz * v.z, xz * v.x + yz * v.y + zz * v.z);
                if (n.sqrMagnitude < 1e-12f) break;
                v = n.normalized;
            }
            return v.normalized;
        }
    }
}
