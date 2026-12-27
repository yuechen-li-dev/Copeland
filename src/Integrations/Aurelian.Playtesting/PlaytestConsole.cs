using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Aurelian.Playtesting;

public static class PlaytestConsole
{
    public static void Print<TObservation>(TObservation observation, JsonTypeInfo<TObservation> metadata,
        TextWriter? output = null)
    {
        (output ?? Console.Out).WriteLine(JsonSerializer.Serialize(observation, metadata).Replace("\r", "").Replace("\n", ""));
    }

    public static void Shell<TObservation>(PlaytestRunner<TObservation> runner,
        TextReader? input = null, TextWriter? output = null)
        where TObservation : class
    {
        string? line;
        while ((line = (input ?? Console.In).ReadLine()) is not null)
        {
            if (line.Trim() == "exit")
            {
                break;
            }
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }
            TextWriter writer = output ?? Console.Out;
            TObservation observation;
            try
            {
                observation = runner.ExecuteLine(line);
            }
            catch (Exception error) when (error is FormatException or OverflowException or InvalidOperationException)
            {
                // Only interactive input can recover on the next line. Scripts still fail at the bad step.
                writer.WriteLine("{\"error\":" + JsonSerializer.Serialize(error.Message) + "}");
                continue;
            }
            runner.Print(observation, writer);
            if (runner.Quit)
            {
                break;
            }
        }
    }
}
