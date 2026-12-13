using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using BookSalesCore.ViewModels.Inventory;
using BookSalesCore.ViewModels.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Controllers;

// Màn hình Tồn kho: xem số lượng tồn hiện tại theo sản phẩm và đơn vị tính.
// Tồn kho chỉ tăng khi quản lý xác nhận phiếu nhập kho.
[Authorize(Roles = "Administrator,SalesManager,SalesStaff")]
public class InventoryController : Controller
{
    private readonly ApplicationDbContext _context;

    public InventoryController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index(string? searchTerm, int page = 1, int pageSize = 20)
    {
        page = Math.Max(1, page);
        if (!new[] { 10, 20, 50, 100 }.Contains(pageSize))
        {
            pageSize = 20;
        }

        var query = _context.InventoryBalances.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(x =>
                x.Book.SKU.Contains(term) ||
                x.Book.BookTitle.Contains(term) ||
                (x.Book.ISBN != null && x.Book.ISBN.Contains(term)));
        }

        var totalItems = await query.CountAsync();
        var totalProducts = await query.Select(x => x.BookId).Distinct().CountAsync();
        var totalPages = totalItems == 0 ? 0 : (int)Math.Ceiling((double)totalItems / pageSize);
        if (totalPages > 0 && page > totalPages)
        {
            page = totalPages;
        }

        var items = await query
            .OrderBy(x => x.Book.BookTitle)
            .ThenBy(x => x.Unit)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new InventoryListItemViewModel
            {
                BookId = x.BookId,
                SKU = x.Book.SKU,
                BookTitle = x.Book.BookTitle,
                IsActive = x.Book.IsActive,
                QuantityOnHand = x.QuantityOnHand,
                Unit = x.Unit,
                UpdatedAt = x.UpdatedAt
            })
            .ToListAsync();

        var timeZone = GetVietnamTimeZone();
        foreach (var item in items)
        {
            item.UpdatedAt = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(item.UpdatedAt, DateTimeKind.Utc), timeZone);
        }

        var pendingReceiptCount = await _context.StockReceipts
            .CountAsync(r => r.Status == StockReceipt.StatusPending);

        ViewData["Pagination"] = new PaginationViewModel
        {
            Action = nameof(Index),
            Controller = "Inventory",
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            RouteValues = new Dictionary<string, string?>
            {
                ["searchTerm"] = searchTerm
            }
        };

        return View(new InventoryListViewModel
        {
            SearchTerm = searchTerm,
            TotalItems = totalItems,
            TotalProducts = totalProducts,
            PendingReceiptCount = pendingReceiptCount,
            Items = items
        });
    }

    private static TimeZoneInfo GetVietnamTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
        }
    }
}
