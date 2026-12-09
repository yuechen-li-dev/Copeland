namespace Copeland.TS.Tests.TestSupport;

internal static class FlowExecutionCases
{
    public static IEnumerable<object[]> All()
    {
        yield return [Nested, 22];
        yield return [Failure, 108];
        yield return [Overflow, 12];
        yield return [Transition, 7];
        yield return [TransitionMatch, 127];
        yield return [LocalReplay, LocalReplayExpected];
        yield return [EnumReplay, EnumReplayExpected];
        yield return [VoidChild, 7];
        yield return [InvalidDepth, 2];
    }

    public const int EnumReplayExpected = 942942;
    public const string EnumReplay = """
        enum Packet { Quiet, Add(amount: int) }

        function Decode(index: int): Packet {
            if (index < 2) { return Packet.Add(index + 3); }
            return Packet.Quiet;
        }

        flow Counter(seed: int) -> int {
            board { index: int = 0; total: int = seed; }
            state Counting initial {
                const packet = Decode(board.index);
                board.index = board.index + 1;
                transition match packet {
                    Quiet => yield,
                    Add(amount) => { board.total = board.total + amount; transition Counting; },
                }
            }
        }

        function ReplayEnum(): int {
            let frame = Counter.start(2);
            for (let tick: int = 0; tick < 4; tick = tick + 1) {
                frame = Counter.step(frame);
            }
            return frame.board.total * 10 + frame.board.index;
        }

        function ObserveEnum(): int {
            let frame = Counter.start(2);
            const initial = frame;
            for (let tick: int = 0; tick < 4; tick = tick + 1) {
                frame = Counter.step(frame);
            }
            return initial.board.total * 10 + frame.board.total;
        }

        function DecodeAndLog(log: MutableArray<int>): Packet {
            log[0] = log[0] + 1;
            return Packet.Add(2);
        }

        flow Audited(log: MutableArray<int>) -> int {
            board { total: int = 0; }
            state Counting initial {
                transition match DecodeAndLog(log) {
                    Quiet => yield,
                    Add(amount) => { board.total = board.total + amount; yield; },
                }
            }
        }

        function ReplayAudited(): int {
            const log = MutableArray<int>(1);
            let frame = Audited.start(log);
            for (let tick: int = 0; tick < 2; tick = tick + 1) {
                frame = Audited.step(frame);
            }
            return frame.board.total * 10 + log[0];
        }

        function main(): int { return ReplayEnum() * 10000 + ObserveEnum() * 100 + ReplayAudited(); }
        """;

    public const int LocalReplayExpected = 323734;
    public const string LocalReplay = """
        flow Advance(seed: int) -> int {
            board { left: int = seed; right: int = 2; ticks: int = 0; }
            state First initial {
                board = { left: board.right, right: board.left + 1, ticks: board.ticks + 1 };
                if (board.ticks == 1) { transition Next; }
                board.left = -100;
                yield;
            }
            state Next {
                board.right = board.right + board.left;
                board.ticks = board.ticks + 1;
                yield;
            }
        }
        function Replay(): int {
            let frame = Advance.start(7);
            for (let tick: int = 0; tick < 3; tick = tick + 1) {
                frame = Advance.step(frame);
            }
            return frame.board.left * 100 + frame.board.right * 10 + frame.board.ticks;
        }
        function Observe(): int {
            let frame = Advance.start(7);
            const initial = frame;
            for (let tick: int = 0; tick < 3; tick = tick + 1) {
                frame = Advance.step(frame);
            }
            return initial.board.left * 100 + initial.board.right * 10 + frame.board.right;
        }
        flow Route() -> int {
            board { total: int = 1; }
            state Branch initial {
                if (board.total == 1) {
                    if (board.total < 2) { transition Done; }
                    board.total = 5;
                }
                board.total = 10;
                yield;
            }
            state Done { board.total = board.total + 1; yield; }
        }
        function NestedReplay(): int {
            let frame = Route.start();
            for (let tick: int = 0; tick < 2; tick = tick + 1) {
                frame = Route.step(frame);
            }
            return frame.board.total;
        }
        function main(): int { return Replay() * 1000 + Observe() + NestedReplay(); }
        """;

    private const string Nested = """
        enum Launch { Start, Stop }
        flow Leaf(count: int) -> int {
            board { remaining: int = count; }
            state Work initial {
                if (board.remaining == 0) { finish count; }
                board.remaining = board.remaining - 1;
                yield;
            }
        }
        flow Middle(count: int) -> int {
            board { seen: int = 0; }
            state Begin initial { push Leaf(count) -> Accept; }
            state Accept(value: int) {
                if (board.seen == 0) { board.seen = 1; yield; }
                finish value + 10;
            }
        }
        flow Root(count: int) -> int {
            stack 3;
            state Begin initial {
                transition match Launch.Start {
                    Start => { push Middle(count) -> Accept; },
                    Stop => yield,
                }
            }
            state Accept(value: int) { finish value + 10; }
        }
        function main(): int {
            const initial = Root.start(2);
            let frame = initial;
            let step: int = 0;
            while (step < 12) { frame = Root.step(frame); step = step + 1; }
            return match frame.outcome {
                case RootOutcome.Active => 100,
                case RootOutcome.Completed(value) => value + initial.depth - 1,
                case RootOutcome.Fault(code) => 200 + code,
            };
        }
        """;

