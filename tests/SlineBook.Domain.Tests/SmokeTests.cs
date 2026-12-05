namespace SlineBook.Domain.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void Domain_assembly_loads()
    {
        typeof(AssemblyMarker).Assembly.GetName().Name.ShouldBe("SlineBook.Domain");
    }
}
