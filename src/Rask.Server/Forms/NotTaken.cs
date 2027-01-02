namespace Rask.Server.Forms;

/// <summary>Why a posted form was not run. For the log; the reader is told one of two sentences.</summary>
internal enum NotTaken
{
    None,

    /// <summary>It carried no stamp, or one that did not open for this reader.</summary>
    NoStamp,

    /// <summary>Its stamp is another page's.</summary>
    AnotherPage,

    /// <summary>Who the reader is now could not be asked, or they are signed out.</summary>
    NotAsked,

    /// <summary>It was typed in another tenant.</summary>
    AnotherTenant,

    /// <summary>What the page showed has changed since.</summary>
    ChangedMeanwhile,

    /// <summary>The page has no such form now.</summary>
    FormGone,
}
