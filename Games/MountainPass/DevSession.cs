using System.Reflection.Metadata;

[assembly: MetadataUpdateHandler(typeof(DevSession))]

internal static class DevSession
{
    private static bool enabled;
    private static int revision;
    private static int displayed = -1;

    public static void Start()
    {
        if (!MetadataUpdater.IsSupported)
            throw new InvalidOperationException("Start dev mode with mountain-pass.cmd --dev or mountain-race.cmd --dev.");
        enabled = true;
        Console.WriteLine($"Hot Reload enabled for Mountain Pass host {Environment.ProcessId}.");
    }

    public static void UpdateApplication(Type[]? updatedTypes)
    {
        Interlocked.Increment(ref revision);
    }

    public static string Caption(int tick)
    {
        if (!enabled) return "";
        int current = Volatile.Read(ref revision);
        string label = $"DEV {current}";
        if (displayed != current)
        {
            displayed = current;
            Console.WriteLine($"{label}  host {Environment.ProcessId}  stage tick {tick}");
        }
        return label + "  •  ";
    }
}
