using System.Numerics;
using System.Text.Json;

internal static partial class ForestClearing
{
    private sealed partial class ForestDrive
    {
        private sealed class PredictionMetrics
        {
            private readonly record struct Estimate(long Sequence, int Tick, Vector3 Predicted, Vector3 Display, Vector3 Stale, int Epoch);
            private readonly Estimate[] estimates = new Estimate[64];
            private readonly List<float> predicted = [];
            private readonly List<float> displayed = [];
            private readonly List<float> contacts = [];
            private readonly List<float> takeover = [];
            private readonly HashSet<long> contactSnapshots = [];
            private long start;
            private float peak;
            private object? worst;
            private readonly List<float> displaySteps = [];
            private Vector3? previousPosition;
            private int previousEpoch;
            private int worstStepTick;
            private float maxStep;
            private readonly List<float> stale = [];
            private readonly List<float> delays = [];
            private readonly List<float> corrections = [];
            private readonly List<float> recovery = [];
            private int dropped;
            private int largest;
            private int resets;
            private int overflows;
            private int replayed;
            private int longest;
            private readonly List<float> rivalSteps = [];
            private readonly List<float> relativeSteps = [];
            private readonly List<float> pairedSteps = [];
            private int worstRelativeTick;
            private float largestRelativeError;
            private Vector3 previousRival;
            private bool previousPair;
            private long previousHorizon;
            private object? worstRivalStep;
            private float largestRivalError;

            public void ObserveDisplay(int tick, Vector3 position, int epoch, Vector3 rivalPosition,
                Vector3 velocity, Vector3 rivalVelocity, bool paired, long horizon)
            {
                if (previousPosition is { } previous && epoch == previousEpoch)
                {
                    float distance = Vector3.Distance(position, previous);
                    displaySteps.Add(distance);
                    if (distance > maxStep)
                    {
                        maxStep = distance;
                        worstStepTick = tick;
                    }
                    // Compare motion in world and chase-camera coordinates against
                    // one tick of actual travel. The predictor never reads this data.
                    var rivalError = rivalPosition - previousRival - rivalVelocity * Dt;
                    var playerError = position - previous - velocity * Dt;
                    rivalSteps.Add(rivalError.Length());
                    relativeSteps.Add((rivalError - playerError).Length());
                    if (paired && previousPair) pairedSteps.Add(rivalError.Length());
                    if (relativeSteps[^1] > largestRelativeError)
                    {
                        largestRelativeError = relativeSteps[^1];
                        worstRelativeTick = tick;
                    }
                    if (rivalError.Length() > largestRivalError)
                    {
                        largestRivalError = rivalError.Length();
                        worstRivalStep = new
                        {
                            Tick = tick,
                            Paired = paired,
                            ModeChanged = paired != previousPair,
                            PreviousLead = previousHorizon,
                            Lead = horizon,
                            ErrorMeters = largestRivalError,
                        };
                    }
                }
                previousPosition = position;
                previousRival = rivalPosition;
                previousPair = paired;
                previousHorizon = horizon;
                previousEpoch = epoch;
            }

            public void Sent(long sequence, int tick, Vector3 position, Vector3 display, Vector3 snapshot, int epoch)
            {
                estimates[sequence % estimates.Length] = new(sequence, tick, position, display, snapshot, epoch);
            }

            public void Start(long tick) => start = tick;

            public void Contact(long snapshot) => contactSnapshots.Add(snapshot);

            public void Ack(long sequence, int tick, long snapshot, Vector3 actual, int epoch)
            {
                if (sequence == 0) return;
                var estimate = estimates[sequence % estimates.Length];
                if (estimate.Sequence != sequence) return;
                if (epoch != estimate.Epoch)
                {
                    recovery.Add(Vector3.Distance(estimate.Predicted, actual));
                    return;
                }
                predicted.Add(Vector3.Distance(estimate.Predicted, actual));
                float error = Vector3.Distance(estimate.Display, actual);
                displayed.Add(error);
                bool contact = contactSnapshots.Contains(snapshot);
                if (contact) contacts.Add(error);
                if (sequence <= PredictionOptions.HistoryCapacity) takeover.Add(error);
                if (error > peak)
                {
                    peak = error;
                    worst = new
                    {
                        Sequence = sequence,
                        SentAt = estimate.Tick - start,
                        AppliedAt = snapshot - start,
                        ReceivedAt = tick - start,
                        Contact = contact,
                        PredictedMeters = predicted[^1],
                        SmoothedMeters = error,
                    };
                }
                stale.Add(Vector3.Distance(estimate.Stale, actual));
                delays.Add((tick - estimate.Tick) * 1000f / 120);
            }

