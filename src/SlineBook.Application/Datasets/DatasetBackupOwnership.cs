using System.Globalization;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Master;

namespace SlineBook.Application.Datasets;

public sealed record BackupOwnershipCheck(bool IsMatch, string Message);

/// <summary>
/// Verifies whether a backup package's owner company matches the selected target company by tax code (MST).
/// </summary>
public static class DatasetBackupOwnership
{
    public static BackupOwnershipCheck Check(BackupCompanyInfo backupCompany, Company targetCompany)
    {
        var backupTax = NormalizeTaxCode(backupCompany.TaxCode);
        var targetTax = NormalizeTaxCode(targetCompany.TaxCode);

        if (backupTax is not null && targetTax is not null)
        {
            if (string.Equals(backupTax, targetTax, StringComparison.OrdinalIgnoreCase))
            {
                return new BackupOwnershipCheck(
                    true,
                    string.Format(CultureInfo.CurrentCulture, AppMessages.BackupTaxCodeMatch, targetTax));
            }

            return new BackupOwnershipCheck(
                false,
                string.Format(
                    CultureInfo.CurrentCulture,
                    AppMessages.BackupTaxCodeMismatch,
                    backupCompany.Name,
                    backupTax,
                    targetCompany.Name,
                    targetTax));
        }

        if (backupTax is not null && targetTax is null)
        {
            return new BackupOwnershipCheck(
                false,
                string.Format(
                    CultureInfo.CurrentCulture,
                    AppMessages.BackupHasTaxCodeTargetNone,
                    backupCompany.Name,
                    backupTax,
                    targetCompany.Name));
        }

        if (backupTax is null && targetTax is not null)
        {
            return new BackupOwnershipCheck(
                false,
                string.Format(
                    CultureInfo.CurrentCulture,
                    AppMessages.BackupNoTaxCodeTargetHas,
                    backupCompany.Name,
                    targetCompany.Name,
                    targetTax));
        }

        // Neither company has an MST; allow restore only when restoring to the exact same CompanyId.
        if (backupCompany.CompanyId == targetCompany.Id)
        {
            return new BackupOwnershipCheck(true, AppMessages.BackupNoTaxCodeSameCompany);
        }

        return new BackupOwnershipCheck(false, AppMessages.BackupNoTaxCodeDifferentCompany);
    }

    private static string? NormalizeTaxCode(string? taxCode) =>
        string.IsNullOrWhiteSpace(taxCode) ? null : taxCode.Trim().ToUpperInvariant();
}