    private const string Failure = """
        flow Leaf(input: int) -> int ! int {
            state Work initial { fail input; }
        }
        flow Middle(input: int) -> int ! int {
            state Begin initial { push Leaf(input) -> Accept ! Reject; }
            state Accept(value: int) { finish value; }
            state Reject(error: int) { fail error + 1; }
        }
        flow Root(input: int) -> int {
            state Begin initial { push Middle(input) -> Accept ! Reject; }
            state Accept(value: int) { finish value; }
            state Reject(error: int) { finish error + 100; }
        }
        function main(): int {
            let frame = Root.start(7);
            let step: int = 0;
            while (step < 8) { frame = Root.step(frame); step = step + 1; }
            return match frame.outcome {
                case RootOutcome.Active => 1000,
                case RootOutcome.Completed(value) => value,
                case RootOutcome.Fault(code) => 2000 + code,
            };
        }
        """;

    private const string Overflow = """
        flow Recursive(count: int) -> int {
            stack 2;
            state Begin initial { push Recursive(count + 1) -> Accept; }
            state Accept(value: int) { finish value; }
        }
        function main(): int {
            const initial = Recursive.start(0);
            const pushed = Recursive.step(initial);
            const overflow = Recursive.step(pushed);
            const unchanged = Recursive.step(overflow);
            return match unchanged.outcome {
                case RecursiveOutcome.Active => 100,
                case RecursiveOutcome.Completed(value) => 200,
                case RecursiveOutcome.Fault(code) => code * 10 + pushed.depth + initial.depth - 1,
            };
        }
        """;

    private const string Transition = """
        flow Once(input: int) -> int {
            board { count: int = 0; }
            state Begin initial { board.count = 1; transition Done; }
            state Done { finish input + board.count; }
        }
        function main(): int {
            const started = Once.start(6);
            const transitioned = Once.step(started);
            const completed = Once.step(transitioned);
            return match completed.outcome {
                case OnceOutcome.Active => 100,
                case OnceOutcome.Yielded => 200,
                case OnceOutcome.Completed(value) => value,
            };
        }
        """;

    private const string TransitionMatch = """
        enum Signal { Tick, Alert(strength: int), Reset }
        flow Guard(signal: Signal) -> int {
            board { score: int = 0; }
            state Wait initial {
                transition match signal {
                    Tick => yield,
                    Alert(strength) => { board.score = strength; transition Alerted; },
                    Reset => Done,
                }
            }
            state Alerted { finish board.score; }
            state Done { finish 20; }
        }
        function main(): int {
            let tick = Guard.step(Guard.start(Signal.Tick));
            let alert = Guard.step(Guard.start(Signal.Alert(7)));
            let reset = Guard.step(Guard.start(Signal.Reset));
            alert = Guard.step(alert);
            reset = Guard.step(reset);
            const idle: int = match tick.outcome {
                Active => 0, Yielded => 100, Completed(value) => 0,
            };
            const score: int = match alert.outcome {
                Active => 0, Yielded => 0, Completed(value) => value,
            };
            return idle + score + match reset.outcome {
                Active => 0, Yielded => 0, Completed(value) => value,
            };
        }
        """;

    private const string VoidChild = """
        flow Done() {
            state End initial { finish; }
        }
        flow Parent() -> int {
            state Begin initial { push Done() -> Accept; }
            state Accept { finish 7; }
        }
        function main(): int {
            let frame = Parent.start();
            frame = Parent.step(frame);
            frame = Parent.step(frame);
            frame = Parent.step(frame);
            return match frame.outcome {
                case ParentOutcome.Active => 100,
                case ParentOutcome.Completed(value) => value,
                case ParentOutcome.Fault(code) => 200,
            };
        }
        """;

    private const string InvalidDepth = """
        flow Child(input: int) -> int {
            state Work initial { finish input; }
        }
        flow Parent(input: int) -> int {
            stack 2;
            state Begin initial { push Child(input) -> Accept; }
            state Accept(value: int) { finish value; }
        }
        function main(): int {
            const started = Parent.start(7);
            const invalid = started with { depth: 99 };
            const rejected = Parent.step(invalid);
            return match rejected.outcome {
                case ParentOutcome.Active => 100,
                case ParentOutcome.Completed(value) => 200,
                case ParentOutcome.Fault(code) => code,
            };
        }
        """;
}
