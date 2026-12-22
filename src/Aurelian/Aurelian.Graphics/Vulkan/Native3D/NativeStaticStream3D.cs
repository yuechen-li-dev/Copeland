using System.Numerics;
using Aurelian.Rendering.Contracts.Models;

namespace Aurelian.Graphics.Vulkan.Native3D;

/// <summary>
/// Prepack immutable, overlapping raster windows on a worker. One stream represents a single
/// static world. Keep visible objects unchanged and add/remove only outside the view and shadow
/// range. Reset temporal history on a camera cut. No device access is needed to build a window.
/// </summary>
public sealed class NativeStaticStream3D
{
    private readonly ModelMaterial[] preload;

    /// <summary>Keep a small fixed palette resident even when the current window has no draws for a material.</summary>
    public NativeStaticStream3D(params ModelMaterial[] preload)
    {
        this.preload = preload.Distinct().ToArray();
        foreach (var material in this.preload) material.Validate();
    }

    public NativeInstanceSet3D Prepare(IEnumerable<SceneInstance3D> placements) => new(placements, this);

    internal sealed class Prepared
    {
        public NativeStaticStream3D Owner { get; }
        public ModelMaterial[] RasterMaterials { get; }
        public Vector4[] Transforms { get; }
        public Vector4[] InstanceBounds { get; }
        public VulkanClusterVisibility3D.Candidate[][] Candidates { get; }

        internal Prepared(NativeStaticStream3D owner, NativeInstanceSet3D window)
        {
            Owner = owner;
            RasterMaterials = owner.preload.Length == 0
                ? window.Materials : window.Materials.Union(owner.preload).ToArray();
            var groups = window.Groups;
            if (window.HasAnalytic || groups.Length > 128)
                throw new InvalidDataException("Static raster streaming requires triangles and at most 128 mesh/material groups.");
            long count = groups.Sum(group => (long)group.Length
                * (group[0].Mesh.LodRanges.Length > 1 ? 1 : (group[0].Mesh.Indices.Length + 383) / 384));
            if (count > 1_048_576)
                throw new InvalidDataException("AUR-VIS-003: Resident cluster candidates exceed the aggregate 1048576-command budget.");

            Transforms = GC.AllocateUninitializedArray<Vector4>(window.Count * 9);
            InstanceBounds = GC.AllocateUninitializedArray<Vector4>(window.Count);
            Candidates = new VulkanClusterVisibility3D.Candidate[groups.Length][];
            int first = 0;
            for (int i = 0; i < groups.Length; i++)
            {
                var group = groups[i];
                Candidates[i] = VulkanClusterVisibility3D.Pack(group, (uint)first);
                // All clusters of one placement carry the same wind-expanded sphere.
                int clustersPerInstance = Candidates[i].Length / group.Length;
                int candidate = 0;
                foreach (var instance in group)
                {
                    InstanceBounds[first] = Candidates[i][candidate].InstanceSphere;
                    candidate += clustersPerInstance;
                    var world = instance.Transform;
                    Matrix4x4.Invert(world, out var inverse);
                    int offset = first * 9;
                    VulkanRetainedModels3D.Store(Transforms, offset, world);
                    VulkanRetainedModels3D.Store(Transforms, offset + 3, world);
                    VulkanRetainedModels3D.Store(Transforms, offset + 6, Matrix4x4.Transpose(inverse));
                    first++;
                }
            }
        }

        // Overlapping windows retain spatial order within each mesh group. Drop
        // invisible prefixes and suffixes without compacting or changing draw order.
        internal static (uint First, uint Count) ShadowRange(ReadOnlySpan<Vector4> bounds,
            ReadOnlySpan<Vector4> planes, uint first, uint count)
        {
            uint end = first + count;
            while (first < end && Outside(bounds[(int)first], planes)) first++;
            while (end > first && Outside(bounds[(int)end - 1], planes)) end--;
            return (first, end - first);
        }

        private static bool Outside(Vector4 sphere, ReadOnlySpan<Vector4> planes)
        {
            var center = sphere with { W = 1 };
            foreach (var plane in planes)
            {
                if (Vector4.Dot(center, plane) < -sphere.W - .001f) return true;
            }
            return false;
        }
    }
}
