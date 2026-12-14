using System.Diagnostics;
using System.Globalization;
using System.Security.Claims;
using BookSalesCore.Data;
using Microsoft.AspNetCore.Mvc;
using BookSalesCore.Models;
using BookSalesCore.Models.Entities;
using BookSalesCore.Services.Catalog;
using BookSalesCore.ViewModels.Dashboard;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Controllers;

public class HomeController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ProductCategoryService _categories;
    private readonly TimeZoneInfo _vietnamTimeZone;

    public HomeController(ApplicationDbContext context, ProductCategoryService categories)
    {
        _context = context;
        _categories = categories;
        _vietnamTimeZone = GetVietnamTimeZone();
    }

    public async Task<IActionResult> Index(
        string? groupBy,
        DateTime? chartFrom,
        DateTime? chartTo,
        int top = 10,
        long? categoryId = null,
        string? activeTab = null,
        string? trendBy = null,
        string? trendFromMonth = null,
        string? trendToMonth = null,
        int trendTop = 10)
    {
        var canViewAllOrders =
            User.IsInRole("Administrator") || User.IsInRole("SalesManager");
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!canViewAllOrders &&
            (!User.IsInRole("SalesStaff") || string.IsNullOrWhiteSpace(userId)))
        {
            return Forbid();
        }

        var today = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.UtcNow,
            _vietnamTimeZone).Date;
        var startDate = new DateTime(today.Year, today.Month, 1);
        var endDate = new DateTime(
            today.Year,
            today.Month,
            DateTime.DaysInMonth(today.Year, today.Month));
        var trendStartMonth = ParseMonth(
            trendFromMonth,
            new DateTime(today.Year, 1, 1),
            out var invalidTrendStart);
        var trendEndMonth = ParseMonth(
            trendToMonth,
            new DateTime(today.Year, 12, 1),
            out var invalidTrendEnd);
        var reversedTrendRange = trendStartMonth > trendEndMonth;
        if (trendStartMonth > trendEndMonth)
        {
            (trendStartMonth, trendEndMonth) = (trendEndMonth, trendStartMonth);
        }

        trendBy = trendBy is RevenueTrendViewModel.ByYear or RevenueTrendViewModel.ByWeek
            ? trendBy
            : RevenueTrendViewModel.ByMonth;
        activeTab = activeTab == "trend" ? "trend" : "dimension";

        var utcStart = ConvertVietnamDateToUtc(startDate);
        var utcEndExclusive = ConvertVietnamDateToUtc(endDate.AddDays(1));

        IQueryable<SalesOrder> orders = _context.SalesOrders
            .AsNoTracking()
            .Where(order => order.OrderType == SalesOrder.TypeSale);
        // Đơn trả hàng đã duyệt làm giảm doanh thu (nhân viên: đơn trả của đơn bán do mình tạo).
        var returns = _context.SalesOrders
            .AsNoTracking()
            .Where(order => order.OrderType == SalesOrder.TypeReturn);
        if (!canViewAllOrders)
        {
            orders = orders.Where(order => order.CreatedByUserId == userId);
            returns = returns.Where(order => order.OriginalSalesOrder!.CreatedByUserId == userId);
        }

        var confirmedReturns = returns.Where(order =>
            order.Status == "Confirmed" &&
            order.ConfirmedAt.HasValue &&
            order.ConfirmedAt.Value >= utcStart &&
            order.ConfirmedAt.Value < utcEndExclusive);

        var confirmedOrders = orders.Where(order =>
            order.Status == "Confirmed" &&
            order.ConfirmedAt.HasValue &&
            order.ConfirmedAt.Value >= utcStart &&
            order.ConfirmedAt.Value < utcEndExclusive);

        var totalSales = (await confirmedOrders
            .Select(order => (decimal?)order.TotalAfterTax)
            .SumAsync() ?? 0m)
            - (await confirmedReturns
            .Select(order => (decimal?)order.TotalAfterTax)
            .SumAsync() ?? 0m);

        var confirmedOrderCount = await confirmedOrders.CountAsync();
        var pendingQuotationCount = await orders.CountAsync(order =>
            order.Status == "Draft" || order.Status == "Sent");

        var topBooks = await (
            from line in _context.SalesOrderLines.AsNoTracking()
            join order in confirmedOrders.Concat(confirmedReturns)
                on line.SalesOrderId equals order.SalesOrderId
            let sign = order.OrderType == SalesOrder.TypeReturn ? -1 : 1
            group new { Quantity = sign * line.Quantity, LineTotal = sign * line.LineTotalAfterTax } by new
            {
                line.SKUSnapshot,
                line.BookTitleSnapshot
            }
            into bookGroup
            orderby bookGroup.Sum(line => line.Quantity) descending
            select new DashboardTopBookViewModel
            {
                SKU = bookGroup.Key.SKUSnapshot,
                BookTitle = bookGroup.Key.BookTitleSnapshot,
                Quantity = bookGroup.Sum(line => line.Quantity),
                TotalSales = bookGroup.Sum(line => line.LineTotal)
            })
            .Take(5)
            .ToListAsync();

        var revenueChart = await BuildRevenueChartAsync(
            groupBy, chartFrom ?? startDate, chartTo ?? endDate, top, categoryId, canViewAllOrders, userId);
        var revenueTrend = await BuildRevenueTrendAsync(
            trendBy, trendStartMonth, trendEndMonth, trendTop, canViewAllOrders, userId);
        var invalidChartDate =
            (ModelState.TryGetValue(nameof(chartFrom), out var chartFromState) &&
             chartFromState.Errors.Count > 0) ||
            (ModelState.TryGetValue(nameof(chartTo), out var chartToState) &&
             chartToState.Errors.Count > 0);
        var reversedChartRange = chartFrom.HasValue && chartTo.HasValue &&
                                 chartFrom.Value.Date > chartTo.Value.Date;
        revenueChart.FilterError = invalidChartDate
            ? "Ngày lọc không hợp lệ. Vui lòng chọn lại ngày bắt đầu và ngày kết thúc."
            : reversedChartRange
                ? "Ngày bắt đầu sau ngày kết thúc; hệ thống đã tự đảo khoảng ngày."
                : null;
        revenueChart.TrendInterval = revenueTrend.Interval;
        revenueChart.TrendFromMonth = revenueTrend.FromMonth;
        revenueChart.TrendToMonth = revenueTrend.ToMonth;
        revenueChart.TrendTop = revenueTrend.Top;
        revenueTrend.DimensionGroupBy = revenueChart.GroupBy;
        revenueTrend.DimensionFromDate = revenueChart.FromDate;
        revenueTrend.DimensionToDate = revenueChart.ToDate;
        revenueTrend.DimensionTop = revenueChart.Top;
        revenueTrend.DimensionCategoryId = revenueChart.CategoryId;
        var trendFilterErrors = new List<string>();
        if (invalidTrendStart || invalidTrendEnd)
        {
            trendFilterErrors.Add("Tháng không hợp lệ; ô không hợp lệ đã được đặt về tháng mặc định.");
        }

        if (reversedTrendRange)
        {
            trendFilterErrors.Add("Tháng bắt đầu sau tháng kết thúc; hệ thống đã tự đảo khoảng tháng.");
        }

        revenueTrend.FilterError = trendFilterErrors.Count == 0
            ? null
            : string.Join(" ", trendFilterErrors);

        return View(new DashboardViewModel
        {
            FromDate = startDate,
            ToDate = endDate,
            TotalSales = totalSales,
            PendingQuotationCount = pendingQuotationCount,
            ConfirmedOrderCount = confirmedOrderCount,
            TopBooks = topBooks,
            RevenueChart = revenueChart,
            RevenueTrend = revenueTrend,
            ActiveRevenueTab = activeTab
        });
    }

    private async Task<RevenueTrendViewModel> BuildRevenueTrendAsync(
        string interval,
        DateTime fromMonth,
        DateTime toMonth,
        int top,
        bool canViewAllOrders,
        string? userId)
    {
        top = top is 5 or 10 or 15 or 20 ? top : 10;
        var fromDate = fromMonth;
        var toDate = toMonth.AddMonths(1).AddDays(-1);
        var utcStart = ConvertVietnamDateToUtc(fromDate);
        var utcEnd = ConvertVietnamDateToUtc(toDate.AddDays(1));
        var lines = GetConfirmedRevenueLines(utcStart, utcEnd, canViewAllOrders, userId);
        var confirmedTotals = await lines
            .GroupBy(line => line.SalesOrder.ConfirmedAt)
            .Select(group => new
            {
                ConfirmedAt = group.Key,
                Amount = group.Sum(line =>
                    line.SalesOrder.OrderType == SalesOrder.TypeReturn
                        ? -line.LineTotalAfterTax
                        : line.LineTotalAfterTax)
            })
            .ToListAsync();

        var totalsByPeriod = new Dictionary<DateTime, decimal>();
        foreach (var total in confirmedTotals)
        {
            var confirmedAtUtc = DateTime.SpecifyKind(total.ConfirmedAt!.Value, DateTimeKind.Utc);
            var confirmedDate = TimeZoneInfo.ConvertTimeFromUtc(confirmedAtUtc, _vietnamTimeZone).Date;
            var periodStart = GetTrendPeriodStart(confirmedDate, interval);
            totalsByPeriod[periodStart] = totalsByPeriod.GetValueOrDefault(periodStart) + total.Amount;
        }

        var firstPeriod = GetTrendPeriodStart(fromDate, interval);
        var lastPeriod = GetTrendPeriodStart(toDate, interval);
        var periods = new List<RevenueTrendItem>();
        for (var periodStart = firstPeriod; periodStart <= lastPeriod; periodStart = interval switch
             {
                 RevenueTrendViewModel.ByYear => periodStart.AddYears(1),
                 RevenueTrendViewModel.ByMonth => periodStart.AddMonths(1),
                 _ => periodStart.AddDays(7)
             })
        {
            var periodEnd = interval switch
            {
                RevenueTrendViewModel.ByYear => periodStart.AddYears(1).AddDays(-1),
                RevenueTrendViewModel.ByMonth => periodStart.AddMonths(1).AddDays(-1),
                _ => periodStart.AddDays(6)
            };
            var visibleStart = periodStart < fromDate ? fromDate : periodStart;
            var visibleEnd = periodEnd > toDate ? toDate : periodEnd;
            var label = interval switch
            {
                RevenueTrendViewModel.ByYear => periodStart.ToString("yyyy", CultureInfo.InvariantCulture),
                RevenueTrendViewModel.ByMonth => periodStart.ToString("MM/yyyy", CultureInfo.InvariantCulture),
                _ => $"{visibleStart:dd/MM}–{visibleEnd:dd/MM}"
            };

            periods.Add(new RevenueTrendItem
            {
                PeriodStart = periodStart,
                Label = label,
                Detail = $"{visibleStart:dd/MM/yyyy} – {visibleEnd:dd/MM/yyyy}",
                Amount = totalsByPeriod.GetValueOrDefault(periodStart)
            });
        }

        var orderedPeriods = periods
            .OrderByDescending(period => period.Amount)
            .ThenBy(period => period.PeriodStart)
            .ToList();
        var shownPeriods = orderedPeriods.Take(top).ToList();
        var otherPeriods = orderedPeriods.Skip(top).ToList();

        return new RevenueTrendViewModel
        {
            Interval = interval,
            FromMonth = fromMonth,
            ToMonth = toMonth,
            Top = top,
            Items = shownPeriods,
            HasData = confirmedTotals.Count > 0,
            Total = confirmedTotals.Sum(total => total.Amount),
            OtherCount = otherPeriods.Count,
            OtherAmount = otherPeriods.Sum(period => period.Amount)
        };
    }

    private IQueryable<SalesOrderLine> GetConfirmedRevenueLines(
        DateTime utcStart,
        DateTime utcEnd,
        bool canViewAllOrders,
        string? userId)
    {
        var lines = _context.SalesOrderLines
            .AsNoTracking()
            .Where(line =>
                line.SalesOrder.Status == "Confirmed" &&
                line.SalesOrder.ConfirmedAt >= utcStart &&
                line.SalesOrder.ConfirmedAt < utcEnd &&
                (line.SalesOrder.OrderType == SalesOrder.TypeSale ||
                 line.SalesOrder.OrderType == SalesOrder.TypeReturn));

        if (!canViewAllOrders)
        {
            lines = lines.Where(line =>
                (line.SalesOrder.OrderType == SalesOrder.TypeSale &&
                 line.SalesOrder.CreatedByUserId == userId) ||
                (line.SalesOrder.OrderType == SalesOrder.TypeReturn &&
                 line.SalesOrder.OriginalSalesOrder!.CreatedByUserId == userId));
        }

        return lines;
    }

    private static DateTime ParseMonth(string? value, DateTime fallback, out bool invalid)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            invalid = false;
            return fallback;
        }

        var parsedSuccessfully = DateTime.TryParseExact(
            value,
            ["M/yyyy", "MM/yyyy", "yyyy-MM"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed);
        invalid = !parsedSuccessfully;
        return parsedSuccessfully
            ? new DateTime(parsed.Year, parsed.Month, 1)
            : fallback;
    }

    private static DateTime GetTrendPeriodStart(DateTime date, string interval)
    {
        return interval switch
        {
            RevenueTrendViewModel.ByYear => new DateTime(date.Year, 1, 1),
            RevenueTrendViewModel.ByMonth => new DateTime(date.Year, date.Month, 1),
            _ => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7))
        };
    }

    // Doanh thu thuần theo ngành hàng / khách hàng / sách trong khoảng ngày (theo ngày xác nhận / ngày duyệt):
    // dòng của đơn bán đã xác nhận trừ dòng của đơn trả hàng đã duyệt.
    private async Task<RevenueChartViewModel> BuildRevenueChartAsync(
        string? groupBy,
        DateTime fromDate,
        DateTime toDate,
        int top,
        long? categoryId,
        bool canViewAllOrders,
        string? userId)
    {
        groupBy = groupBy is RevenueChartViewModel.ByCustomer or RevenueChartViewModel.ByBook
            ? groupBy
            : RevenueChartViewModel.ByCategory;
        top = top is 5 or 10 or 15 or 20 ? top : 10;
        fromDate = fromDate.Date;
        toDate = toDate.Date;
        if (fromDate > toDate)
        {
            (fromDate, toDate) = (toDate, fromDate);
        }

        var utcStart = ConvertVietnamDateToUtc(fromDate);
        var utcEnd = ConvertVietnamDateToUtc(toDate.AddDays(1));
        var tree = await _categories.GetTreeAsync();
        if (categoryId.HasValue && !tree.ContainsKey(categoryId.Value))
        {
            categoryId = null;
        }

        var lines = GetConfirmedRevenueLines(utcStart, utcEnd, canViewAllOrders, userId);

        if (categoryId.HasValue)
        {
            // Lọc theo ngành hàng gồm cả các ngành hàng con.
            var categoryIds = ProductCategoryService.GetSelfAndDescendantIds(tree, categoryId.Value).ToList();
            lines = lines.Where(line =>
                line.Book.ProductCategoryId.HasValue && categoryIds.Contains(line.Book.ProductCategoryId.Value));
        }

        var signed = lines.Select(line => new
        {
            line.BookId,
            line.Book.SKU,
            line.Book.BookTitle,
            line.Book.ProductCategoryId,
            line.SalesOrder.CustomerId,
            CustomerCode = line.SalesOrder.Customer.CustomerCode,
            CustomerName = line.SalesOrder.Customer.CustomerName,
            Amount = line.SalesOrder.OrderType == SalesOrder.TypeReturn ? -line.LineTotalAfterTax : line.LineTotalAfterTax,
            Quantity = line.SalesOrder.OrderType == SalesOrder.TypeReturn ? -line.Quantity : line.Quantity
        });

        List<RevenueChartItem> items;
        if (groupBy == RevenueChartViewModel.ByBook)
        {
            items = await signed
                .GroupBy(x => new { x.BookId, x.SKU, x.BookTitle })
                .Select(g => new RevenueChartItem
                {
                    Id = g.Key.BookId,
                    Code = g.Key.SKU,
                    Label = g.Key.BookTitle,
                    Amount = g.Sum(x => x.Amount),
                    Quantity = g.Sum(x => x.Quantity)
                })
                .ToListAsync();
        }
        else if (groupBy == RevenueChartViewModel.ByCustomer)
        {
            items = await signed
                .GroupBy(x => new { x.CustomerId, x.CustomerCode, x.CustomerName })
                .Select(g => new RevenueChartItem
                {
                    Id = g.Key.CustomerId,
                    Code = g.Key.CustomerCode,
                    Label = g.Key.CustomerName,
                    Amount = g.Sum(x => x.Amount),
                    Quantity = g.Sum(x => x.Quantity)
                })
                .ToListAsync();
        }
        else
        {
            items = (await signed
                    .GroupBy(x => x.ProductCategoryId)
                    .Select(g => new { CategoryId = g.Key, Amount = g.Sum(x => x.Amount), Quantity = g.Sum(x => x.Quantity) })
                    .ToListAsync())
                .Select(g => new RevenueChartItem
                {
                    Id = g.CategoryId,
                    Code = g.CategoryId is long cid && tree.TryGetValue(cid, out var node) ? node.Code : null,
                    Label = g.CategoryId is long id && tree.TryGetValue(id, out var n) ? n.FullPath : "Chưa phân ngành hàng",
                    Amount = g.Amount,
                    Quantity = g.Quantity
                })
                .ToList();
        }

        items = items
            .Where(i => i.Amount != 0 || i.Quantity != 0)
            .OrderByDescending(i => i.Amount)
            .ThenBy(i => i.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var shown = items.Take(top).ToList();
        var others = items.Skip(top).ToList();

        return new RevenueChartViewModel
        {
            GroupBy = groupBy,
            FromDate = fromDate,
            ToDate = toDate,
            Top = top,
            CategoryId = categoryId,
            CategoryPath = categoryId.HasValue ? tree[categoryId.Value].FullPath : null,
            CategoryOptions = ProductCategoryService.ToSelectList(tree),
            Items = shown,
            Total = items.Sum(i => i.Amount),
            OtherCount = others.Count,
            OtherAmount = others.Sum(i => i.Amount)
        };
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    private DateTime ConvertVietnamDateToUtc(DateTime vietnamDate)
    {
        return TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(vietnamDate, DateTimeKind.Unspecified),
            _vietnamTimeZone);
    }

    private static TimeZoneInfo GetVietnamTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById(
                "SE Asia Standard Time");
        }
    }
}
