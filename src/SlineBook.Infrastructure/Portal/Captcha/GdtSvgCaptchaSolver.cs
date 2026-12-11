using System.Collections.Frozen;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Common;
using SlineBook.Application.Portal;

namespace SlineBook.Infrastructure.Portal.Captcha;

/// <summary>
/// Reads the CAPTCHA that hoadondientu.gdt.gov.vn serves as SVG. Ported from SlineEtax, which reads the same portal.
/// <para>
/// The portal draws each character as its own path. The coordinates change every time, but the sequence of drawing
/// commands does not, so stripping everything except the letters and hashing what is left identifies the character.
/// A drawing that is not in the table fails the solve; it is never guessed, because a wrong answer costs a login
/// attempt at the portal.
/// </para>
/// </summary>
public sealed partial class GdtSvgCaptchaSolver(ILogger<GdtSvgCaptchaSolver>? logger = null) : IPortalCaptchaSolver
{
    /// <summary>
    /// Ten hex digits of the MD5 of the drawing commands → the character, for the 61 the portal uses.
    /// Lowercase <c>l</c> is deliberately absent: it cannot be told apart from <c>1</c>.
    /// Keys are lowercase; the comparer is case-insensitive because the digest is written in upper case.
    /// </summary>
    private static readonly FrozenDictionary<string, char> GlyphHashes = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase)
    {
        ["83307c888f"] = '0',
        ["ec35e802f9"] = '1',
        ["4c94c15f3a"] = '2',
        ["123b4231e1"] = '3',
        ["7e85dfde82"] = '4',
        ["7cddfdecca"] = '5',
        ["8a5c3c11fc"] = '6',
        ["ee7c401a4b"] = '7',
        ["9f155a7280"] = '8',
        ["eb73643a39"] = '9',
        ["eb3f69259f"] = 'A',
        ["ae8dda88ed"] = 'B',
        ["e230c412ce"] = 'C',
        ["5b9578436c"] = 'D',
        ["c146dd88fd"] = 'E',
        ["f5fd440da8"] = 'F',
        ["3a5c961699"] = 'G',
        ["5a03940543"] = 'H',
        ["7a47694111"] = 'I',
        ["4fb3729fa5"] = 'J',
        ["5e61d7fa0e"] = 'K',
        ["3f2499e1f6"] = 'L',
        ["79c58b651e"] = 'M',
        ["6da6a59f16"] = 'N',
        ["46f50961e2"] = 'O',
        ["849c0afd9d"] = 'P',
        ["7615739a4f"] = 'Q',
        ["5656ff4901"] = 'R',
        ["96bb6ba963"] = 'S',
        ["186670f926"] = 'T',
        ["b729c18b2c"] = 'U',
        ["599a230864"] = 'V',
        ["bb953d3bfb"] = 'W',
        ["f2e50e28ed"] = 'X',
        ["eec7fa21da"] = 'Y',
        ["43d09c777e"] = 'Z',
        ["66e5dfa52a"] = 'a',
        ["0dfa0e0275"] = 'b',
        ["75be6284ac"] = 'c',
        ["dda7ea90ab"] = 'd',
        ["30491b46f4"] = 'e',
        ["093099654a"] = 'f',
        ["53b7977970"] = 'g',
        ["706ffde407"] = 'h',
        ["c419cfb2b2"] = 'i',
        ["3556efddbb"] = 'j',
        ["0a9d9b19f6"] = 'k',
        ["05ab1e4b04"] = 'm',
        ["4915687033"] = 'n',
        ["d7d0b7c02c"] = 'o',
        ["52c5be57d2"] = 'p',
        ["0d48094d1d"] = 'q',
        ["e43d0fb810"] = 'r',
        ["990b516b14"] = 's',
        ["46ad7dd107"] = 't',
        ["a3744c91d7"] = 'u',
        ["d6d91a4279"] = 'v',
        ["2202d1df0f"] = 'w',
        ["76e7d74a77"] = 'x',
        ["3270e24825"] = 'y',
        ["896fe15f43"] = 'z',
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>The characters the portal draws; the manual-entry fallback only accepts these.</summary>
    public static IReadOnlyCollection<char> KnownCharacters => GlyphHashes.Values;

    /// <inheritdoc />
    public Result<string> Solve(string svgMarkup)
    {
        if (string.IsNullOrWhiteSpace(svgMarkup))
        {
            return new Error("portal.captcha_empty", PortalTexts.CaptchaEmpty);
        }

        var characters = new List<(float X, char Character)>();
        foreach (Match path in PathTag().Matches(svgMarkup))
        {
            var attributes = ReadAttributes(path.Groups[1].Value);

            // "fill=none" is the background rectangle and the noise strokes, never a character.
            if (attributes.TryGetValue("fill", out var fill) && string.Equals(fill, "none", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!attributes.TryGetValue("d", out var drawing) || string.IsNullOrWhiteSpace(drawing))
            {
                continue;
            }

            var commands = NotALetter().Replace(drawing, string.Empty);
            if (commands.Length == 0)
            {
                continue;
            }

            var hash = GlyphHash(commands);
            if (!GlyphHashes.TryGetValue(hash, out var character))
            {
                // Debug level and no answer: the hash is what a later fix needs to extend the table when the
                // portal changes its font. See docs/handoff/tai-hoa-don-tu-cong-thue.md.
                logger?.LogDebug("Portal CAPTCHA drawing {Hash} is not in the table.", hash);
                return new Error("portal.captcha_unrecognized", PortalTexts.CaptchaUnrecognized);
            }

            characters.Add((FirstX(drawing), character));
        }

        if (characters.Count == 0)
        {
            return new Error("portal.captcha_empty", PortalTexts.CaptchaEmpty);
        }

        // The portal draws left to right. OrderBy is a stable sort, so equal coordinates keep their order.
        return Result.Success(string.Concat(characters.OrderBy(c => c.X).Select(c => c.Character)));
    }

    private static string GlyphHash(string commands)
    {
        // MD5 is used as a stable fingerprint of a short drawing, not as a security primitive.
#pragma warning disable CA5351
        var digest = MD5.HashData(Encoding.ASCII.GetBytes(commands));
#pragma warning restore CA5351
        return Convert.ToHexString(digest)[..10];
    }

    private static float FirstX(string drawing)
    {
        var match = FirstMoveX().Match(drawing);
        return match.Success
            && float.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                ? x
                : 0f;
    }

    private static Dictionary<string, string> ReadAttributes(string tag)
    {
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match attribute in Attribute().Matches(tag))
        {
            attributes[attribute.Groups[1].Value] = attribute.Groups[2].Value;
        }

        return attributes;
    }

    [GeneratedRegex(@"<path\b([^>]*)/?>", RegexOptions.IgnoreCase)]
    private static partial Regex PathTag();

    [GeneratedRegex(@"([\w-]+)\s*=\s*""([^""]*)""")]
    private static partial Regex Attribute();

    [GeneratedRegex(@"[^A-Za-z]+")]
    private static partial Regex NotALetter();

    [GeneratedRegex(@"M\s*(-?\d*\.?\d+(?:e-?\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex FirstMoveX();
}
