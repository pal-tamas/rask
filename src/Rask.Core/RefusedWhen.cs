using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Rask.Values;
using Rask.Wire;

namespace Rask;

/// <summary>
///     A step's refusal in one line, with no class of its own: <c>Conflict.When(Closed, Texts.Closed);</c> refuses the row
///     as a whole, <c>UnprocessableContent.When(lastDay &lt; firstDay, () =&gt; lastDay, Texts.EndsBeforeStart);</c> under
///     one field.
/// </summary>
/// <remarks>
///     The same refusal a <c>throw new X()</c> of a case of the app's own is — nothing saved, the sentence said where the
///     request came from — for a case that carries nothing but its sentence (RASK373 rewrites one).
/// </remarks>
public static class RefusedWhen
{
    extension(Conflict)
    {
        /// <summary>
        ///     Refuses the request as a whole while <paramref name="condition" /> holds, and lets the step go on otherwise:
        ///     <c>Conflict.When(FiledOn is not null, Texts.AlreadyFiled);</c> — a <c>409</c>, a toast, the form's own message.
        /// </summary>
        /// <param name="condition">Whether the step cannot go ahead as things stand.</param>
        /// <param name="sentence">Why, written for the person who asked.</param>
        /// <exception cref="Conflict">When <paramref name="condition" /> holds, saying <paramref name="sentence" />.</exception>
        /// <exception cref="ArgumentException"><paramref name="sentence" /> is blank.</exception>
        public static void When([DoesNotReturnIf(true)] bool condition, string sentence)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(sentence);
            if (condition)
            {
                throw new SaidConflict(sentence);
            }
        }
    }

    extension(UnprocessableContent)
    {
        /// <summary>
        ///     Refuses what was sent while <paramref name="condition" /> holds, the sentence under the field
        ///     <paramref name="field" /> names, and lets the step go on otherwise:
        ///     <c>UnprocessableContent.When(lastDay &lt; firstDay, () =&gt; lastDay, Texts.EndsBeforeStart);</c> — a
        ///     <c>422</c> whose <c>errors</c> hold <c>LastDay</c>, the form's message under that input.
        /// </summary>
        /// <param name="condition">Whether the value cannot be taken.</param>
        /// <param name="field">
        ///     The field, named as <c>Problem.At</c> names one: a member of the aggregate (<c>() =&gt; LastDay</c>), a
        ///     parameter of the step (<c>() =&gt; lastDay</c> is <c>LastDay</c>), a row of a list
        ///     (<c>() =&gt; parts[i].Quantity</c> is <c>Parts[2].Quantity</c>).
        /// </param>
        /// <param name="sentence">What is wrong, written for the person who sent it.</param>
        /// <exception cref="UnprocessableContent">When <paramref name="condition" /> holds, under the field.</exception>
        /// <exception cref="ArgumentException">
        ///     <paramref name="sentence" /> is blank, or <paramref name="field" /> is not a chain of members and indexers.
        /// </exception>
        public static void When([DoesNotReturnIf(true)] bool condition, Expression<Func<object?>> field, string sentence)
        {
            ArgumentNullException.ThrowIfNull(field);
            ArgumentException.ThrowIfNullOrWhiteSpace(sentence);
            if (condition)
            {
                throw new FieldsRefused([new FieldFailure(sentence, [FieldPath.PathOf(field)])]);
            }
        }
    }
}
