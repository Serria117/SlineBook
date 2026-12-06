namespace SlineBook.Domain.Vouchers;

/// <summary>
/// Role an account plays in a posting. The posting engine names roles; the regime package maps each role to an
/// account number per regime (TT133, TT200, TT99), and a dataset may override the mapping with a detail account
/// (ADR-037). Stored by name in <c>posting_role_override</c>, so never rename a member.
/// </summary>
public enum PostingRole
{
    Cash = 1,
    Bank,
    PayableSupplier,
    ReceivableCustomer,
    EmployeeAdvance,
    PayableEmployee,
    GoodsInventory,
    MaterialInventory,
    ToolInventory,
    GoodsInTransit,
    FinishedGoodsInventory,
    GoodsOnConsignment,
    FixedAsset,
    PrepaidExpense,
    VatInputGoods,
    VatInputFixedAsset,
    VatOutput,
    VatPayable,
    RevenueGoods,
    RevenueProduct,
    RevenueService,
    RevenueDiscount,
    RevenueReturns,
    RevenueAllowance,
    UnearnedRevenue,
    FinancialIncome,
    FinancialExpense,
    CostOfGoodsSold,
    WorkInProgress,
    SellingExpense,
    AdminExpense,
    BankFee,
    PaymentDiscountReceived,
    PaymentDiscountGiven,
}
