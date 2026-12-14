namespace BookSalesCore.ViewModels.Dashboard;

public class DashboardViewModel
{
    public DateTime FromDate { get; set; }

    public DateTime ToDate { get; set; }

    public decimal TotalSales { get; set; }

    public int PendingQuotationCount { get; set; }

    public int ConfirmedOrderCount { get; set; }

    public List<DashboardTopBookViewModel> TopBooks { get; set; } = [];

    public RevenueChartViewModel RevenueChart { get; set; } = new();

    public RevenueTrendViewModel RevenueTrend { get; set; } = new();

    public string ActiveRevenueTab { get; set; } = "dimension";
}

public class DashboardTopBookViewModel
{
    public string SKU { get; set; } = string.Empty;

    public string BookTitle { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public decimal TotalSales { get; set; }
}


// Biểu đồ cột doanh thu thuần theo chiều phân tích (ngành hàng / khách hàng / sách).
public class RevenueChartViewModel
{
    public const string ByCategory = "category";
    public const string ByCustomer = "customer";
    public const string ByBook = "book";

    public string GroupBy { get; set; } = ByCategory;
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
    public int Top { get; set; } = 10;
    public long? CategoryId { get; set; }
    public string TrendInterval { get; set; } = RevenueTrendViewModel.ByMonth;
    public DateTime TrendFromMonth { get; set; }
    public DateTime TrendToMonth { get; set; }
    public int TrendTop { get; set; } = 10;
    public string? FilterError { get; set; }
    public string? CategoryPath { get; set; }
    public List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> CategoryOptions { get; set; } = [];
    public List<RevenueChartItem> Items { get; set; } = [];

    // Tổng doanh thu thuần của mọi mục (kể cả các mục ngoài top).
    public decimal Total { get; set; }
    public int OtherCount { get; set; }
    public decimal OtherAmount { get; set; }

    public string DimensionLabel => GroupBy switch
    {
        ByCustomer => "khách hàng",
        ByBook => "sách",
        _ => "ngành hàng"
    };
}

public class RevenueChartItem
{
    public long? Id { get; set; }
    public string Label { get; set; } = string.Empty;
    public string? Code { get; set; }
    public decimal Amount { get; set; }
    public int Quantity { get; set; }
}

public class RevenueTrendViewModel
{
    public const string ByYear = "year";
    public const string ByMonth = "month";
    public const string ByWeek = "week";

    public string Interval { get; set; } = ByMonth;
    public DateTime FromMonth { get; set; }
    public DateTime ToMonth { get; set; }
    public int Top { get; set; } = 10;
    public List<RevenueTrendItem> Items { get; set; } = [];
    public bool HasData { get; set; }
    public decimal Total { get; set; }
    public int OtherCount { get; set; }
    public decimal OtherAmount { get; set; }
    public string? FilterError { get; set; }
    public string DimensionGroupBy { get; set; } = RevenueChartViewModel.ByCategory;
    public DateTime DimensionFromDate { get; set; }
    public DateTime DimensionToDate { get; set; }
    public int DimensionTop { get; set; } = 10;
    public long? DimensionCategoryId { get; set; }
}

public class RevenueTrendItem
{
    public DateTime PeriodStart { get; set; }
    public string Label { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}
