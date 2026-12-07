namespace SlineBook.UI.Pages;

/// <summary>Vietnamese texts for number/date input validation (global rule 11).</summary>
internal static class FormatTexts
{
    public const string DateInvalid = "Ngày không hợp lệ (dd/mm/yyyy).";
    public const string DateInvalidChar = "Chỉ được nhập chữ số theo dạng dd/mm/yyyy.";
    public const string DateInvalidDay = "Ngày phải từ 01 đến 31.";
    public const string DateInvalidMonth = "Tháng phải từ 01 đến 12.";
    public const string DateIncomplete = "Nhập đủ ngày theo dạng dd/mm/yyyy.";
    public const string DateOutOfRange = "Năm phải từ 1900 đến 2100.";
    public const string PickDate = "Chọn ngày";
    public const string PrevMonth = "Tháng trước";
    public const string NextMonth = "Tháng sau";
    public const string Today = "Hôm nay";
    public const string Clear = "Xóa";
    public const string MonthFormat = "Tháng {0}";

    public static readonly string[] Weekdays = ["T2", "T3", "T4", "T5", "T6", "T7", "CN"];
}
