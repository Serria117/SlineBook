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
    public async Task Owner_catalogs_are_seeded_and_a_newer_snapshot_closes_missing_units()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.Get<IMasterDatabaseManager>().InitializeAsync(ct);

        await using (var db = pg.Get<IMasterDbContextFactory>().Create())
        {
            (await db.AdminUnits.CountAsync(u => u.Level == 1, ct)).ShouldBe(34);
            (await db.AdminUnits.CountAsync(u => u.Level == 2, ct)).ShouldBe(3321);
            (await db.AdminUnits.SingleAsync(u => u.Code == "00004", ct)).ParentCode.ShouldBe("01");
            (await db.Banks.CountAsync(ct)).ShouldBe(50);
            (await db.Banks.SingleAsync(b => b.Code == "VBA", ct)).ShortName.ShouldBe("Agribank");
        }

        // A later snapshot without ward 00004: it is closed the day before the new effective date, the rest stay.
        const string snapshot = """
            { "thong_tin": { "hieu_luc": "2027-01-01" },
              "tinh_thanh": [ { "ma": "01", "ten": "Thành phố Hà Nội", "xa_phuong": [ { "ma": "00008", "ten": "Phường Ngọc Hà" } ] } ] }
            """;
        var result = await pg.Get<SlineBook.Infrastructure.Catalogs.MasterCatalogImporter>().ImportAdminUnitsAsync(snapshot, ct);
        result.Imported.ShouldBe(2);

        await using (var db = pg.Get<IMasterDbContextFactory>().Create())
        {
            (await db.AdminUnits.SingleAsync(u => u.Code == "00004", ct)).ValidTo.ShouldBe(new DateOnly(2026, 12, 31));
            (await db.AdminUnits.SingleAsync(u => u.Code == "00008", ct)).ValidTo.ShouldBeNull();
        }
    }

    [Fact]
    public async Task Bank_list_screen_query_returns_the_seeded_banks()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.Get<IMasterDatabaseManager>().InitializeAsync(ct);
        await pg.SignInAsAdminAsync();

        var banks = (await pg.Get<IQueryHandler<SlineBook.Application.Catalogs.ListBanksQuery, Result<IReadOnlyList<SlineBook.Application.Catalogs.BankDto>>>>()
            .HandleAsync(new SlineBook.Application.Catalogs.ListBanksQuery(), ct)).Value;

        banks.Count.ShouldBe(50);
        banks.ShouldContain(b => b.Code == "VBA" && b.ShortName == "Agribank" && b.IsActive);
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
