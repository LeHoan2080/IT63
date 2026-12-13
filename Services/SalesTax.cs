namespace BookSalesCore.Services;

public static class SalesTax
{
    // Tiền thuế của một dòng, làm tròn đến đồng (VND không có phần lẻ).
    public static decimal Calculate(decimal lineTotal, decimal ratePercent) =>
        decimal.Round(lineTotal * ratePercent / 100m, 0, MidpointRounding.AwayFromZero);

    public static string FormatRate(decimal ratePercent) =>
        ratePercent.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + "%";
}
