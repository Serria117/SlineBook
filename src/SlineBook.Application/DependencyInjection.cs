using SlineBook.Domain.Vouchers;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Accounts;
using SlineBook.Application.Auth;
using SlineBook.Application.Banking;
using SlineBook.Application.Banking.Statements;
using SlineBook.Application.Closing;
using SlineBook.Application.Catalogs;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.EInvoices;
using SlineBook.Application.Ledger;
using SlineBook.Application.Opening;
using SlineBook.Application.Partners;
using SlineBook.Application.Policies;
using SlineBook.Application.Portal;
using SlineBook.Application.SlineStore;
using SlineBook.Application.Security;
using SlineBook.Application.Inventory;
using SlineBook.Application.Invoices;
using SlineBook.Application.Reports;
using SlineBook.Application.Settlements;
using SlineBook.Application.Vouchers;
using SlineBook.Regimes.Catalog;

namespace SlineBook.Application;

public static class DependencyInjection
{
    /// <summary>Registers use-case handlers and application services. Handlers are listed explicitly (no scanning).</summary>
    public static IServiceCollection AddSlineBookApplication(this IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ICurrentSession, CurrentSession>();
        // Factory: DI would otherwise pick the IEnumerable<RegimePackage> constructor with an empty sequence.
        services.AddSingleton<IRegimeCatalog>(_ => new BuiltInRegimeCatalog());

        // Per tab (DI scope).
        services.AddScoped<IDatasetContext, DatasetContext>();
        services.AddScoped<Authorizer>();

        services.AddTransient<ICommandHandler<CreateFirstAdminCommand, Result<Guid>>, CreateFirstAdminHandler>();
        services.AddTransient<ICommandHandler<LoginCommand, Result<SignedInUser>>, LoginHandler>();
        services.AddTransient<IQueryHandler<ListDatasetsQuery, Result<IReadOnlyList<CompanyDatasets>>>, ListDatasetsHandler>();
        services.AddTransient<IQueryHandler<ListCompaniesQuery, Result<IReadOnlyList<CompanyOption>>>, ListCompaniesHandler>();
        services.AddTransient<ICommandHandler<CreateCompanyCommand, Result<CompanyOption>>, CreateCompanyHandler>();
        services.AddTransient<ICommandHandler<CreateDatasetCommand, Result<CreatedDataset>>, CreateDatasetHandler>();
        services.AddTransient<ICommandHandler<BackupDatasetCommand, Result<BackupDatasetResult>>, BackupDatasetHandler>();
        services.AddTransient<IQueryHandler<InspectDatasetBackupQuery, Result<DatasetBackupInspection>>, InspectDatasetBackupHandler>();
        services.AddTransient<ICommandHandler<RestoreDatasetCommand, Result<RestoredDataset>>, RestoreDatasetHandler>();
        services.AddTransient<ICommandHandler<DeleteDatasetCommand, Result>, DeleteDatasetHandler>();
        services.AddTransient<IQueryHandler<CheckDatasetUpgradeQuery, Result<DatasetUpgradeInfo>>, CheckDatasetUpgradeHandler>();
        services.AddTransient<ICommandHandler<UpgradeDatasetCommand, Result>, UpgradeDatasetHandler>();
        services.AddTransient<IQueryHandler<OpenDatasetQuery, Result<DatasetSession>>, OpenDatasetHandler>();

        // Chart of accounts and business settings (P3), dataset scope.
        services.AddTransient<IQueryHandler<ListAccountsQuery, Result<IReadOnlyList<AccountDto>>>, ListAccountsHandler>();
        services.AddTransient<ICommandHandler<CreateDetailAccountCommand, Result<AccountDto>>, CreateDetailAccountHandler>();
        services.AddTransient<ICommandHandler<RenameAccountCommand, Result<AccountDto>>, RenameAccountHandler>();
        services.AddTransient<ICommandHandler<SetAccountActiveCommand, Result<AccountDto>>, SetAccountActiveHandler>();
        services.AddTransient<IQueryHandler<GetBusinessSettingsQuery, Result<BusinessSettingsDto>>, GetBusinessSettingsHandler>();
        services.AddTransient<ICommandHandler<ChangePolicyCommand, Result>, ChangePolicyHandler>();
        services.AddTransient<ICommandHandler<UpdateBusinessProfileCommand, Result>, UpdateBusinessProfileHandler>();
        services.AddTransient<ICommandHandler<SaveVatDirectRateCommand, Result<Guid>>, SaveVatDirectRateHandler>();
        services.AddTransient<ICommandHandler<SetVatDirectRateActiveCommand, Result>, SetVatDirectRateActiveHandler>();
        services.AddScoped<IAccountingPolicies, AccountingPolicies>();

        // Partner catalog (P4). Modules with vouchers register their IPartnerReferenceSource later.
        services.AddSingleton<ITaxCodeLookupService, StubTaxCodeLookupService>();
        services.AddScoped<IPartnerUsageChecker, PartnerUsageChecker>();
        services.AddTransient<IQueryHandler<ListPartnersQuery, Result<PagedResult<PartnerListItemDto>>>, ListPartnersHandler>();
        services.AddTransient<IQueryHandler<GetPartnerQuery, Result<PartnerDetailDto>>, GetPartnerHandler>();
        services.AddTransient<IQueryHandler<SuggestPartnerCodeQuery, Result<string>>, SuggestPartnerCodeHandler>();
        services.AddTransient<IQueryHandler<ListPartnerGroupsQuery, Result<PartnerGroupTree>>, ListPartnerGroupsHandler>();
        services.AddTransient<IQueryHandler<GetPartnerLookupsQuery, Result<PartnerLookups>>, GetPartnerLookupsHandler>();
        services.AddTransient<IQueryHandler<ListWardsQuery, Result<IReadOnlyList<LookupItem>>>, ListWardsHandler>();
        services.AddTransient<IQueryHandler<ListBanksQuery, Result<IReadOnlyList<BankDto>>>, ListBanksHandler>();
        services.AddTransient<IQueryHandler<FindTaxCodeDuplicatesQuery, Result<TaxCodeCheckResult>>, FindTaxCodeDuplicatesHandler>();
        services.AddTransient<IQueryHandler<LookupTaxCodeQuery, Result<TaxCodeInfo?>>, LookupTaxCodeHandler>();
        services.AddTransient<ICommandHandler<SavePartnerCommand, Result<SavedPartner>>, SavePartnerHandler>();
        services.AddScoped<IPartnerReferenceSource, VoucherPartnerReferenceSource>();
        services.AddTransient<IQueryHandler<GetVoucherQuery, Result<VoucherDto>>, GetVoucherHandler>();
        services.AddTransient<IQueryHandler<ListVouchersQuery, Result<PagedResult<VoucherListItemDto>>>, ListVouchersHandler>();
        services.AddTransient<IQueryHandler<PreviewVoucherQuery, Result<VoucherPreview>>, PreviewVoucherHandler>();
        services.AddTransient<ICommandHandler<SaveVoucherCommand, Result<SavedVoucher>>, SaveVoucherHandler>();
        services.AddScoped<PostingAccountResolver>();
        services.AddTransient<AccountRuleStore>();
        services.AddTransient<StatementLayoutStore>();
        services.AddTransient<StatementReading>();
        services.AddTransient<IQueryHandler<ListStatementLayoutsQuery, Result<IReadOnlyList<StatementLayout>>>, ListStatementLayoutsHandler>();
        services.AddTransient<ICommandHandler<SaveStatementLayoutCommand, Result<string>>, SaveStatementLayoutHandler>();
        services.AddTransient<ICommandHandler<DeleteStatementLayoutCommand, Result>, DeleteStatementLayoutHandler>();
        services.AddTransient<IQueryHandler<PreviewStatementQuery, Result<StatementPreview>>, PreviewStatementHandler>();
        services.AddTransient<ICommandHandler<ImportStatementCommand, Result<ImportedStatement>>, ImportStatementHandler>();
        services.AddTransient<IQueryHandler<ListStatementsQuery, Result<IReadOnlyList<StatementListItem>>>, ListStatementsHandler>();
        services.AddTransient<IQueryHandler<GetStatementLinesQuery, Result<IReadOnlyList<StatementLineDto>>>, GetStatementLinesHandler>();
        services.AddTransient<ICommandHandler<DeleteStatementCommand, Result>, DeleteStatementHandler>();
        services.AddTransient<IQueryHandler<GetStatementSampleQuery, Result<StatementSample>>, GetStatementSampleHandler>();
        services.AddTransient<IQueryHandler<GetAccountRulesQuery, Result<AccountRules>>, GetAccountRulesHandler>();
        services.AddTransient<ICommandHandler<SaveAccountRuleCommand, Result>, SaveAccountRuleHandler>();
        services.AddTransient<IQueryHandler<GetVatListingQuery, Result<VatListing>>, GetVatListingHandler>();
        services.AddTransient<IQueryHandler<GetDebtAgingQuery, Result<IReadOnlyList<DebtAgingRow>>>, GetDebtAgingHandler>();
        services.AddTransient<IQueryHandler<GetDebtSummaryQuery, Result<IReadOnlyList<DebtSummaryRow>>>, GetDebtSummaryHandler>();
        services.AddTransient<IQueryHandler<GetDebtStatementQuery, Result<DebtStatement>>, GetDebtStatementHandler>();
        services.AddTransient<IQueryHandler<GetVatClosingQuery, Result<VatClosingDto>>, GetVatClosingHandler>();
        services.AddTransient<ICommandHandler<CloseVatCommand, Result<SavedVoucher>>, CloseVatHandler>();
        services.AddTransient<IQueryHandler<GetProfitClosingQuery, Result<ProfitClosingDto>>, GetProfitClosingHandler>();
        services.AddTransient<ICommandHandler<CloseProfitCommand, Result<SavedVoucher>>, CloseProfitHandler>();
        services.AddTransient<ICommandHandler<CarryForwardProfitCommand, Result<SavedVoucher>>, CarryForwardProfitHandler>();
        services.AddTransient<IQueryHandler<GetPeriodLockQuery, Result<PeriodLockDto>>, GetPeriodLockHandler>();
        services.AddTransient<ICommandHandler<SetPeriodLockCommand, Result>, SetPeriodLockHandler>();
        services.AddTransient<IQueryHandler<GetTrialBalanceQuery, Result<TrialBalance>>, GetTrialBalanceHandler>();
        services.AddTransient<ICommandHandler<SaveAdjustmentCommand, Result<SavedVoucher>>, SaveAdjustmentHandler>();
        services.AddTransient<IQueryHandler<GetReturnableLinesQuery, Result<IReadOnlyList<ReturnableLineDto>>>, GetReturnableLinesHandler>();
        services.AddTransient<ICommandHandler<ApplyPaymentDiscountCommand, Result<SavedVoucher>>, ApplyPaymentDiscountHandler>();
        services.AddTransient<ICommandHandler<SaveInvoiceCommand, Result<SavedVoucher>>, SaveInvoiceHandler>();
        services.AddTransient<IQueryHandler<GetVatFilingPeriodStartQuery, Result<DateOnly>>, GetVatFilingPeriodStartHandler>();
        services.AddTransient<ICommandHandler<PostVoucherCommand, Result<PostVoucherOutcome>>, PostVoucherHandler>();
        services.AddTransient<ICommandHandler<UnpostVoucherCommand, Result>, UnpostVoucherHandler>();
        services.AddTransient<ICommandHandler<DeleteVoucherCommand, Result>, DeleteVoucherHandler>();
        services.AddTransient<IQueryHandler<ListBankAccountsQuery, Result<IReadOnlyList<BankAccountDto>>>, ListBankAccountsHandler>();
        services.AddTransient<IQueryHandler<GetBankGlOptionsQuery, Result<BankGlOptions>>, GetBankGlOptionsHandler>();
        services.AddTransient<ICommandHandler<SaveBankAccountCommand, Result<SavedBankAccount>>, SaveBankAccountHandler>();
        services.AddTransient<ICommandHandler<SetBankAccountActiveCommand, Result>, SetBankAccountActiveHandler>();
        services.AddTransient<IQueryHandler<GetOpeningBalancesQuery, Result<OpeningBalanceSheet>>, GetOpeningBalancesHandler>();
        services.AddTransient<IQueryHandler<GetOpeningOptionsQuery, Result<OpeningOptions>>, GetOpeningOptionsHandler>();
        services.AddTransient<ICommandHandler<SaveOpeningBalancesCommand, Result<int>>, SaveOpeningBalancesHandler>();
        services.AddTransient<IQueryHandler<GetOpenDebtsQuery, Result<OpenDebts>>, GetOpenDebtsHandler>();
        services.AddTransient<IQueryHandler<ListSettlementsQuery, Result<IReadOnlyList<SettlementDto>>>, ListSettlementsHandler>();
        services.AddTransient<ICommandHandler<SettleCommand, Result<int>>, SettleHandler>();
        services.AddTransient<ICommandHandler<UnsettleCommand, Result>, UnsettleHandler>();
        services.AddTransient<IQueryHandler<GetAccountLedgerQuery, Result<AccountLedger>>, GetAccountLedgerHandler>();
        services.AddTransient<IQueryHandler<GetOpeningTemplateQuery, Result<byte[]>>, GetOpeningTemplateHandler>();
        services.AddTransient<ICommandHandler<ReadOpeningExcelCommand, Result<OpeningImportResult>>, ReadOpeningExcelHandler>();
        services.AddTransient<ICommandHandler<SetPartnersActiveCommand, Result<int>>, SetPartnersActiveHandler>();
        services.AddTransient<ICommandHandler<DeletePartnerCommand, Result>, DeletePartnerHandler>();
        services.AddTransient<ICommandHandler<MovePartnersToGroupCommand, Result<int>>, MovePartnersToGroupHandler>();
        services.AddTransient<ICommandHandler<MergePartnersCommand, Result>, MergePartnersHandler>();
        services.AddTransient<ICommandHandler<SavePartnerGroupCommand, Result<PartnerGroupDto>>, SavePartnerGroupHandler>();
        services.AddTransient<IQueryHandler<PreviewGroupDefaultsChangeQuery, Result<GroupDefaultsChangePreview>>, PreviewGroupDefaultsChangeHandler>();
        services.AddTransient<ICommandHandler<SetPartnerGroupActiveCommand, Result>, SetPartnerGroupActiveHandler>();
        services.AddTransient<ICommandHandler<DeletePartnerGroupCommand, Result>, DeletePartnerGroupHandler>();
        services.AddTransient<IQueryHandler<ListCodeSequencesQuery, Result<IReadOnlyList<CodeSequenceDto>>>, ListCodeSequencesHandler>();
        services.AddTransient<ICommandHandler<UpdateCodeSequenceCommand, Result<CodeSequenceDto>>, UpdateCodeSequenceHandler>();
        services.AddTransient<IQueryHandler<ListSavedFiltersQuery, Result<IReadOnlyList<SavedFilterDto>>>, ListSavedFiltersHandler>();
        services.AddTransient<ICommandHandler<SaveFilterCommand, Result<SavedFilterDto>>, SaveFilterHandler>();
        services.AddTransient<ICommandHandler<DeleteSavedFilterCommand, Result>, DeleteSavedFilterHandler>();
        services.AddTransient<IQueryHandler<ExportPartnersQuery, Result<byte[]>>, ExportPartnersHandler>();
        services.AddTransient<IQueryHandler<GetPartnerTemplateQuery, Result<byte[]>>, GetPartnerTemplateHandler>();
        services.AddTransient<ICommandHandler<ImportPartnersCommand, Result<ImportPartnersResult>>, ImportPartnersHandler>();

        // Generic catalogs.
        services.AddTransient<ICommandHandler<ImportEInvoicesCommand, Result<ImportEInvoicesResult>>, ImportEInvoicesHandler>();
        services.AddTransient<ICommandHandler<FetchPortalInvoicesCommand, Result<FetchPortalInvoicesResult>>, FetchPortalInvoicesHandler>();
        services.AddTransient<IQueryHandler<ListPortalFetchRunsQuery, Result<IReadOnlyList<PortalFetchRunDto>>>, ListPortalFetchRunsHandler>();
        services.AddTransient<IQueryHandler<ListPortalPendingInvoicesQuery, Result<IReadOnlyList<PortalPendingInvoiceDto>>>, ListPortalPendingInvoicesHandler>();
        services.AddTransient<IQueryHandler<ListEInvoicesQuery, Result<IReadOnlyList<EInvoiceListItem>>>, ListEInvoicesHandler>();
        services.AddTransient<ICommandHandler<ReceiveEInvoiceCommand, Result<ReceivedEInvoice>>, ReceiveEInvoiceHandler>();
        services.AddTransient<IQueryHandler<GetSlineConnectionQuery, Result<SlineConnectionView>>, GetSlineConnectionHandler>();
        services.AddTransient<ICommandHandler<SaveSlineConnectionCommand, Result>, SaveSlineConnectionHandler>();
        services.AddTransient<ICommandHandler<RemoveSlineConnectionCommand, Result>, RemoveSlineConnectionHandler>();
        services.AddTransient<ICommandHandler<TestSlineConnectionCommand, Result<SlineConnectionTest>>, TestSlineConnectionHandler>();
        services.AddTransient<ICommandHandler<SyncInvoiceStoreCommand, Result<SyncInvoiceStoreResult>>, SyncInvoiceStoreHandler>();
        services.AddTransient<IQueryHandler<GetEInvoiceQuery, Result<EInvoiceDto>>, GetEInvoiceHandler>();
        services.AddTransient<ICommandHandler<SetEInvoiceIgnoredCommand, Result>, SetEInvoiceIgnoredHandler>();
        services.AddTransient<ICommandHandler<DeleteEInvoiceCommand, Result>, DeleteEInvoiceHandler>();
        services.AddTransient<IQueryHandler<GetEInvoiceDraftQuery, Result<EInvoiceDraft>>, GetEInvoiceDraftHandler>();
        services.AddTransient<IQueryHandler<FillFromEInvoicesQuery, Result<EInvoiceFill>>, FillFromEInvoicesHandler>();
        services.AddTransient<ICommandHandler<CreateEInvoiceVouchersCommand, Result<CreatedEInvoiceVouchers>>, CreateEInvoiceVouchersHandler>();
        services.AddTransient<ICommandHandler<LinkEInvoiceCommand, Result>, LinkEInvoiceHandler>();
        services.AddTransient<ICommandHandler<BatchCreateEInvoiceVouchersCommand, Result<BatchEInvoiceResult>>, BatchCreateEInvoiceVouchersHandler>();
        services.AddTransient<IQueryHandler<ListEInvoiceMemoryQuery, Result<EInvoiceMemory>>, ListEInvoiceMemoryHandler>();
        services.AddTransient<ICommandHandler<UpdateItemMappingCommand, Result>, UpdateItemMappingHandler>();
        services.AddTransient<ICommandHandler<DeleteEInvoiceMemoryCommand, Result>, DeleteEInvoiceMemoryHandler>();
        services.AddTransient<IQueryHandler<ListCatalogItemsQuery, Result<IReadOnlyList<CatalogItemDto>>>, ListCatalogItemsHandler>();
        services.AddTransient<ICommandHandler<CreateCatalogItemCommand, Result<CatalogItemDto>>, CreateCatalogItemHandler>();
        services.AddTransient<ICommandHandler<UpdateCatalogItemCommand, Result<CatalogItemDto>>, UpdateCatalogItemHandler>();
        services.AddTransient<ICommandHandler<DeleteCatalogItemCommand, Result>, DeleteCatalogItemHandler>();
        services.AddTransient<IQueryHandler<ListItemsQuery, Result<IReadOnlyList<ItemDto>>>, ListItemsHandler>();
        services.AddTransient<IQueryHandler<GetItemQuery, Result<ItemDto>>, GetItemHandler>();
        services.AddTransient<ICommandHandler<SaveItemCommand, Result<ItemDto>>, SaveItemHandler>();
        services.AddTransient<ICommandHandler<DeleteItemCommand, Result>, DeleteItemHandler>();
        services.AddTransient<IQueryHandler<SuggestItemAccountsQuery, Result<ItemAccountSuggestion>>, SuggestItemAccountsHandler>();
        services.AddTransient<IQueryHandler<GetEInvoiceCorrectionQuery, Result<EInvoiceCorrection>>, GetEInvoiceCorrectionHandler>();
        services.AddTransient<ICommandHandler<CreateEInvoiceCorrectionCommand, Result<CreatedEInvoiceVouchers>>, CreateEInvoiceCorrectionHandler>();
        services.AddTransient<ICommandHandler<ReplaceEInvoiceVouchersCommand, Result<CreatedEInvoiceVouchers>>, ReplaceEInvoiceVouchersHandler>();
        services.AddTransient<IQueryHandler<ListOpeningStockQuery, Result<OpeningStockList>>, ListOpeningStockHandler>();
        services.AddTransient<ICommandHandler<SaveOpeningStockCommand, Result>, SaveOpeningStockHandler>();
        services.AddTransient<ICommandHandler<DeleteOpeningStockCommand, Result>, DeleteOpeningStockHandler>();
        services.AddTransient<ICommandHandler<CalculateStockCostCommand, Result<StockCostResult>>, CalculateStockCostHandler>();
        services.AddTransient<ICommandHandler<SaveStockVoucherCommand, Result<SavedVoucher>>, SaveStockVoucherHandler>();
        services.AddTransient<ICommandHandler<SaveStockTransferCommand, Result<SavedVoucher>>, SaveStockTransferHandler>();
        services.AddTransient<IQueryHandler<StockSummaryQuery, Result<IReadOnlyList<StockSummaryRow>>>, StockSummaryHandler>();
        services.AddTransient<IQueryHandler<StockCardQuery, Result<StockCard>>, StockCardHandler>();
        services.AddTransient<IQueryHandler<GetStockSettingsQuery, Result<StockSettingsDto>>, GetStockSettingsHandler>();
        services.AddTransient<ICommandHandler<SetStockSettingsCommand, Result>, SetStockSettingsHandler>();

        return services;
    }
}
