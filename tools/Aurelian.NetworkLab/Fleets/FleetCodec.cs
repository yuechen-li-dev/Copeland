using Dominatus.RTSBenchmark.Simulation;

namespace Aurelian.NetworkLab;

internal sealed class FleetCodec : ISessionCodec<byte[], FleetOrder>
{
    public int WriteView(byte[] value, Span<byte> destination)
    {
        value.CopyTo(destination);
        return value.Length;
    }

    public int WriteIntent(FleetOrder value, Span<byte> destination)
    {
        destination[0] = (byte)value.Action;
        BinaryPrimitives.WriteInt32LittleEndian(destination[1..], value.Target);
        return 5;
    }

    public bool ReadView(ReadOnlySpan<byte> source, out byte[] value)
    {
        value = [];
        int body = source.Length - FleetBattle.Header;
        if (body < 2 * FleetBattle.Record || body % FleetBattle.Record != 0 || body > 64 * FleetBattle.Record)
            return false;
        value = source.ToArray();
        return true;
    }

    public bool ReadIntent(ReadOnlySpan<byte> source, out FleetOrder value)
    {
        value = default;
        if (source.Length != 5) return false;
        value = new((ShipActionType)source[0], BinaryPrimitives.ReadInt32LittleEndian(source[1..]));
        return true;
    }
}
