using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using BookSalesCore.Services.Reports;
using BookSalesCore.ViewModels.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace BookSalesCore.Controllers;

[Authorize(Roles = "Administrator,SalesManager,SalesStaff")]
public class ReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IReportsPdfService _reportsPdfService;
    private readonly TimeZoneInfo _vietnamTimeZone;

    public ReportsController(
        ApplicationDbContext context,
        IReportsPdfService reportsPdfService)
    {
        _context = context;
        _reportsPdfService = reportsPdfService;

        try
        {
            _vietnamTimeZone =
                TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        }
        catch (TimeZoneNotFoundException)
        {
            _vietnamTimeZone =
                TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
        }
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        DateTime? fromDate,
        DateTime? toDate)
    {
        var today = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.UtcNow,
            _vietnamTimeZone).Date;

        var monthStart = new DateTime(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var startDate = fromDate?.Date ?? monthStart;
        var endDate = toDate?.Date ?? monthEnd;

        if (!ModelState.IsValid)
        {
            ModelState.Remove(nameof(fromDate));
            ModelState.Remove(nameof(toDate));
            ModelState.AddModelError(
                string.Empty,
                "Ngày lọc không hợp lệ. Vui lòng chọn lại ngày.");

            return View(new ReportsIndexViewModel
            {
                FromDate = startDate,
                ToDate = endDate
            });
        }

        if (startDate > endDate)
        {
            ModelState.AddModelError(
                string.Empty,
                "Ngày bắt đầu không được lớn hơn ngày kết thúc.");

            return View(new ReportsIndexViewModel
            {
                FromDate = startDate,
                ToDate = endDate
            });
        }

        // Khoảng ngày được chọn là ngày Việt Nam, chuyển sang UTC
        // để truy vấn các trường thời gian được lưu theo UTC.
        var utcStart = ConvertVietnamDateToUtc(startDate);
        var utcEndExclusive = ConvertVietnamDateToUtc(endDate.AddDays(1));

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var canViewAllOrders =
            User.IsInRole("Administrator") || User.IsInRole("SalesManager");

        if (!canViewAllOrders && string.IsNullOrWhiteSpace(userId))
        {
            return Forbid();
        }

        IQueryable<SalesOrder> scopedOrders =
            _context.SalesOrders.AsNoTracking();

        // Đơn trả hàng đã duyệt làm giảm doanh thu. Nhân viên: tính các đơn trả của đơn bán do mình tạo.
        var scopedReturns = _context.SalesOrders
            .AsNoTracking()
            .Where(order => order.OrderType == SalesOrder.TypeReturn);
        scopedOrders = scopedOrders.Where(order => order.OrderType == SalesOrder.TypeSale);

        if (!canViewAllOrders)
        {
            scopedOrders = scopedOrders.Where(
                order => order.CreatedByUserId == userId);
            scopedReturns = scopedReturns.Where(
                order => order.OriginalSalesOrder!.CreatedByUserId == userId);
        }

        var confirmedReturnsQuery = scopedReturns.Where(order =>
            order.Status == "Confirmed" &&
            order.ConfirmedAt.HasValue &&
            order.ConfirmedAt.Value >= utcStart &&
            order.ConfirmedAt.Value < utcEndExclusive);

        // Đếm chứng từ theo OrderDate và trạng thái hiện tại.
        var periodOrders = scopedOrders.Where(order =>
            order.OrderDate >= utcStart &&
            order.OrderDate < utcEndExclusive);

        var totalOrderCount = await periodOrders.CountAsync();

        var draftCount = await periodOrders.CountAsync(
            order => order.Status == "Draft");

        var sentCount = await periodOrders.CountAsync(
            order => order.Status == "Sent");

        var cancelledCount = await periodOrders.CountAsync(
            order => order.Status == "Cancelled");

        // Chỉ các đơn hiện vẫn Confirmed mới được tính doanh số.
        // Dùng ConfirmedAt để lọc, không dùng OrderDate.
        var confirmedOrdersQuery = scopedOrders.Where(order =>
            order.Status == "Confirmed" &&
            order.ConfirmedAt.HasValue &&
            order.ConfirmedAt.Value >= utcStart &&
            order.ConfirmedAt.Value < utcEndExclusive);

        var confirmedOrderCount = await periodOrders.CountAsync(
            order => order.Status == "Confirmed");

        var salesConfirmedOrderCount =
            await confirmedOrdersQuery.CountAsync();

        var grossSales = await confirmedOrdersQuery
            .Select(order => (decimal?)order.TotalAfterTax)
            .SumAsync() ?? 0m;

        var returnAmount = await confirmedReturnsQuery
            .Select(order => (decimal?)order.TotalAfterTax)
            .SumAsync() ?? 0m;

        var returnCount = await confirmedReturnsQuery.CountAsync();

        // Doanh thu thuần = doanh số đơn bán - giá trị hàng trả đã duyệt (theo ngày duyệt).
        var totalSales = grossSales - returnAmount;

        // Lấy dữ liệu cần thiết trước, sau đó đổi múi giờ và nhóm theo
        // ngày Việt Nam trong bộ nhớ. Tránh nhóm theo ngày UTC.
        // Đơn trả được ghi âm vào ngày duyệt.
        var confirmedOrderDates = (await confirmedOrdersQuery
                .Select(order => new { order.ConfirmedAt, TotalAmount = order.TotalAfterTax, IsReturn = false })
                .ToListAsync())
            .Concat(await confirmedReturnsQuery
                .Select(order => new { order.ConfirmedAt, TotalAmount = -order.TotalAfterTax, IsReturn = true })
                .ToListAsync())
            .ToList();

        var dailySales = confirmedOrderDates
            .Where(order => order.ConfirmedAt.HasValue)
            .Select(order => new
            {
                LocalDate = TimeZoneInfo.ConvertTimeFromUtc(
                    DateTime.SpecifyKind(
                        order.ConfirmedAt!.Value,
                        DateTimeKind.Utc),
                    _vietnamTimeZone).Date,
                order.TotalAmount,
                order.IsReturn
            })
            .GroupBy(order => order.LocalDate)
            .Select(group => new DailySalesReportItem
            {
                Date = group.Key,
                TotalSales = group.Sum(item => item.TotalAmount),
                OrderCount = group.Count(item => !item.IsReturn)
            })
            .OrderBy(item => item.Date)
            .ToList();

        // Sách bán chạy được tính từ các dòng của đơn đang Confirmed
        // trong khoảng ngày xác nhận đã chọn.
        // Tính theo số lượng thuần: dòng của đơn trả đã duyệt được trừ đi.
        var topBooks = await (
            from line in _context.SalesOrderLines.AsNoTracking()
            join order in confirmedOrdersQuery.Concat(confirmedReturnsQuery)
                on line.SalesOrderId equals order.SalesOrderId
            let sign = order.OrderType == SalesOrder.TypeReturn ? -1 : 1
            group new { Quantity = sign * line.Quantity, LineTotal = sign * line.LineTotalAfterTax } by new
            {
                line.SKUSnapshot,
                line.BookTitleSnapshot
            }
            into bookGroup
            orderby bookGroup.Sum(line => line.Quantity) descending
            select new TopBookReportItem
            {
                SKU = bookGroup.Key.SKUSnapshot,
                BookTitle = bookGroup.Key.BookTitleSnapshot,
                TotalQuantity = bookGroup.Sum(line => line.Quantity),
                TotalSales = bookGroup.Sum(line => line.LineTotal)
            })
            .Take(10)
            .ToListAsync();

        var viewModel = new ReportsIndexViewModel
        {
            FromDate = startDate,
            ToDate = endDate,
            TotalSales = totalSales,
            GrossSales = grossSales,
            ReturnAmount = returnAmount,
            ReturnCount = returnCount,
            ConfirmedOrderCount = confirmedOrderCount,
            SalesConfirmedOrderCount = salesConfirmedOrderCount,
            DraftCount = draftCount,
            SentCount = sentCount,
            CancelledCount = cancelledCount,
            TotalOrderCount = totalOrderCount,
            DailySales = dailySales,
            TopBooks = topBooks
        };

        return View(viewModel);
    }

    [HttpGet]
    public async Task<IActionResult> ExportPdf(
        DateTime? fromDate,
        DateTime? toDate)
    {
        var result = await Index(fromDate, toDate);

        if (result is not ViewResult { Model: ReportsIndexViewModel model })
        {
            return result;
        }

        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var pdf = _reportsPdfService.GenerateBusinessReportPdf(model);
        var fileName = $"business-report-{DateTime.UtcNow:yyyyMMdd-HHmmss}.pdf";

        return File(pdf, "application/pdf", fileName);
    }

    private DateTime ConvertVietnamDateToUtc(DateTime vietnamDate)
    {
        var localDate = DateTime.SpecifyKind(
            vietnamDate,
            DateTimeKind.Unspecified);

        return TimeZoneInfo.ConvertTimeToUtc(
            localDate,
            _vietnamTimeZone);
    }
}