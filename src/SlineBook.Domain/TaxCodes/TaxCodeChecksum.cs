namespace SlineBook.Domain.TaxCodes;

/// <summary>
/// Check digit of a 10-digit enterprise tax code (also the first 10 digits of a branch code), kept separate from the
/// format check. The owner asked for the function to exist but not to be wired into validation yet (ADR-028);
/// it is covered by tests only. Implemented as commonly published: weights
/// 31, 29, 23, 19, 17, 13, 7, 5, 3 on digits 1–9; check digit = 10 − (sum mod 11); a result of 10 is invalid.
/// 12-digit personal IDs have no check digit here.
/// </summary>
public static class TaxCodeChecksum
{
    private static readonly int[] Weights = [31, 29, 23, 19, 17, 13, 7, 5, 3];

    public static bool IsValid(TaxCode taxCode)
    {
        if (taxCode.Kind == TaxCodeKind.PersonalId)
        {
            return true;
        }

        var digits = taxCode.Value[..10];
        var sum = 0;
        for (var i = 0; i < Weights.Length; i++)
        {
            sum += (digits[i] - '0') * Weights[i];
        }

        var check = 10 - (sum % 11);
        return check < 10 && digits[9] - '0' == check;
    }
}
