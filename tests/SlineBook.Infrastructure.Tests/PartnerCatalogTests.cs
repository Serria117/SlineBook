using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.Partners;
using SlineBook.Application.Persistence;
using SlineBook.Application.Security;
using SlineBook.Domain.Security;
using SlineBook.Domain.Partners;

namespace SlineBook.Infrastructure.Tests;

/// <summary>P4: partner catalog against a real dataset database (brief §8 mandatory tests).</summary>
public sealed class PartnerCatalogTests
{
    /// <summary>Stand-in for a voucher table: references are set per partner by the test.</summary>
    private sealed class FakeReferences : IPartnerReferenceSource
    {
        public Dictionary<Guid, int> Counts { get; } = [];

        public List<(Guid From, Guid To)> Reassigned { get; } = [];

        public string Name => "Chứng từ thử";

        public Task<int> CountAsync(IDatasetDbContext db, Guid partnerId, CancellationToken cancellationToken) =>
            Task.FromResult(Counts.GetValueOrDefault(partnerId));

        public Task ReassignAsync(IDatasetDbContext db, Guid fromPartnerId, Guid toPartnerId, CancellationToken cancellationToken)
        {
            Reassigned.Add((fromPartnerId, toPartnerId));
            return Task.CompletedTask;
        }
    }

    private sealed class Context(PostgresFixture pg, DatasetSession session, FakeReferences references) : IAsyncDisposable
    {
        public PostgresFixture Pg { get; } = pg;

        public FakeReferences References { get; } = references;

        public string Database => session.DatabaseName;

        public DatasetSession Session => session;

        /// <summary>A new tab scope (like a new tab of the shell) with the dataset opened.</summary>
        public AsyncServiceScope Scope(DatasetSession? asSession = null)
        {
            var scope = Pg.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(asSession ?? session);
            return scope;
        }

        public async Task<TResult> RunAsync<TCommand, TResult>(TCommand command, DatasetSession? asSession = null)
        {
            await using var scope = Scope(asSession);
            var services = scope.ServiceProvider;
            var handler = services.GetService<ICommandHandler<TCommand, TResult>>();
            return handler is not null
                ? await handler.HandleAsync(command, TestContext.Current.CancellationToken)
                : await services.GetRequiredService<IQueryHandler<TCommand, TResult>>().HandleAsync(command, TestContext.Current.CancellationToken);
        }

        public ValueTask DisposeAsync() => Pg.DisposeAsync();
    }

    private static async Task<Context> CreateAsync(string regime = "TT200")
    {
        var references = new FakeReferences();
        var pg = await PostgresFixture.CreateAsync(s => s.AddSingleton<IPartnerReferenceSource>(references));
        await pg.SignInAsAdminAsync();
        var ct = TestContext.Current.CancellationToken;
        var taxCode = "7" + RandomNumberGenerator.GetInt32(100_000_000, 999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var company = await pg.Get<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>>()
            .HandleAsync(new CreateCompanyCommand("Công ty P4", taxCode, null), ct);
        var created = await pg.Get<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>>()
            .HandleAsync(new CreateDatasetCommand(company.Value.Id, "Dữ liệu P4", regime, new DateOnly(2026, 1, 1)), ct);
        created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        pg.Track(created.Value.DatabaseName);
        var session = await pg.Get<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>>()
            .HandleAsync(new OpenDatasetQuery(created.Value.DatasetId, 2026), ct);
        return new Context(pg, session.Value, references);
    }

    private static SavePartnerCommand NewCustomer(string name, string? code = null, string? taxCode = null, Guid? groupId = null) =>
        new(null, code, code is null, PartnerKind.Organization, new PartnerInfo(name, TaxCode: taxCode),
            [new PartnerRoleSettings(PartnerRoleType.Customer, groupId)]);

    [Fact]
    public async Task Automatic_codes_are_unique_under_concurrent_saves()
    {
        await using var ctx = await CreateAsync();

        var saves = Enumerable.Range(1, 12)
            .Select(i => ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer($"Khách {i}")))
            .ToList();
        var results = await Task.WhenAll(saves);

        results.ShouldAllBe(r => r.IsSuccess);
        results.Select(r => r.Value.Code).Order().ShouldBe(Enumerable.Range(1, 12).Select(i => $"KH{i:00000}"));
        (await ctx.Pg.ScalarAsync<long>(ctx.Database, "select next_number from code_sequence where entity_type = 'partner.customer'")).ShouldBe(13);
        (await ctx.RunAsync<SuggestPartnerCodeQuery, Result<string>>(new SuggestPartnerCodeQuery(PartnerRoleType.Customer))).Value.ShouldBe("KH00013");
    }

