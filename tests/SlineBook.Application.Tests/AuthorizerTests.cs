using SlineBook.Application.Connections;
using SlineBook.Application.Datasets;
using SlineBook.Application.Security;
using SlineBook.Domain.Datasets;
using SlineBook.Domain.Security;

namespace SlineBook.Application.Tests;

public sealed class AuthorizerTests
{
    private static DatasetContext ContextWith(params string[] permissions)
    {
        var context = new DatasetContext(new FakeConnection());
        context.Open(new DatasetSession(
            Guid.NewGuid(), "A", "sline_c_a", Guid.NewGuid(), "Công ty", null, "TT200", "2026.1",
            new DateOnly(2026, 1, 1), new FiscalYear(2026, 1), permissions.ToHashSet()));
        return context;
    }

    [Fact]
    public void Not_signed_in_is_rejected()
    {
        new Authorizer(new CurrentSession()).Require(Permissions.PartnerView)!.Code.ShouldBe("auth.not_signed_in");
    }

    [Fact]
    public void Regular_user_needs_permission_on_open_dataset()
    {
        var session = new CurrentSession();
        session.SignIn(new SignedInUser(Guid.NewGuid(), "ketoan", "Kế toán", IsSystemAdmin: false));
        var authorizer = new Authorizer(session, ContextWith(Permissions.PartnerView));

        authorizer.Require(Permissions.PartnerView).ShouldBeNull();
        authorizer.Require(Permissions.PartnerDelete)!.Code.ShouldBe("auth.forbidden");
        authorizer.RequireSystemAdmin()!.Code.ShouldBe("auth.forbidden");
    }

    [Fact]
    public void System_admin_passes_every_check()
    {
        var session = new CurrentSession();
        session.SignIn(new SignedInUser(Guid.NewGuid(), "admin", "Quản trị", IsSystemAdmin: true));
        var authorizer = new Authorizer(session, ContextWith());

        authorizer.Require(Permissions.PartnerDelete).ShouldBeNull();
        authorizer.RequireSystemAdmin().ShouldBeNull();
    }

    private sealed class FakeConnection : IServerConnection
    {
        public ConnectionProfile? Profile => null;

        public bool IsConfigured => false;

        public void Configure(ConnectionProfile profile, string password)
        {
        }

        public string BuildConnectionString(string database) => $"Database={database}";
    }
}
