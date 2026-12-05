using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Accounts;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Application.Policies;
using SlineBook.Domain.Accounts;
using SlineBook.Domain.Policies;

namespace SlineBook.Infrastructure.Tests;

/// <summary>P3: chart of accounts, business profile and accounting policies of a dataset database.</summary>
public sealed class DatasetChartTests
{
    private static async Task<CreatedDataset> CreateAsync(PostgresFixture pg, string regime, InitialPolicies? policies, bool suggested = false)
    {
        var ct = TestContext.Current.CancellationToken;
        var taxCode = "8" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Công ty P3", taxCode, null), ct);
        company.IsSuccess.ShouldBeTrue(company.Error?.Message);

        var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>().HandleAsync(
            new CreateDatasetCommand(company.Value.Id, "Dữ liệu P3", regime, new DateOnly(2026, 1, 1), 1, suggested, policies), ct);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        pg.Track(created.Value.DatabaseName);
        return created.Value;
    }

    /// <summary>A tab scope with the dataset opened, like the shell does for each tab.</summary>
    private static async Task<AsyncServiceScope> OpenScopeAsync(PostgresFixture pg, Guid datasetId)
    {
        var opened = await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
            .HandleAsync(new OpenDatasetQuery(datasetId, 2026), TestContext.Current.CancellationToken);
        opened.IsSuccess.ShouldBeTrue(opened.Error?.Message);
        var scope = pg.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(opened.Value);
        return scope;
    }

    [Fact]
    public async Task New_dataset_is_seeded_with_chart_profile_and_policies()
    {
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var policies = new InitialPolicies(
            Sectors: BusinessSector.Trade | BusinessSector.Construction,
            InventoryCosting: InventoryCostingMethod.MovingAverage,
            VatMethod: VatMethod.DirectOnRevenue);

        var created = await CreateAsync(pg, "TT99", policies, suggested: true);

        var db = created.DatabaseName;
        (await pg.ScalarAsync<long>(db, "select count(*) from account")).ShouldBe(233);
        (await pg.ScalarAsync<long>(db, "select count(*) from account where origin = 'Suggested'")).ShouldBe(77);
        (await pg.ScalarAsync<int>(db, "select sectors from business_profile")).ShouldBe(9);
        (await pg.ScalarAsync<long>(db, "select count(*) from accounting_policy where effective_from = '2026-01-01'")).ShouldBe(Enum.GetValues<PolicyKind>().Length);
        (await pg.ScalarAsync<string>(db, "select value from accounting_policy where kind = 'InventoryCosting'")).ShouldBe("MovingAverage");
        (await pg.ScalarAsync<long>(db, "select count(*) from vat_direct_rate")).ShouldBe(0);

        await using var scope = await OpenScopeAsync(pg, created.DatasetId);
        var session = scope.ServiceProvider.GetRequiredService<IDatasetContext>().Session!;
        session.Sectors.ShouldBe(BusinessSector.Trade | BusinessSector.Construction);
        var effective = await scope.ServiceProvider.GetRequiredService<IAccountingPolicies>()
            .GetAsync<VatMethod>(PolicyKind.VatMethod, new DateOnly(2026, 6, 1), TestContext.Current.CancellationToken);
        effective.ShouldBe(VatMethod.DirectOnRevenue);
    }