    [Fact]
    public async Task Typed_codes_are_unique_ignoring_case_and_advance_the_sequence_only_when_they_match()
    {
        await using var ctx = await CreateAsync();

        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("A", code: "KH00005"))).IsSuccess.ShouldBeTrue();
        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("B", code: "VIP-01"))).IsSuccess.ShouldBeTrue();

        var duplicate = await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("C", code: "kh00005"));
        duplicate.Error!.Code.ShouldBe("partner.code_taken");
        duplicate.Error.Message.ShouldContain("KH00006");

        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("D"))).Value.Code.ShouldBe("KH00006");
    }

    [Fact]
    public async Task Duplicate_tax_code_warns_and_saves_after_confirmation()
    {
        await using var ctx = await CreateAsync();
        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Chi nhánh 1", taxCode: "0100109106"))).IsSuccess.ShouldBeTrue();

        var second = NewCustomer("Chi nhánh 2", taxCode: "0100109106");
        var warned = await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(second);
        warned.Error!.Code.ShouldBe("partner.tax_code_duplicate");

        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(second with { ConfirmDuplicateTaxCode = true })).IsSuccess.ShouldBeTrue();
        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Sai", taxCode: "12345"))).Error!.Code.ShouldBe("partner.tax_code_format");

        // The check digit is not part of validation (ADR-028): a well-formed code with a wrong check digit is saved.
        SlineBook.Domain.TaxCodes.TaxCodeChecksum.IsValid(SlineBook.Domain.TaxCodes.TaxCode.Parse("0100109107")).ShouldBeFalse();
        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Sai số kiểm tra", taxCode: "0100109107"))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Handlers_check_permissions_not_only_the_screens()
    {
        await using var ctx = await CreateAsync();
        var existing = (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Có sẵn"))).Value;

        ctx.Pg.Get<ICurrentSession>().SignIn(new SignedInUser(Guid.NewGuid(), "xem", "Chỉ xem", IsSystemAdmin: false));
        var viewer = ctx.Session with { Permissions = new HashSet<string> { Permissions.PartnerView } };
        static void Forbidden(Error? error) => error!.Code.ShouldBe("auth.forbidden");

        var filter = new PartnerFilter(PartnerRoleType.Customer);
        (await ctx.RunAsync<ListPartnersQuery, Result<PagedResult<PartnerListItemDto>>>(new ListPartnersQuery(filter), viewer)).Value.TotalCount.ShouldBe(1);
        Forbidden((await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Mới"), viewer)).Error);
        Forbidden((await ctx.RunAsync<SetPartnersActiveCommand, Result<int>>(new SetPartnersActiveCommand([existing.Id], false), viewer)).Error);
        Forbidden((await ctx.RunAsync<DeletePartnerCommand, Result>(new DeletePartnerCommand(existing.Id), viewer)).Error);
        Forbidden((await ctx.RunAsync<ExportPartnersQuery, Result<byte[]>>(new ExportPartnersQuery(filter), viewer)).Error);
        Forbidden((await ctx.RunAsync<ImportPartnersCommand, Result<ImportPartnersResult>>(new ImportPartnersCommand(PartnerRoleType.Customer, [], true), viewer)).Error);
        Forbidden((await ctx.RunAsync<SavePartnerGroupCommand, Result<PartnerGroupDto>>(
            new SavePartnerGroupCommand(null, PartnerRoleType.Customer, "N1", "Nhóm", null, new GroupDefaults()), viewer)).Error);
        Forbidden((await ctx.RunAsync<UpdateCodeSequenceCommand, Result<CodeSequenceDto>>(new UpdateCodeSequenceCommand("partner.customer", "KH", 5, 1), viewer)).Error);

        // The same user with the create permission can save.
        var creator = viewer with { Permissions = new HashSet<string> { Permissions.PartnerView, Permissions.PartnerCreate } };
        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Mới"), creator)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Receivable_account_must_be_active_in_the_dataset_chart()
    {
        await using var ctx = await CreateAsync();
        var withAccount = (string account) => new SavePartnerCommand(null, null, true, PartnerKind.Organization, new PartnerInfo("TK"),
            [new PartnerRoleSettings(PartnerRoleType.Customer, AccountCode: account)]);

        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(withAccount("999"))).Error!.Code.ShouldBe("partner.account_invalid");
        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(withAccount("131"))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Form_lookups_come_from_the_owner_catalogs()
    {
        await using var ctx = await CreateAsync();

        var lookups = (await ctx.RunAsync<GetPartnerLookupsQuery, Result<PartnerLookups>>(new GetPartnerLookupsQuery())).Value;
        lookups.Provinces.Count.ShouldBe(34);
        lookups.Banks.Count.ShouldBe(50);
        (await ctx.RunAsync<ListWardsQuery, Result<IReadOnlyList<LookupItem>>>(new ListWardsQuery("01"))).Value.Count.ShouldBe(126);
    }

    [Fact]
    public async Task Referenced_partner_keeps_its_code_and_cannot_be_deleted()
    {
        await using var ctx = await CreateAsync();
        var saved = (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Phú Thịnh"))).Value;
        ctx.References.Counts[saved.Id] = 214;

        var detail = (await ctx.RunAsync<GetPartnerQuery, Result<PartnerDetailDto>>(new GetPartnerQuery(saved.Id))).Value;
        detail.UsageCount.ShouldBe(214);

        var rename = new SavePartnerCommand(saved.Id, "KH99999", false, PartnerKind.Organization, detail.Info,
            [new PartnerRoleSettings(PartnerRoleType.Customer)], RowVersion: detail.RowVersion);
        var locked = await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(rename);
        locked.Error!.Code.ShouldBe("partner.code_locked");
        locked.Error.Message.ShouldContain("214");

        (await ctx.RunAsync<DeletePartnerCommand, Result>(new DeletePartnerCommand(saved.Id))).Error!.Code.ShouldBe("partner.in_use");
        (await ctx.RunAsync<SetPartnersActiveCommand, Result<int>>(new SetPartnersActiveCommand([saved.Id], false))).Value.ShouldBe(1);

        ctx.References.Counts.Remove(saved.Id);
        var other = (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Khác"))).Value;
        (await ctx.RunAsync<MergePartnersCommand, Result>(new MergePartnersCommand(other.Id, saved.Id))).IsSuccess.ShouldBeTrue();
        ctx.References.Reassigned.ShouldBe([(other.Id, saved.Id)]);
        (await ctx.RunAsync<DeletePartnerCommand, Result>(new DeletePartnerCommand(saved.Id))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Partner_round_trips_with_roles_contacts_banks_and_addresses()
    {
        await using var ctx = await CreateAsync();
        var employee = (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(new SavePartnerCommand(null, null, true, PartnerKind.Individual,
            new PartnerInfo("Nguyễn Hải"), [new PartnerRoleSettings(PartnerRoleType.Employee)]))).Value;
        employee.Code.ShouldBe("NV0001");

        var command = new SavePartnerCommand(null, null, true, PartnerKind.Organization,
            new PartnerInfo("Công ty Cổ phần Thương mại Phú Thịnh", "Phú Thịnh", "0105678912", Address: "Số 18 Lê Văn Lương", Phone: "0912 345 678", InvoiceEmail: "ketoan@phuthinh.vn"),
            [new PartnerRoleSettings(PartnerRoleType.Customer, PaymentTermDays: 30, EmployeeInChargeId: employee.Id), new PartnerRoleSettings(PartnerRoleType.Supplier, AccountCode: "331")],
            [new PartnerContactDto("Lê Thu Trang", "Kế toán", "0912345678", "trang@phuthinh.vn", true)],
            [new PartnerBankAccountDto("0011 0022 33", null, "Vietcombank", "Hà Nội", "Phú Thịnh", true)],
            [new PartnerDeliveryAddressDto("Kho Long Biên", Recipient: "Anh Quân", IsDefault: true), new PartnerDeliveryAddressDto("Kho Gia Lâm")]);
        var saved = (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(command)).Value;
        saved.Code.ShouldBe("KH00001");

        var detail = (await ctx.RunAsync<GetPartnerQuery, Result<PartnerDetailDto>>(new GetPartnerQuery(saved.Id))).Value;
        detail.Roles.Select(r => r.Role).ShouldBe([PartnerRoleType.Customer, PartnerRoleType.Supplier]);
        detail.Roles[0].EmployeeInChargeName.ShouldBe("NV0001 · Nguyễn Hải");
        detail.Roles[0].Effective.AccountCode.ShouldBe("131");
        (await ctx.Pg.ScalarAsync<string>(ctx.Database, $"select account_code from v_partner_role_effective where partner_id = '{employee.Id}'")).ShouldBe("334");
        (await ctx.RunAsync<GetPartnerQuery, Result<PartnerDetailDto>>(new GetPartnerQuery(employee.Id))).Value.Roles.Single().Effective.AccountCode.ShouldBe("334");
        detail.BankAccounts.ShouldHaveSingleItem().AccountNumber.ShouldBe("00110022 33".Replace(" ", string.Empty, StringComparison.Ordinal));
        detail.DeliveryAddresses.Count.ShouldBe(2);

        // Update: drop the supplier role, replace contacts; child rows are replaced, not duplicated.
        var update = command with
        {
            Id = saved.Id,
            Code = saved.Code,
            AutoCode = false,
            Roles = [new PartnerRoleSettings(PartnerRoleType.Customer, PaymentTermDays: 45)],
            Contacts = [new PartnerContactDto("Vũ Minh Quân"), new PartnerContactDto("Lê Thu Trang")],
            DeliveryAddresses = [],
            RowVersion = detail.RowVersion,
        };
        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(update)).IsSuccess.ShouldBeTrue();
        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(update)).Error!.Code.ShouldBe("concurrency");

        (await ctx.Pg.ScalarAsync<long>(ctx.Database, "select count(*) from partner_role where role = 'Supplier'")).ShouldBe(0);
        (await ctx.Pg.ScalarAsync<long>(ctx.Database, "select count(*) from partner_contact")).ShouldBe(2);
        (await ctx.Pg.ScalarAsync<long>(ctx.Database, "select count(*) from partner_delivery_address")).ShouldBe(0);

        var bad = command with { Roles = [new PartnerRoleSettings(PartnerRoleType.Customer, AccountCode: "999")], ConfirmDuplicateTaxCode = true };
        (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(bad)).Error!.Code.ShouldBe("partner.account_invalid");
    }

    [Fact]
    public async Task Group_defaults_are_inherited_and_changes_apply_as_chosen()
    {
        await using var ctx = await CreateAsync();
        var group = (await ctx.RunAsync<SavePartnerGroupCommand, Result<PartnerGroupDto>>(new SavePartnerGroupCommand(
            null, PartnerRoleType.Customer, "DL", "Đại lý", null, new GroupDefaults("131", 30, 500_000_000m)))).Value;
        var inheriting = (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Kế thừa", groupId: group.Id))).Value;
        var own = (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Đặt riêng", groupId: group.Id) with
        {
            Roles = [new PartnerRoleSettings(PartnerRoleType.Customer, group.Id, PaymentTermDays: 60)],
        })).Value;

        var preview = (await ctx.RunAsync<PreviewGroupDefaultsChangeQuery, Result<GroupDefaultsChangePreview>>(
            new PreviewGroupDefaultsChangeQuery(group.Id, new GroupDefaults("131", 45, 500_000_000m)))).Value;
        preview.Members.ShouldBe(2);
        preview.Overridden.ShouldBe(1);

        // "Chỉ áp dụng cho khách hàng thêm mới": the inheriting partner keeps 30 days.
        var changed = await ctx.RunAsync<SavePartnerGroupCommand, Result<PartnerGroupDto>>(new SavePartnerGroupCommand(
            group.Id, PartnerRoleType.Customer, "DL", "Đại lý", null, new GroupDefaults("131", 45, 500_000_000m), GroupDefaultsApplyMode.NewPartnersOnly, group.RowVersion));
        changed.IsSuccess.ShouldBeTrue(changed.Error?.Message);
        await TermShouldBe(ctx, inheriting.Id, 30, inherited: false);
        await TermShouldBe(ctx, own.Id, 60, inherited: false);
        (await ctx.Pg.ScalarAsync<int>(ctx.Database, $"select payment_term_days from v_partner_role_effective where partner_id = '{inheriting.Id}'")).ShouldBe(30);

        // "Cập nhật cả N đối tượng": a newly added partner and every inheriting one follow the group.
        var later = (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Mới", groupId: group.Id))).Value;
        await TermShouldBe(ctx, later.Id, 45, inherited: true);
        (await ctx.RunAsync<SavePartnerGroupCommand, Result<PartnerGroupDto>>(new SavePartnerGroupCommand(
            group.Id, PartnerRoleType.Customer, "DL", "Đại lý", null, new GroupDefaults("131", 15, null), GroupDefaultsApplyMode.AllInheriting, changed.Value.RowVersion))).IsSuccess.ShouldBeTrue();
        await TermShouldBe(ctx, later.Id, 15, inherited: true);
        (await ctx.Pg.ScalarAsync<string>(ctx.Database, $"select account_code from v_partner_role_effective where partner_id = '{later.Id}'")).ShouldBe("131");

        var tree = (await ctx.RunAsync<ListPartnerGroupsQuery, Result<PartnerGroupTree>>(new ListPartnerGroupsQuery(PartnerRoleType.Customer))).Value;
        tree.Groups.ShouldHaveSingleItem().MemberCount.ShouldBe(3);
        (await ctx.RunAsync<DeletePartnerGroupCommand, Result>(new DeletePartnerGroupCommand(group.Id))).Error!.Code.ShouldBe("group.has_members");
    }

    [Fact]
    public async Task List_filters_by_group_search_and_status_with_paging()
    {
        await using var ctx = await CreateAsync();
        var parent = (await ctx.RunAsync<SavePartnerGroupCommand, Result<PartnerGroupDto>>(new SavePartnerGroupCommand(
            null, PartnerRoleType.Customer, "DL", "Đại lý", null, new GroupDefaults()))).Value;
        var child = (await ctx.RunAsync<SavePartnerGroupCommand, Result<PartnerGroupDto>>(new SavePartnerGroupCommand(
            null, PartnerRoleType.Customer, "DL-MB", "Miền Bắc", parent.Id, new GroupDefaults(PaymentTermDays: 30)))).Value;
        child.Level.ShouldBe(2);

        await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Công ty Đông Á", groupId: child.Id));
        await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Công ty Tây Bắc", taxCode: "0100109106"));
        var stopped = (await ctx.RunAsync<SavePartnerCommand, Result<SavedPartner>>(NewCustomer("Ngừng"))).Value;
        await ctx.RunAsync<SetPartnersActiveCommand, Result<int>>(new SetPartnersActiveCommand([stopped.Id], false));

        async Task<PagedResult<PartnerListItemDto>> List(PartnerFilter filter, int take = 50) =>
            (await ctx.RunAsync<ListPartnersQuery, Result<PagedResult<PartnerListItemDto>>>(new ListPartnersQuery(filter, Take: take))).Value;

        var byParent = await List(new PartnerFilter(PartnerRoleType.Customer, GroupId: parent.Id));
        byParent.Items.ShouldHaveSingleItem().GroupName.ShouldBe("Miền Bắc");
        byParent.Items[0].PaymentTermDays.ShouldBe(30);
        byParent.Items[0].TermInherited.ShouldBeTrue();
        (await List(new PartnerFilter(PartnerRoleType.Customer, Search: "dong a"))).TotalCount.ShouldBe(1);
        (await List(new PartnerFilter(PartnerRoleType.Customer, Ungrouped: true))).TotalCount.ShouldBe(1);
        (await List(new PartnerFilter(PartnerRoleType.Customer, MissingTaxCode: true))).TotalCount.ShouldBe(1);
        (await List(new PartnerFilter(PartnerRoleType.Customer, Status: PartnerStatusFilter.All))).TotalCount.ShouldBe(3);
        (await List(new PartnerFilter(PartnerRoleType.Supplier))).TotalCount.ShouldBe(0);

        var page = await List(new PartnerFilter(PartnerRoleType.Customer), take: 1);
        page.TotalCount.ShouldBe(2);
        page.Items.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Excel_export_and_import_round_trip_with_dry_run_and_row_errors()
    {
        await using var ctx = await CreateAsync();
        await ctx.RunAsync<SavePartnerGroupCommand, Result<PartnerGroupDto>>(new SavePartnerGroupCommand(
            null, PartnerRoleType.Supplier, "HH", "Hàng hóa", null, new GroupDefaults()));
        var excel = ctx.Pg.Get<IPartnerExcel>();
        var rows = new List<PartnerExcelRow>
        {
            new(4, null, "Tổ chức", "Nhà cung cấp Một", null, "0100109106", null, null, null, null, "0243 123 456", null, null, null, "HH", null, "15", null, null),
            new(5, "NCC-ĐB", "Cá nhân", "Ông Hai", null, null, null, null, null, null, null, null, null, null, null, "331", null, "1000000", null),
        };
        var workbook = excel.Export(PartnerRoleType.Supplier, rows);

        var dry = (await ctx.RunAsync<ImportPartnersCommand, Result<ImportPartnersResult>>(new ImportPartnersCommand(PartnerRoleType.Supplier, workbook, DryRun: true))).Value;
        dry.Rows.ShouldBe(2);
        dry.Created.ShouldBe(2);
        dry.Errors.ShouldBe(0);
        dry.Saved.ShouldBeFalse();
        (await ctx.Pg.ScalarAsync<long>(ctx.Database, "select count(*) from partner")).ShouldBe(0);

        var imported = (await ctx.RunAsync<ImportPartnersCommand, Result<ImportPartnersResult>>(new ImportPartnersCommand(PartnerRoleType.Supplier, workbook, DryRun: false))).Value;
        imported.Saved.ShouldBeTrue();
        (await ctx.Pg.ScalarAsync<string>(ctx.Database, "select string_agg(code, ',' order by code) from partner")).ShouldBe("NCC-ĐB,NCC0001");

        var exported = (await ctx.RunAsync<ExportPartnersQuery, Result<byte[]>>(new ExportPartnersQuery(new PartnerFilter(PartnerRoleType.Supplier)))).Value;
        var reread = excel.Read(new MemoryStream(exported));
        reread.Select(r => r.Name).ShouldBe(["Nhà cung cấp Một", "Ông Hai"], ignoreOrder: true);
        reread.Single(r => r.Code == "NCC0001").GroupCode.ShouldBe("HH");

        var broken = excel.Export(PartnerRoleType.Supplier,
        [
            new(4, "X1", "Tổ chức", null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null),
            new(5, "X2", "Công ty", "Tên", null, "123", null, null, null, null, null, null, null, null, "KHONG", null, "abc", null, null),
        ]);
        var failed = (await ctx.RunAsync<ImportPartnersCommand, Result<ImportPartnersResult>>(new ImportPartnersCommand(PartnerRoleType.Supplier, broken, DryRun: false))).Value;
        failed.Saved.ShouldBeFalse();
        failed.Errors.ShouldBe(2);
        failed.ErrorReport.ShouldNotBeNull();
        (await ctx.Pg.ScalarAsync<long>(ctx.Database, "select count(*) from partner")).ShouldBe(2);
    }

    private static async Task TermShouldBe(Context ctx, Guid partnerId, int term, bool inherited)
    {
        var detail = (await ctx.RunAsync<GetPartnerQuery, Result<PartnerDetailDto>>(new GetPartnerQuery(partnerId))).Value;
        detail.Roles[0].Effective.PaymentTermDays.ShouldBe(term);
        detail.Roles[0].Effective.TermInherited.ShouldBe(inherited);
    }
}
