using SlineBook.Domain.Common;

namespace SlineBook.Domain.Inventory;

/// <summary>
/// One stock receipt or issue written when a voucher line that goes through a warehouse is posted, and removed when the
/// voucher is unposted. A receipt carries its value; the value of an issue (its cost), and of goods a customer returns,
/// is set by <see cref="StockCosting"/>.
/// </summary>
public sealed class StockMovement : Entity
{
    private StockMovement()
    {
    }

    public Guid VoucherId { get; private set; }

    public Guid VoucherLineId { get; private set; }

    public DateOnly PostingDate { get; private set; }

    public Guid ItemId { get; private set; }

    public Guid WarehouseId { get; private set; }

    /// <summary>Inventory account (15x) the goods sit on: debited by the receipt, credited by the issue.</summary>
    public Guid AccountId { get; private set; }

    public bool IsReceipt { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>
    /// On an issue that returns purchased goods, or a purchase allowance, the value the voucher credits to the inventory
    /// account; null otherwise.
    /// <see cref="Amount"/> stays the cost actually taken from stock.
    /// </summary>
    public decimal? ReturnValue { get; private set; }

    /// <summary>
    /// On the receipt of goods a customer returns, the issue of the sale it reverses, whose cost gives this receipt its
    /// value; null otherwise.
    /// </summary>
    public Guid? SourceMovementId { get; private set; }

    /// <summary>
    /// On the receipt side of a warehouse transfer, the issue at the source warehouse, whose cost the receipt always
    /// carries; null otherwise.
    /// </summary>
    public Guid? TransferMovementId { get; private set; }

    /// <summary>
    /// On a purchase allowance (a value-only issue, quantity 0), how many units of the source purchase line it is for,
    /// fixed when posted; null on other movements.
    /// </summary>
    public decimal? AllowanceQuantity { get; private set; }

    /// <summary>A movement priced before the period-end average was calculated.</summary>
    public bool IsCostProvisional { get; private set; }

    /// <summary>Order of posting, to order movements of the same day.</summary>
    public long Sequence { get; private set; }

    public static StockMovement Create(
        Guid voucherId, Guid voucherLineId, DateOnly postingDate, Guid itemId, Guid warehouseId, Guid accountId,
        bool isReceipt, decimal quantity, decimal amount, long sequence, decimal? returnValue = null, Guid? sourceMovementId = null,
        decimal? allowanceQuantity = null, Guid? transferMovementId = null)
    {
        if ((allowanceQuantity is null ? quantity <= 0m : isReceipt || returnValue is null || quantity != 0m || allowanceQuantity < 0m)
            || amount < 0m || returnValue is < 0m || (isReceipt && returnValue is not null)
            || (!isReceipt && sourceMovementId is not null)
            || (transferMovementId is not null && (!isReceipt || sourceMovementId is not null)))
        {
            throw new DomainException("stock.movement_invalid", "Số lượng nhập, xuất kho phải lớn hơn 0.");
        }

        return new StockMovement
        {
            VoucherId = voucherId,
            VoucherLineId = voucherLineId,
            PostingDate = postingDate,
            ItemId = itemId,
            WarehouseId = warehouseId,
            AccountId = accountId,
            IsReceipt = isReceipt,
            Quantity = quantity,
            Amount = amount,
            Sequence = sequence,
            ReturnValue = returnValue,
            SourceMovementId = sourceMovementId,
            AllowanceQuantity = allowanceQuantity,
            TransferMovementId = transferMovementId,
        };
    }

    /// <summary>Sets the cost of an issue, or the value of goods a customer returns or that arrive by transfer.</summary>
    public void SetCost(decimal amount, bool provisional)
    {
        if (IsReceipt && SourceMovementId is null && TransferMovementId is null)
        {
            throw new DomainException("stock.cost_on_receipt", "Giá nhập kho lấy từ chứng từ, không tính lại.");
        }

        Amount = amount;
        IsCostProvisional = provisional;
    }
}

/// <summary>Opening stock of one item in one warehouse at the dataset's accounting start date.</summary>
public sealed class OpeningStock : AuditableEntity
{
    private OpeningStock()
    {
    }

    public Guid ItemId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal Amount { get; private set; }

    public static OpeningStock Create(Guid itemId, Guid warehouseId, decimal quantity, decimal amount)
    {
        if (itemId == Guid.Empty || warehouseId == Guid.Empty)
        {
            throw new DomainException("stock.opening_key", "Chọn kho và mã hàng.");
        }

        var stock = new OpeningStock { ItemId = itemId, WarehouseId = warehouseId };
        stock.Update(quantity, amount);
        return stock;
    }

    public void Update(decimal quantity, decimal amount)
    {
        if (quantity <= 0m || amount < 0m)
        {
            throw new DomainException("stock.opening_invalid", "Số lượng tồn đầu phải lớn hơn 0, giá trị không được âm.");
        }

        Quantity = quantity;
        Amount = amount;
    }
}
