using Microsoft.EntityFrameworkCore;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Auth;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Security;

namespace SlineBook.Infrastructure.Tests;

public sealed class MasterDatabaseTests
{
    [Fact]
    public async Task Initialize_creates_migrates_and_seeds_master_and_is_idempotent()
    {
        await using var pg = await PostgresFixture.CreateAsync();
        var manager = pg.Get<IMasterDatabaseManager>();

        await manager.InitializeAsync(TestContext.Current.CancellationToken);
        var status = await manager.GetStatusAsync(TestContext.Current.CancellationToken);

        status.Exists.ShouldBeTrue();
        status.PendingMigrations.ShouldBeEmpty();
        status.HasAdministrator.ShouldBeFalse();

        await using var db = pg.Get<IMasterDbContextFactory>().Create();
        (await db.Roles.Select(r => r.Code).OrderBy(c => c).ToListAsync(TestContext.Current.CancellationToken))
            .ShouldBe([SystemRoles.Accountant, SystemRoles.Viewer]);
        (await db.Currencies.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(3);
        (await db.SchemaInfo.CountAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
    }

    [Fact]
    public async Task First_admin_can_log_in_and_wrong_password_is_rejected()
    {
        await using var pg = await PostgresFixture.CreateAsync();
        var createAdmin = pg.Get<ICommandHandler<CreateFirstAdminCommand, Result<Guid>>>();
        var login = pg.Get<ICommandHandler<LoginCommand, Result<SignedInUser>>>();
        var ct = TestContext.Current.CancellationToken;

        (await createAdmin.HandleAsync(new("Admin", "Quản trị", "short", "short"), ct)).IsFailure.ShouldBeTrue();
        (await createAdmin.HandleAsync(new("Admin", "Quản trị", "Admin@12345", "Admin@12345"), ct)).IsSuccess.ShouldBeTrue();
        (await createAdmin.HandleAsync(new("other", "Khác", "Admin@12345", "Admin@12345"), ct)).Error!.Code.ShouldBe("auth.admin_exists");

        var wrong = await login.HandleAsync(new("admin", "nope-nope"), ct);
        wrong.Error!.Code.ShouldBe("auth.login_failed");

        var ok = await login.HandleAsync(new("ADMIN", "Admin@12345"), ct);
        ok.IsSuccess.ShouldBeTrue();
        ok.Value.IsSystemAdmin.ShouldBeTrue();
        pg.Get<ICurrentSession>().User!.UserName.ShouldBe("admin");

        (await pg.Get<IMasterDatabaseManager>().GetStatusAsync(ct)).HasAdministrator.ShouldBeTrue();
    }
}
