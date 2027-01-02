using System.Globalization;
using Rask.Wire;

namespace Rask.Wasm.Tests.Hosting;

// Registered only in the worker's container, so a method can say which side ran it.
public sealed class WorkerSide;

// Held by a test and read by a method that must not finish until the test says so. One test at a time holds it: the
// tests that use it are in one class, and a class runs its tests one after another.
public sealed class Gate
{
    public static Gate Current { get; set; } = new();

    public ManualResetEventSlim Release { get; } = new();

    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource<bool> Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int? Thread { get; set; }

    public SynchronizationContext? Context { get; set; }
}

// A record the page's validator has rules for, carried to the worker.
public sealed record Applicant(string Name);

// The [OffThread] methods the tests call, each through the interceptor the build writes at its call site.
public static class OffThreadSamples
{
    [OffThread]
    public static Task<string> WhereAmI(string label) =>
        Task.FromResult($"{label} on the {(Ambient.Services?.GetService(typeof(WorkerSide)) is null ? "page" : "worker")} in {CultureInfo.CurrentCulture.Name}");

    [OffThread]
    public static Task<long> SumBytes(byte[] bytes) => Task.FromResult(bytes.Sum(static b => (long)b));

    [OffThread]
    public static Task<byte[]> Reversed(byte[] bytes) => Task.FromResult(bytes.Reverse().ToArray());

    // An HttpClient is the worker's own there, and the caller's anywhere else.
    [OffThread]
    public static Task<string> Shout(string word, byte[] echo, HttpClient http) =>
        Task.FromResult($"{word.ToUpperInvariant()} {echo.Length} {http.BaseAddress}");

    [OffThread]
    public static Task<string> Hire(Applicant applicant) => Task.FromResult("hired " + applicant.Name);

    [OffThread]
    public static Task Refuse(string field) =>
        throw new FieldsRefused([new FieldFailure("Not like that.", [field])]);

    [OffThread]
    public static Task<int> Break(string why) => throw new InvalidOperationException(why);

    // Waits on its token, as a method that yields can.
    [OffThread]
    public static async Task<int> WaitPolitely(int id, CancellationToken cancellationToken)
    {
        var gate = Gate.Current;
        gate.Entered.TrySetResult();
        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return id;
        }
        catch (OperationCanceledException)
        {
            gate.Cancelled.TrySetResult(true);
            throw;
        }
    }

    // Never yields, as a synchronous Xlsx.Read does.
    [OffThread]
    public static Task<int> Grind(int id)
    {
        var gate = Gate.Current;
        gate.Thread = Environment.CurrentManagedThreadId;
        gate.Context = SynchronizationContext.Current;
        gate.Entered.TrySetResult();
        gate.Release.Wait();
        return Task.FromResult(id);
    }

    // Whether the work in progress's cancellation is the call's own token.
    [OffThread]
    public static Task<bool> Hears(CancellationToken cancellationToken) =>
        Task.FromResult(Current.Cancellation == cancellationToken && cancellationToken.CanBeCanceled);

    [OffThread]
    public static Task<FileDownload> Export(string name) =>
        Task.FromResult(FileDownload.FromBytes(name, "text/csv", "a;b\n1;2\n"u8.ToArray()));

    [OffThread]
    public static Task<int> GiveUp(string why) => throw new OperationCanceledException(why);

    // Throws, in the worker, the refusal its kind names: an app's Conflict, NotFound or Forbidden, or Rask's own
    // [Authorize] refusal (Refuse throws the 422).
    [OffThread]
    public static Task Decline(string kind) => throw Refusal(kind);

    private static Exception Refusal(string kind) => kind switch
    {
        "conflict" => new SlotTaken(),
        "missing" => new NoSuchDock(),
        "refused" => new OnlyTheOffice(),
        _ => new NotAdmitted("Decline requires a signed-in user, and nobody is signed in.", isAuthenticated: false),
    };
}

// The page's own payload check: it refuses an applicant with no name before the call leaves the page.
internal sealed class NamesRequired : IPayloadValidator
{
    public int Asked { get; private set; }

    public ValueTask<IReadOnlyList<RequestValidationError>> Validate(object payload, IServiceProvider services)
    {
        Asked++;
        IReadOnlyList<RequestValidationError> errors = payload is Applicant { Name: "" }
            ? [new RequestValidationError("Name", "Name them.")]
            : [];
        return ValueTask.FromResult(errors);
    }
}

public sealed class SlotTaken() : Conflict([new FieldFailure("The slot is taken.", ["Slot"], Marked: ["Dock"], Source: "rules")])
{
    public override string Sentence => "The slot is taken.";
}

public sealed class NoSuchDock : NotFound
{
    public override string Sentence => "There is no such dock.";
}

public sealed class OnlyTheOffice : Forbidden
{
    public override string Sentence => "Only the office may close it.";
}
