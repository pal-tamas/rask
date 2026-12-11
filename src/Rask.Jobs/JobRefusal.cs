using Rask.Wire;

namespace Rask.Jobs;

// A write a job's handler ran said no — a Conflict, NotFound, UnprocessableContent or Forbidden the app threw, or Rask
// did. That is an answer, not a fault: the job ends refused with the sentence (the operator's board shows "Refused: …"),
// never tried again, since a retry would meet the same reason.
internal static class JobRefusal
{
    /// <summary>
    ///     Ends <paramref name="run" /> refused when <paramref name="thrown" /> is a refusal, and says whether it was.
    /// </summary>
    internal static bool Ends(JobRun run, Exception thrown)
    {
        if (RefusalSentences.Of(thrown) is not { } sentence)
        {
            return false;
        }

        run.Conclude(WorkState.Failed, sentence);
        return true;
    }
}
