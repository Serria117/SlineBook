using System.Globalization;
using SlineBook.Application.Abstractions;
using SlineBook.Application.Common;
using SlineBook.Application.Vouchers;
using SlineBook.UI.Shell;

namespace SlineBook.UI;

/// <summary>
/// "Sửa" unposts a voucher at once. When its form is closed without saving, the voucher goes back to the ledger, so
/// looking at it in edit mode never takes it out of the books.
/// </summary>
internal static class VoucherRepost
{
    /// <summary>Posts the unchanged voucher again. False when that failed and the user chose to stay on the form.</summary>
    public static async Task<bool> BeforeCloseAsync(
        ICommandHandler<PostVoucherCommand, Result<PostVoucherOutcome>> post, IShellService shell, ToastService toasts, Guid id, string number)
    {
        // Its warnings were accepted when it was posted the first time.
        var result = await post.HandleAsync(new PostVoucherCommand(id, true));
        if (result.IsSuccess)
        {
            toasts.Show(string.Format(CultureInfo.InvariantCulture, VoucherPageTexts.RepostedToast, number), ToastKind.Success);
            return true;
        }

        return result.Error!.Code == "voucher.already_posted"
            || await shell.ConfirmAsync(string.Format(CultureInfo.InvariantCulture, VoucherPageTexts.RepostFailed, number, result.Error.Message));
    }
}