    [Fact]
    public async Task Accounts_policies_and_vat_rates_are_managed_through_handlers()
    {
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var created = await CreateAsync(pg, "TT200", null);
        await using var scope = await OpenScopeAsync(pg, created.DatasetId);
        T Handler<T>() where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

        var accounts = (await Handler<IQueryHandler<ListAccountsQuery, Result<IReadOnlyList<AccountDto>>>>().HandleAsync(new ListAccountsQuery(), ct)).Value;
        accounts.Count.ShouldBe(237);
        var cash = accounts.Single(a => a.Number == "1111");

        var createDetail = Handler<ICommandHandler<CreateDetailAccountCommand, Result<AccountDto>>>();
        var detail = await createDetail.HandleAsync(new CreateDetailAccountCommand(cash.Id, "11111", "Quỹ văn phòng"), ct);
        detail.IsSuccess.ShouldBeTrue(detail.Error?.Message);
        detail.Value.Origin.ShouldBe(AccountOrigin.User);
        (await createDetail.HandleAsync(new CreateDetailAccountCommand(cash.Id, "11111", "Trùng"), ct)).Error!.Code.ShouldBe("account.number_taken");

        var setActive = Handler<ICommandHandler<SetAccountActiveCommand, Result<AccountDto>>>();
        (await setActive.HandleAsync(new SetAccountActiveCommand(cash.Id, false, cash.RowVersion), ct)).Error!.Code.ShouldBe("account.active_children");

        var rename = Handler<ICommandHandler<RenameAccountCommand, Result<AccountDto>>>();
        var renamed = await rename.HandleAsync(new RenameAccountCommand(detail.Value.Id, "Quỹ tiền mặt VP", detail.Value.RowVersion), ct);
        renamed.IsSuccess.ShouldBeTrue(renamed.Error?.Message);
        (await rename.HandleAsync(new RenameAccountCommand(detail.Value.Id, "Cũ", detail.Value.RowVersion), ct)).Error!.Code.ShouldBe("concurrency");

        var change = Handler<ICommandHandler<ChangePolicyCommand, Result>>();
        (await change.HandleAsync(new ChangePolicyCommand(PolicyKind.InventoryCosting, "Fifo", new DateOnly(2026, 7, 1)), ct)).IsFailure.ShouldBeTrue();
        (await change.HandleAsync(new ChangePolicyCommand(PolicyKind.InventoryCosting, "Fifo", new DateOnly(2027, 1, 1)), ct)).IsSuccess.ShouldBeTrue();
        (await change.HandleAsync(new ChangePolicyCommand(PolicyKind.VatMethod, "DirectOnRevenue", new DateOnly(2027, 1, 1)), ct)).IsSuccess.ShouldBeTrue();

        var saveRate = Handler<ICommandHandler<SaveVatDirectRateCommand, Result<Guid>>>();
        var rate = await saveRate.HandleAsync(new SaveVatDirectRateCommand(null, "dv", "Dịch vụ", 5m, new DateOnly(2026, 1, 1), null, null), ct);
        rate.IsSuccess.ShouldBeTrue(rate.Error?.Message);

        var settings = (await Handler<IQueryHandler<GetBusinessSettingsQuery, Result<BusinessSettingsDto>>>()
            .HandleAsync(new GetBusinessSettingsQuery(new DateOnly(2027, 1, 1)), ct)).Value;
        settings.Policies.Single(p => p.Kind == PolicyKind.InventoryCosting).CurrentValue.ShouldBe("Fifo");
        settings.Policies.Single(p => p.Kind == PolicyKind.InventoryCosting).History.Count.ShouldBe(2);
        var saved = settings.VatDirectRates.ShouldHaveSingleItem();
        saved.Code.ShouldBe("DV");
        saved.RatePercent.ShouldBe(5m);
    }

    [Fact]
    public async Task Upgrade_restores_missing_regime_accounts_and_profile()
    {
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var created = await CreateAsync(pg, "TT133", null);
        var db = created.DatabaseName;
        await pg.ScalarAsync<long>(db, "with d as (delete from accounting_policy returning 1), p as (delete from business_profile returning 1) select count(*) from d");
        await pg.ScalarAsync<long>(db, "with d as (delete from account where number in ('3331','33311','33312') returning 1) select count(*) from d");
        await pg.ScalarAsync<long>(db, "with u as (update account set name = 'Tên cũ' where number = '111' returning 1) select count(*) from u");

        var result = await pg.Get<IDatasetSeeder>().UpgradeAsync(db, new DatasetSeedOptions("TT133", "2026.1", new DateOnly(2026, 1, 1), 1, false, new InitialPolicies()), ct);

        result.ProfileCreated.ShouldBeTrue();
        result.AccountsRenamed.ShouldBe(1);
        result.AccountsAdded.ShouldBeGreaterThan(0);
        (await pg.ScalarAsync<long>(db, "select count(*) from account")).ShouldBe(123);
        (await pg.ScalarAsync<long>(db, "select count(*) from accounting_policy")).ShouldBe(Enum.GetValues<PolicyKind>().Length);
    }
}
