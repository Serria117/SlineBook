namespace SlineBook.Application.Portal;

/// <summary>One CAPTCHA as the portal drew it, ready to be shown when the automatic reader cannot help.</summary>
public sealed record PortalCaptchaChallenge(string Key, string Svg);

/// <summary>Why the reader asks the user to type the characters.</summary>
public enum PortalCaptchaAskReason
{
    /// <summary>The drawings were not recognised, which usually means the portal changed its font.</summary>
    NotRecognised,

    /// <summary>The portal rejected the answer it was given.</summary>
    Rejected,
}

/// <summary>
/// Asks the user to type a CAPTCHA; the fetch dialog implements this. Returning null cancels the whole fetch
/// (ADR-062: the automatic reader stops asking the portal after three failures).
/// </summary>
public interface ICaptchaAnswerPrompter
{
    Task<string?> AskAsync(PortalCaptchaChallenge challenge, PortalCaptchaAskReason reason, CancellationToken cancellationToken);
}
