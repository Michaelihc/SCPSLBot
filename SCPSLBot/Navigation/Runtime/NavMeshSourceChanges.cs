using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SCPSLBot.Navigation.Runtime
{
    // Track both extents of a moving source. A removal must also rebuild the tile it left behind.
    internal sealed class NavMeshSourceChanges
    {
        private readonly struct Entry
        {
            public readonly NavMeshBuildSource Source;
            public readonly ulong Hash;
            public readonly Bounds Bounds;
            public Entry(NavMeshBuildSource source, ulong hash, Bounds bounds)
            {
                Source = source;
                Hash = hash;
                Bounds = bounds;
            }
        }

        private Dictionary<(bool Modifier, int Owner, int Part), Entry> committed = new();
        private Dictionary<(bool Modifier, int Owner, int Part), Entry> current = new();
        private readonly List<(bool Modifier, int Owner, int Part)> keys = new();
        private readonly List<Bounds> changedBounds = new();
        private readonly HashSet<Vector2Int> blocks = new();
        public string Summary { get; private set; } = string.Empty;
        public bool Changed => changedBounds.Count != 0 || blocks.Count != 0;

        public void Clear()
        {
            committed.Clear();
            current.Clear();
            keys.Clear();
            changedBounds.Clear();
            blocks.Clear();
        }

        public void Commit()
        {
            blocks.Clear();
            (committed, current) = (current, committed);
            current.Clear();
        }

        public void Capture(List<NavMeshBuildSource> sources, Bounds world)
        {
            current.Clear();
            keys.Clear();
            changedBounds.Clear();
            int added = 0, moved = 0, removed = 0;
            foreach (var source in sources)
            {
                var component = source.component;
                var asset = source.sourceObject;
                int assetId = asset != null ? asset.GetInstanceID() : 0;
                int owner = component != null ? component.GetInstanceID() : assetId;
                var key = (Modifier: source.shape == NavMeshBuildSourceShape.ModifierBox, Owner: owner, Part: 0);
                // Unity can emit more than one shape for the same component.
                while (current.ContainsKey(key)) key.Part++;
                var hash = Fingerprint(source, assetId);
                bool existed = committed.TryGetValue(key, out var old);
                if (existed && old.Hash == hash)
                {
                    current.Add(key, new Entry(source, hash, old.Bounds));
                }
                else
                {
                    var bounds = SourceBounds(source, component, asset, world);
                    current.Add(key, new Entry(source, hash, bounds));
                    changedBounds.Add(bounds);
                    if (existed)
                    {
                        changedBounds.Add(old.Bounds);
                        moved++;
                    }
                    else added++;
                }
                keys.Add(key);
            }
            foreach (var pair in committed)
            {
                if (current.ContainsKey(pair.Key)) continue;
                changedBounds.Add(pair.Value.Bounds);
                removed++;
            }
            Summary = $"added={added} removed={removed} changed={moved}";
            if (Changed) keys.Sort();
        }

        public void CopySources(List<NavMeshBuildSource> output, Bounds? region = null)
        {
            output.Clear();
            foreach (var key in keys)
            {
                var entry = current[key];
                if (!region.HasValue || entry.Bounds.Intersects(region.Value))
                    output.Add(entry.Source);
            }
        }

        // Both the initial bake and the patches share a world-aligned grid and an identity NavMeshData transform.
        public static Bounds AlignToGrid(Bounds region, float size)
        {
            var min = region.min;
            var max = region.max;
            min.x = Mathf.Floor(min.x / size) * size;
            min.z = Mathf.Floor(min.z / size) * size;
            max.x = Mathf.Ceil(max.x / size) * size;
            max.z = Mathf.Ceil(max.z / size) * size;
            region.SetMinMax(min, max);
            return region;
        }

        public void GetPatches(Bounds world, float blockSize, float border, List<Bounds> output)
        {
            // Retain patches until publication, including any already applied before a failed update.
            output.Clear();
            foreach (var dirty in changedBounds)
            {
                var expanded = dirty;
                expanded.Expand(2 * border);
                if (!expanded.Intersects(world)) continue;
                var min = Vector3.Max(expanded.min, world.min);
                var max = Vector3.Min(expanded.max, world.max);
                for (int x = Mathf.FloorToInt(min.x / blockSize); x < Mathf.CeilToInt(max.x / blockSize); x++)
                {
                    for (int z = Mathf.FloorToInt(min.z / blockSize); z < Mathf.CeilToInt(max.z / blockSize); z++)
                        blocks.Add(new Vector2Int(x, z));
                }
            }
            foreach (var block in blocks)
            {
                // Unity updates fully enclosed tiles. Include their edges despite floating-point rounding.
                var region = new Bounds();
                region.SetMinMax(new Vector3(block.x * blockSize - 0.01f, world.min.y - 0.01f, block.y * blockSize - 0.01f),
                    new Vector3((block.x + 1) * blockSize + 0.01f, world.max.y + 0.01f, (block.y + 1) * blockSize + 0.01f));
                output.Add(region);
            }
        }

        private static Bounds SourceBounds(NavMeshBuildSource source, Component component, UnityEngine.Object asset, Bounds world)
        {
            if (component is Collider collider) return collider.bounds;
            var local = new Bounds(Vector3.zero, source.size);
            if (asset is UnityEngine.Mesh mesh) local = mesh.bounds;
            else if (source.shape != NavMeshBuildSourceShape.ModifierBox) return world;
            var m = source.transform;
            var x = m.MultiplyVector(Vector3.right * local.extents.x);
            var y = m.MultiplyVector(Vector3.up * local.extents.y);
            var z = m.MultiplyVector(Vector3.forward * local.extents.z);
            var extents = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            return new Bounds(m.MultiplyPoint3x4(local.center), 2 * extents);
        }

        private static ulong Fingerprint(NavMeshBuildSource source, int assetId)
        {
            const ulong prime = 1099511628211UL;
            ulong hash = 14695981039346656037UL;
            void Mix(int n) => hash = unchecked((hash ^ (uint)n) * prime);
            Mix((int)source.shape);
            Mix(source.area);
            Mix(assetId);
            var size = source.size;
            Mix(Mathf.RoundToInt(size.x * 100));
            Mix(Mathf.RoundToInt(size.y * 100));
            Mix(Mathf.RoundToInt(size.z * 100));
            var matrix = source.transform;
            for (int col = 0; col < 4; col++)
            for (int row = 0; row < 3; row++)
                Mix(Mathf.RoundToInt(matrix[row, col] * 100));
            return hash;
        }
    }
}
