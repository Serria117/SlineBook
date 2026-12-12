using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Datasets;
using SlineBook.Application.EInvoices;
using SlineBook.Desktop.Shell;
using SlineBook.Domain.EInvoices;
using SlineBook.UI.Shell;

namespace SlineBook.Desktop.Services;

/// <summary>Takes what the Chrome extension sends into the dataset that is open in the shell. Never switches dataset.</summary>
public sealed class ExtensionBridgeHost(IServiceProvider services, ShellService shell, EInvoiceInbound inbound) : IExtensionBridgeHost
{
    private const string NotOpen = "SlineBook chưa mở dữ liệu kế toán. Đăng nhập và mở dữ liệu rồi gửi lại.";

    public Task<ExtensionReply> PingAsync(CancellationToken cancellationToken) =>
        Task.FromResult(shell.Session is { } session
            ? new ExtensionReply(true, Opened(session))
            : new ExtensionReply(false, NotOpen));

    public async Task<ExtensionReply> ReceiveAsync(ExtensionInvoice invoice, CancellationToken cancellationToken)
    {
        if (shell.Session is not { } session)
        {
            return new ExtensionReply(false, NotOpen);
        }

        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IDatasetContext>().Open(session);
        var result = await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<ReceiveEInvoiceCommand, Result<ReceivedEInvoice>>>()
            .HandleAsync(new ReceiveEInvoiceCommand(invoice.Detail, invoice.Original, invoice.OriginalIsZip), cancellationToken);
        if (result.IsFailure)
        {
            return new ExtensionReply(false, $"{result.Error!.Message} {Opened(session)}");
        }

        var received = result.Value;
        var message = $"Hóa đơn {received.Series} số {received.InvoiceNo} " + received.State switch
        {
            ReceivedEInvoiceState.Added => "đã vào danh sách.",
            ReceivedEInvoiceState.Updated => "đã được cập nhật.",
            _ => "đã có sẵn trong danh sách.",
        };
        var open = invoice.OpenVoucher && received.Next != ReceivedEInvoiceNext.Nothing;
        if (invoice.OpenVoucher)
        {
            message += received.Next switch
            {
                ReceivedEInvoiceNext.CreateVoucher => " Đã mở màn hình lập chứng từ trong SlineBook.",
                ReceivedEInvoiceNext.Correct => " Đã mở màn hình xử lý trong SlineBook.",
                _ => " Không mở lập chứng từ: hóa đơn đã có chứng từ hoặc không lập được, xem trong danh sách.",
            };
        }

        await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
        {
            // The dataset may have been closed or switched while importing.
            if (shell.Session?.DatasetId != session.DatasetId)
            {
                return;
            }

            if (open)
            {
                shell.OpenModule(received.Direction == EInvoiceDirection.Sale ? "sales-einvoices" : "purchase-einvoices");
                shell.BringToFront();
            }

            inbound.Notify(received.Direction, open ? received.Id : null, received.Next == ReceivedEInvoiceNext.Correct);
            shell.ShowToast(message);
        });
        return new ExtensionReply(true, $"{message} {Opened(session)}");
    }

    private static string Opened(DatasetSession session) =>
        $"Đang mở: {session.CompanyName} (MST {session.TaxCode}).";
}
