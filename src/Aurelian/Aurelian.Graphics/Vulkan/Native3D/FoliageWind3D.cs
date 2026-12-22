using System.Numerics;
using Aurelian.Rendering.Contracts.Models;

namespace Aurelian.Graphics.Vulkan.Native3D;

/// <summary>Horizontal wind in XZ, magnitude 0..1. Time is simulation time in seconds.</summary>
public readonly record struct FoliageWind3D(Vector2 Direction, float Time)
{
    internal void Validate()
    {
        if (!float.IsFinite(Time) || !(Direction.LengthSquared() <= 1.000001f))
        {
            throw new ArgumentOutOfRangeException(nameof(Direction), "Wind needs finite time and magnitude at most one.");
        }
    }

    internal void Pack(Span<float> target, ModelMaterial material)
    {
        target[0] = Direction.X;
        target[1] = Direction.Y;
        target[2] = Time;
        target[3] = material.WindFlexibility;
    }
}
