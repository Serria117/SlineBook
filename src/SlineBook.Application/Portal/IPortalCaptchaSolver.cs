using SlineBook.Application.Common;

namespace SlineBook.Application.Portal;

/// <summary>
/// Reads the CAPTCHA the e-invoice portal (hoadondientu.gdt.gov.vn) asks for before it accepts a login or a search.
/// The portal draws it as SVG paths, so the characters are recognised in the application; no OCR service is involved.
/// A failure is not an exception: the caller fetches another CAPTCHA and retries.
/// </summary>
public interface IPortalCaptchaSolver
{
    /// <summary>Returns the characters of one CAPTCHA, left to right.</summary>
    Result<string> Solve(string svgMarkup);
}
