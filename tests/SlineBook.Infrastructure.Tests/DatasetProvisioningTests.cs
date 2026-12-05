using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Master;

namespace SlineBook.Infrastructure.Tests;

public sealed class DatasetProvisioningTests
{
    private static string RandomTaxCode() =>
        "9" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<CreateDatasetCommand> NewCompanyCommandAsync(PostgresFixture pg, string alias, string? taxCode, string regime = "TT200")
    {
        var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Công ty Thử nghiệm", taxCode, null));
        company.IsSuccess.ShouldBeTrue(company.Error?.Message);
        return new CreateDatasetCommand(company.Value.Id, alias, regime, new DateOnly(2026, 1, 1));
    }

    [Fact]
    public async Task Create_dataset_provisions_database_runs_migrations_and_registers_in_master()
    {
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var taxCode = RandomTaxCode();
        var create = pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>();

        var result = await create.HandleAsync(await NewCompanyCommandAsync(pg, "Dữ liệu 2026", taxCode), ct);

        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        pg.Track(result.Value.DatabaseName);
        result.Value.DatabaseName.ShouldBe($"sline_c_{taxCode}");
        (await pg.DatabaseExistsAsync(result.Value.DatabaseName)).ShouldBeTrue();

        // Migrations applied and recorded; lock row seeded by the migration.
        (await pg.ScalarAsync<long>(result.Value.DatabaseName, "select count(*) from schema_info")).ShouldBe(1);
        (await pg.ScalarAsync<long>(result.Value.DatabaseName, "select count(*) from period_lock")).ShouldBe(1);
        (await pg.Get<IDatasetDatabaseManager>().GetPendingMigrationsAsync(result.Value.DatabaseName, ct)).ShouldBeEmpty();

        await using var db = pg.Get<IMasterDbContextFactory>().Create();
        var dataset = await db.Datasets.SingleAsync(d => d.Id == result.Value.DatasetId, ct);
        dataset.Status.ShouldBe(DatasetStatus.Ready);
        dataset.RegimeCode.ShouldBe("TT200");
        (await db.DatasetRegimeHistory.CountAsync(h => h.DatasetId == dataset.Id, ct)).ShouldBe(1);
        (await db.Companies.SingleAsync(c => c.Id == dataset.CompanyId, ct)).TaxCode.ShouldBe(taxCode);
    }

    [Fact]
    public async Task Second_dataset_of_same_company_gets_suffix_and_alias_must_be_unique()
    {
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var taxCode = RandomTaxCode() + "-001";
        var create = pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>();

        var first = await create.HandleAsync(await NewCompanyCommandAsync(pg, "Chi nhánh 1 - TT200", taxCode), ct);
        first.IsSuccess.ShouldBeTrue(first.Error?.Message);
        pg.Track(first.Value.DatabaseName);
        first.Value.DatabaseName.ShouldBe("sline_c_" + taxCode.Replace('-', '_'));

        var second = await create.HandleAsync(
            new CreateDatasetCommand(first.Value.CompanyId, "Chi nhánh 1 - TT99", "TT99", new DateOnly(2026, 1, 1)), ct);
        second.IsSuccess.ShouldBeTrue(second.Error?.Message);
        pg.Track(second.Value.DatabaseName);
        second.Value.DatabaseName.ShouldBe(first.Value.DatabaseName + "_02");
        second.Value.CompanyId.ShouldBe(first.Value.CompanyId);

        var duplicate = await create.HandleAsync(
            new CreateDatasetCommand(first.Value.CompanyId, "  chi nhánh 1 - tt99 ", "TT99", new DateOnly(2026, 1, 1)), ct);
        duplicate.Error!.Code.ShouldBe("dataset.alias_taken");

        var sameTaxCode = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Trùng MST", taxCode, null), ct);
        sameTaxCode.Error!.Code.ShouldBe("company.tax_code_taken");

        var forCompany = await pg.Get<IQueryHandler<ListDatasetsQuery, Result<IReadOnlyList<CompanyDatasets>>>>()
            .HandleAsync(new ListDatasetsQuery(first.Value.CompanyId), ct);
        forCompany.Value.ShouldHaveSingleItem().Datasets.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Dataset_without_tax_code_gets_random_name_and_alias_cannot_be_changed_in_database()
    {
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var create = pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>();

        var result = await create.HandleAsync(await NewCompanyCommandAsync(pg, "Dữ liệu thử", null, "TT133"), ct);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        pg.Track(result.Value.DatabaseName);
        result.Value.DatabaseName.ShouldMatch("^sline_c_[a-z0-9]{8}$");

        var update = async () => await pg.ScalarAsync<object>(
            pg.Connection.MasterDatabaseName,
            $"update dataset set alias = 'Đổi tên' where id = '{result.Value.DatasetId}'");
        var ex = await Should.ThrowAsync<PostgresException>(update);
        ex.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }

    [Fact]
    public async Task Failed_seeding_drops_the_database_and_removes_master_rows()
    {
        await using var pg = await PostgresFixture.CreateAsync(services =>
            services.AddSingleton<IDatasetSeeder, FailingSeeder>());
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var taxCode = RandomTaxCode();
        pg.Track($"sline_c_{taxCode}");

        var result = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
            .HandleAsync(await NewCompanyCommandAsync(pg, "Sẽ lỗi", taxCode), ct);

        result.Error!.Code.ShouldBe("dataset.provisioning_failed");
        (await pg.DatabaseExistsAsync($"sline_c_{taxCode}")).ShouldBeFalse();
        await using var db = pg.Get<IMasterDbContextFactory>().Create();
        (await db.Datasets.AnyAsync(ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Open_dataset_returns_session_with_fiscal_year_and_all_permissions_for_admin()
    {
        await using var pg = await PostgresFixture.CreateAsync();
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
            .HandleAsync(await NewCompanyCommandAsync(pg, "Mở thử", RandomTaxCode()), ct);
        pg.Track(created.Value.DatabaseName);

        var upgrade = await pg.Get<IQueryHandler<CheckDatasetUpgradeQuery, Result<DatasetUpgradeInfo>>>()
            .HandleAsync(new(created.Value.DatasetId), ct);
        upgrade.Value.UpgradeRequired.ShouldBeFalse();

        var session = await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
            .HandleAsync(new(created.Value.DatasetId, 2026), ct);
        session.IsSuccess.ShouldBeTrue(session.Error?.Message);
        session.Value.FiscalYear.Start.ShouldBe(new DateOnly(2026, 1, 1));
        session.Value.FiscalYear.End.ShouldBe(new DateOnly(2026, 12, 31));
        session.Value.Permissions.ShouldContain(Domain.Security.Permissions.PartnerCreate);

        var list = await pg.Get<IQueryHandler<ListDatasetsQuery, Result<IReadOnlyList<CompanyDatasets>>>>().HandleAsync(new(), ct);
        list.Value.ShouldHaveSingleItem().Datasets.ShouldHaveSingleItem().Alias.ShouldBe("Mở thử");
    }

    private sealed class FailingSeeder : IDatasetSeeder
    {
        public Task SeedAsync(string databaseName, DatasetSeedOptions options, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("seed failed on purpose");

        public Task<ChartUpgradeResult> UpgradeAsync(string databaseName, DatasetSeedOptions options, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("not used");
    }
}
