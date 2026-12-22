namespace Aurelian.Graphics.Vulkan.Native3D;

internal sealed unsafe partial class VulkanRetainedModels3D
{
    private bool streaming;

    private void UploadStream(NativeInstanceSet3D window)
    {
        var data = window.StreamData!;
        bool changed = !streaming || !ReferenceEquals(window, resident);
        if (changed)
        {
            if (!streaming)
            {
                RetireTopology();
                BindlessActive = false;
                VisibilityBufferActive = false;
                HierarchicalZActive = false;
                previous.Clear();
            }
            Array.Clear(residentSlots);
            ReplaceGroups(window, data);
            streaming = true;
            resident = window;
            topologyAdmissions++;
        }

        // A submission can still be reading the other slot. Populate it lazily when its
        // own fence signals, even if the next window arrives before both slots were drawn.
        bool upload = !residentSlots[frames.Slot];
        if (upload)
        {
            WriteTransforms(data.Transforms, window.Count);
            if (!changed)
            {
                foreach (var group in visibility) group.RefreshStaticSlot();
            }
            residentSlots[frames.Slot] = true;
        }
        Statistics = new(window.Count, groups.Count, uploadedMeshes, uploadedBytes,
            upload ? (long)window.Count * InstanceBytes : 0, residentBytes)
        {
            CpuVisitedInstances = 0,
            TopologyAdmissions = topologyAdmissions,
            MotionReuses = motionReuses,
            IndirectGroups = visibility.Count,
        };
        uploadedMeshes = 0;
        uploadedBytes = 0;
    }

    private void ReplaceGroups(NativeInstanceSet3D window, NativeStaticStream3D.Prepared data)
    {
        TrimMeshes(window.Groups.Select(group => group[0].Mesh).ToHashSet());

        var kernels = cullingKernels ??= new(plant, programs.Visibility!, null);
        // Candidate buffers contain all mesh-specific input. A group can reuse the
        // smallest available allocation that fits, regardless of species or draw order.
        var available = visibility.OrderBy(group => group.Capacity).ToList();
        visibility.Clear();
        groups.Clear();
        TriangleCount = 0;
        uint first = 0;
        try
        {
            for (int i = 0; i < window.Groups.Length; i++)
            {
                var group = window.Groups[i];
                var mesh = group[0].Mesh;
                Prepare(mesh, streamed: true);
                var gpu = meshes[mesh];
                groups.Add(new(gpu, group[0].Material, first, (uint)group.Length));
                TriangleCount = checked(TriangleCount + (int)gpu.IndexCount / 3 * group.Length);

                var packed = data.Candidates[i];
                int index = available.FindIndex(item => item.Capacity >= packed.Length);
                if (index < 0)
                {
                    visibility.Add(new(plant, allocator, commands, fences, frames, kernels, group, first, packed));
                }
                else
                {
                    var reusable = available[index];
                    reusable.ReplaceStatic(packed);
                    visibility.Add(reusable);
                    available.RemoveAt(index);
                }
                first += (uint)group.Length;
            }
            TrimCutoutBindings();
        }
        finally
        {
            foreach (var group in available) frames.Retire(group);
        }
    }
}
