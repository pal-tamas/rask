using Rask.Wire;

namespace Rask;

/// <summary>
///     A business refusal a test throws, as an app's own case of <see cref="Conflict" /> is: its sentence, and the fields
///     it names, if any.
/// </summary>
internal sealed class TestRefusal : Conflict
{
    private readonly string? _sentence;

    public TestRefusal()
        : this("The request was refused.")
    {
    }

    public TestRefusal(string sentence) => _sentence = sentence;

    public TestRefusal(string sentence, params string[] fields)
        : base([new FieldFailure(sentence, fields)]) =>
        _sentence = sentence;

    public TestRefusal(params FieldFailure[] failures)
        : base(failures) =>
        _sentence = string.Join(' ', failures.Select(static failure => failure.Message).Distinct(StringComparer.Ordinal));

    public override string Sentence => _sentence ?? "";
}
