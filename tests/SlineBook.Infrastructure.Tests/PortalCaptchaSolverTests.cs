using System.Text.RegularExpressions;
using SlineBook.Infrastructure.Portal.Captcha;

namespace SlineBook.Infrastructure.Tests;

/// <summary>
/// Reading the SVG CAPTCHA of hoadondientu.gdt.gov.vn. The drawings can only come from the portal, so the fixture
/// is a page the portal really served (answer QE6AAR); no database.
/// </summary>
public sealed class PortalCaptchaSolverTests
{
    private static readonly GdtSvgCaptchaSolver Solver = new();

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Captcha", name);

    private static string[] DrawingTags(string svg) =>
        Regex.Matches(svg, @"<path\b[^>]*/?>")
            .Where(p => !p.Value.Contains("fill=\"none\"", StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Value)
            .ToArray();

    [Fact]
    public void Reads_a_captcha_the_portal_really_served()
    {
        var result = Solver.Solve(File.ReadAllText(Fixture("gdt-captcha.svg")));

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe("QE6AAR");
    }

    [Fact]
    public void The_character_set_has_the_sixty_one_characters_and_no_lowercase_l()
    {
        GdtSvgCaptchaSolver.KnownCharacters.Count.ShouldBe(61);
        GdtSvgCaptchaSolver.KnownCharacters.ShouldNotContain('l');
    }

    [Fact]
    public void Puts_the_characters_in_the_order_the_portal_drew_them()
    {
        // The same drawings in reverse order must still read left to right, by the x of their first move.
        var reversed = $"<svg>{string.Concat(DrawingTags(File.ReadAllText(Fixture("gdt-captcha.svg"))).Reverse())}</svg>";

        Solver.Solve(reversed).Value.ShouldBe("QE6AAR");
    }

    [Fact]
    public void Ignores_the_background_and_noise_paths_without_a_fill()
    {
        var svg = $"<svg><path fill=\"none\" stroke=\"#ccc\" d=\"M0 25h150\"/>{string.Concat(DrawingTags(File.ReadAllText(Fixture("gdt-captcha.svg"))))}</svg>";

        Solver.Solve(svg).Value.ShouldBe("QE6AAR");
    }

    [Fact]
    public void Fails_instead_of_guessing_when_a_drawing_is_not_in_the_table()
    {
        var result = Solver.Solve("<svg xmlns=\"http://www.w3.org/2000/svg\"><path fill=\"#333\" d=\"M10 10L20 20Z\"/></svg>");

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("portal.captcha_unrecognized");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>")]
    public void Fails_when_the_portal_sent_nothing_to_read(string svg)
    {
        var result = Solver.Solve(svg);

        result.IsFailure.ShouldBeTrue();
        result.Error!.Code.ShouldBe("portal.captcha_empty");
    }
}
