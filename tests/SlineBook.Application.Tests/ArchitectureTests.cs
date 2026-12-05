using System.Reflection;

namespace SlineBook.Application.Tests;

/// <summary>
/// Guards the dependency direction from the brief (§3):
/// Desktop → UI → Application → Domain; Infrastructure → Application/Domain; Regimes → Domain only.
/// </summary>
public sealed class ArchitectureTests
{
    private static string[] SlineBookReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("SlineBook.", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();

    [Fact]
    public void Domain_depends_on_nothing()
    {
        SlineBookReferences(typeof(Domain.AssemblyMarker).Assembly).ShouldBeEmpty();
    }

    [Fact]
    public void Regimes_depends_only_on_Domain()
    {
        var refs = SlineBookReferences(typeof(Regimes.AssemblyMarker).Assembly);
        refs.ShouldAllBe(n => n == "SlineBook.Domain");
    }

    [Fact]
    public void Application_does_not_depend_on_Infrastructure_or_UI()
    {
        var refs = SlineBookReferences(typeof(AssemblyMarker).Assembly);
        refs.ShouldNotContain("SlineBook.Infrastructure");
        refs.ShouldNotContain("SlineBook.UI");
        refs.ShouldNotContain("SlineBook.Desktop");
    }

    [Fact]
    public void UI_does_not_depend_on_Infrastructure()
    {
        var refs = SlineBookReferences(typeof(UI.AssemblyMarker).Assembly);
        refs.ShouldNotContain("SlineBook.Infrastructure");
        refs.ShouldNotContain("SlineBook.Desktop");
    }
}
