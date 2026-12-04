using Rask.Cqrs;
using Rask.Wire;

namespace Rask;

/// <summary>Rask's own <see cref="UnprocessableContent" />: the failures a rule, an index or a value object named.</summary>
internal sealed class FieldsRefused : UnprocessableContent
{
    private readonly string _sentence;

    internal FieldsRefused(IReadOnlyList<FieldFailure> failures, Exception? innerException = null)
        : base(failures, innerException) =>
        _sentence = RefusalSentences.Said(failures, "The request failed validation.");

    internal FieldsRefused(IReadOnlyList<RequestValidationError> errors)
        : this(FieldFailureMap.FromErrors(errors))
    {
    }

    internal FieldsRefused(string sentence, Exception? innerException = null)
        : base(null, innerException) =>
        _sentence = sentence;

    public override string Sentence => _sentence;
}
