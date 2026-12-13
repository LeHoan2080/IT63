using System.Diagnostics;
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
        long? categoryId = null)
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
        var startDate = today.AddDays(-29);
        var utcStart = ConvertVietnamDateToUtc(startDate);
        var utcEndExclusive = ConvertVietnamDateToUtc(today.AddDays(1));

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
            groupBy, chartFrom ?? startDate, chartTo ?? today, top, categoryId, canViewAllOrders, userId);

        return View(new DashboardViewModel
        {
            FromDate = startDate,
            ToDate = today,
            TotalSales = totalSales,
            PendingQuotationCount = pendingQuotationCount,
            ConfirmedOrderCount = confirmedOrderCount,
            TopBooks = topBooks,
            RevenueChart = revenueChart
        });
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
        top = top is 5 or 10 or 15 ? top : 10;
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

        var lines = _context.SalesOrderLines
            .AsNoTracking()
            .Where(line =>
                line.SalesOrder.Status == "Confirmed" &&
                line.SalesOrder.ConfirmedAt >= utcStart &&
                line.SalesOrder.ConfirmedAt < utcEnd &&
                (line.SalesOrder.OrderType == SalesOrder.TypeSale || line.SalesOrder.OrderType == SalesOrder.TypeReturn));

        if (!canViewAllOrders)
        {
            // Nhân viên: đơn bán do mình tạo và đơn trả của các đơn bán đó.
            lines = lines.Where(line =>
                (line.SalesOrder.OrderType == SalesOrder.TypeSale && line.SalesOrder.CreatedByUserId == userId) ||
                (line.SalesOrder.OrderType == SalesOrder.TypeReturn && line.SalesOrder.OriginalSalesOrder!.CreatedByUserId == userId));
        }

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