            public void Correction(float distance, int count, bool reset, bool overflow)
            {
                if (reset) resets++;
                else corrections.Add(distance);
                if (overflow) overflows++;
                replayed += count;
                longest = Math.Max(longest, count);
            }

            public void Link(int lost, int bytes)
            {
                dropped += lost;
                largest = Math.Max(largest, bytes);
                Array.Clear(estimates);
            }

            private static object Distribution(List<float> values)
            {
                if (values.Count == 0) return new { Count = 0 };
                values.Sort();
                return new
                {
                    Count = values.Count,
                    Median = values[values.Count / 2],
                    P95 = values[(int)Math.Ceiling(values.Count * .95) - 1],
                    Max = values[^1],
                };
            }

            public object Report() => new
            {
                AckMs = Distribution(delays),
                UnpredictedMeters = Distribution(stale),
                PredictedMeters = Distribution(predicted),
                SmoothedMeters = Distribution(displayed),
                ContactSmoothedMeters = Distribution(contacts),
                TakeoverSmoothedMeters = Distribution(takeover),
                WorstEstimate = worst,
                DisplayStepMeters = Distribution(displaySteps),
                WorstStepTick = worstStepTick,
                RivalTravelErrorMeters = Distribution(rivalSteps),
                PairedRivalTravelErrorMeters = Distribution(pairedSteps),
                RelativeTravelErrorMeters = Distribution(relativeSteps),
                WorstRelativeTick = worstRelativeTick,
                WorstRivalStep = worstRivalStep,
                AcrossRecoveryMeters = Distribution(recovery),
                VisualOffsetMeters = Distribution(corrections),
                Replayed = replayed, LongestReplay = longest, Resets = resets, Overflows = overflows,
                Dropped = dropped, LargestDatagram = largest,
            };

            public bool Qualified => predicted.Count > 300 && overflows == 0 && largest is > 0 and <= 1200;
        }

        private sealed partial class Duel
        {
            private PiperDriver? testPilot;
            private RallyInput testControls;
            private int nextTestDecision;

            public bool Studying => options?.Study == true;

            // The policy supplies ordinary device samples, with a reproducible
            // steering challenge, handoff and explicit recovery through the live controls.
            public void StudyStep()
            {
                if (Ticks == 420) SetHuman(false);
                if (Ticks is >= 420 and < 540)
                {
                    Advance(default);
                    return;
                }
                if (Ticks == 540) SetHuman(true);
                if (Ticks == 760) RequestRecovery();
                if (Ticks >= nextTestDecision && channel.Latest is { } observation)
                {
                    testPilot ??= new PiperDriver();
                    testControls = testPilot.Think(observation.View.Road).Input(Ticks >= 540);
                    nextTestDecision = Ticks + Stride;
                }
                var input = testControls;
                if (Ticks is >= 300 and < 382)
                    input = RallyInput.Keys(false, true, true, false, false, false);
                Advance(input);
            }

            public void SaveStudy(string output)
            {
                if (metrics == null) throw new InvalidOperationException("Prediction study is not active.");
                var generation = channel.Seat.Generation;
                ClosePrediction();
                var report = new
                {
                    Stage = home.pack!.Name, Settings = options, Ticks, Generation = generation,
                    HumanInputs = humanInputs, PiperInputs = localInputs, RemoteInputs = remoteInputs,
                    ManualContactTicks = manualContacts, Recoveries = recoveries,
                    LocalMeters = home.progress, RivalMeters = there.Station,
                    Network = metrics.Report(),
                };
                Directory.CreateDirectory(output);
                string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(Path.Combine(output, "prediction.json"), json);
                Console.WriteLine(json);
                if (!metrics.Qualified || humanInputs == 0 || localInputs == 0 || remoteInputs == 0 ||
                    generation < 4 || recoveries == 0 || humanRecoveries != 1)
                    throw new InvalidDataException("Prediction run did not exercise both seats, replay and recovery.");
            }
        }

        private static void LinkPrediction(Duel race)
        {
            for (int i = 0; !race.Linked; i++)
            {
                if (i >= 1100) throw new TimeoutException("Prediction grid failed to link.");
                race.PumpGrid();
                Thread.Sleep(2);
            }
        }

        public void CheckPrediction(string output)
        {
            var race = duel!;
            race.Start();
            LinkPrediction(race);
            for (int i = 0; race.Ticks < 1500 && i < 2500; i++)
            {
                race.StudyStep();
                if (i % 5 == 0) Thread.Sleep(1);
            }
            if (race.Ticks < 1500) throw new TimeoutException("Prediction study stalled.");
            race.SaveStudy(output);
        }
    }
}
