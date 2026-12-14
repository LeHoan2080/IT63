using System.Security.Claims;
using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using BookSalesCore.Services;
using BookSalesCore.Services.Inventory;
using BookSalesCore.ViewModels.Shared;
using BookSalesCore.ViewModels.StockIssues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Controllers;

// Màn hình Kho: xuất kho bán hàng.
// Phiếu xuất được sinh tự động khi đơn bán được xác nhận. Nếu cấu hình tự động hoàn thành
// đang tắt (hoặc không đủ tồn), quản lý bán hàng hoàn thành phiếu tại đây.
[Authorize(Roles = "Administrator,SalesManager,SalesStaff")]
public class StockIssuesController : Controller
{
    public const string CompleteRoles = "Administrator,SalesManager";

    // Mở lại phiếu đã hoàn thành (xuất sai) để điều chỉnh: quản lý bán hàng (và quản trị viên).
    public const string ReopenRoles = "Administrator,SalesManager";

    private readonly ApplicationDbContext _context;
    private readonly StockIssueService _stockIssues;
    private readonly AppSettingsService _settings;
    private readonly ILogger<StockIssuesController> _logger;

    public StockIssuesController(
        ApplicationDbContext context,
        StockIssueService stockIssues,
        AppSettingsService settings,
        ILogger<StockIssuesController> logger)
    {
        _context = context;
        _stockIssues = stockIssues;
        _settings = settings;
        _logger = logger;
    }

    public async Task<IActionResult> Index(
        string? searchTerm,
        DateTime? fromDate,
        DateTime? toDate,
        string? status,
        int page = 1,
        int pageSize = 10)
    {
        page = Math.Max(1, page);
        if (!new[] { 10, 20, 50, 100 }.Contains(pageSize))
        {
            pageSize = 10;
        }

        if (status is not (StockIssue.StatusDraft or StockIssue.StatusPending or StockIssue.StatusCompleted or StockIssue.StatusCancelled))
        {
            status = null;
        }

        var invalidDateInput =
            (ModelState.TryGetValue(nameof(fromDate), out var fromDateState) &&
             fromDateState.Errors.Count > 0) ||
            (ModelState.TryGetValue(nameof(toDate), out var toDateState) &&
             toDateState.Errors.Count > 0);
        if (invalidDateInput)
        {
            ModelState.Remove(nameof(fromDate));
            ModelState.Remove(nameof(toDate));
            ModelState.AddModelError(
                string.Empty,
                "Ngày lọc không hợp lệ. Vui lòng chọn lại ngày.");
        }

        if (fromDate.HasValue && toDate.HasValue &&
            fromDate.Value.Date > toDate.Value.Date)
        {
            ModelState.AddModelError(
                string.Empty,
                "Ngày bắt đầu không được lớn hơn ngày kết thúc.");
        }

        var query = _context.StockIssues.AsNoTracking();

        // Tìm theo số phiếu, số đơn bán, khách hàng hoặc mã/tên sản phẩm.
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(i =>
                i.IssueNumber.Contains(term) ||
                i.OrderNumberSnapshot.Contains(term) ||
                i.CustomerNameSnapshot.Contains(term) ||
                i.Lines.Any(l => l.SKUSnapshot.Contains(term) || l.BookTitleSnapshot.Contains(term)));
        }

        if (fromDate.HasValue)
        {
            var from = fromDate.Value.Date;
            query = query.Where(i => i.IssueDate >= from);
        }

        if (toDate.HasValue)
        {
            var to = toDate.Value.Date;
            query = query.Where(i => i.IssueDate <= to);
        }

        if (status is not null)
        {
            query = query.Where(i => i.Status == status);
        }

        var totalItems = await query.CountAsync();
        var totalPages = totalItems == 0 ? 0 : (int)Math.Ceiling((double)totalItems / pageSize);
        page = totalPages == 0 ? 1 : Math.Min(page, totalPages);

        var issues = await query
            .OrderByDescending(i => i.IssueDate)
            .ThenByDescending(i => i.StockIssueId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(i => new StockIssueListItemViewModel
            {
                StockIssueId = i.StockIssueId,
                IssueNumber = i.IssueNumber,
                IssueDate = i.IssueDate,
                OrderNumber = i.OrderNumberSnapshot,
                CustomerName = i.CustomerNameSnapshot,
                Status = i.Status,
                LineCount = i.Lines.Count,
                TotalQuantity = i.Lines.Sum(l => (int?)l.Quantity) ?? 0
            })
            .ToListAsync();

        ViewData["Pagination"] = new PaginationViewModel
        {
            Action = nameof(Index),
            Controller = "StockIssues",
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            RouteValues = new Dictionary<string, string?>
            {
                ["searchTerm"] = searchTerm,
                ["fromDate"] = fromDate?.ToString("yyyy-MM-dd"),
                ["toDate"] = toDate?.ToString("yyyy-MM-dd"),
                ["status"] = status
            }
        };

        return View(new StockIssueListViewModel
        {
            SearchTerm = searchTerm,
            FromDate = fromDate,
            ToDate = toDate,
            Status = status,
            TotalItems = totalItems,
            AutoCompleteEnabled = await _settings.GetAutoCompleteSalesIssueAsync(),
            Issues = issues
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(long id)
    {
        var issue = await _context.StockIssues
            .AsNoTracking()
            .Where(i => i.StockIssueId == id)
            .Select(i => new StockIssueDetailsViewModel
            {
                StockIssueId = i.StockIssueId,
                IssueNumber = i.IssueNumber,
                IssueDate = i.IssueDate,
                SalesOrderId = i.SalesOrderId,
                OrderNumber = i.OrderNumberSnapshot,
                CustomerId = i.SalesOrder.CustomerId,
                CustomerName = i.CustomerNameSnapshot,
                Note = i.Note,
                Status = i.Status,
                CreatedBy = _context.AppUsers.Where(u => u.Id == i.CreatedByUserId).Select(u => u.UserName).FirstOrDefault(),
                CreatedAt = i.CreatedAt,
                CompletedBy = _context.AppUsers.Where(u => u.Id == i.CompletedByUserId).Select(u => u.UserName).FirstOrDefault(),
                CompletedAt = i.CompletedAt,
                CancelledBy = _context.AppUsers.Where(u => u.Id == i.CancelledByUserId).Select(u => u.UserName).FirstOrDefault(),
                CancelledAt = i.CancelledAt,
                CancellationReason = i.CancellationReason,
                Lines = i.Lines
                    .OrderBy(l => l.StockIssueLineId)
                    .Select(l => new StockIssueLineViewModel
                    {
                        BookId = l.BookId,
                        SKU = l.SKUSnapshot,
                        BookTitle = l.BookTitleSnapshot,
                        Quantity = l.Quantity,
                        Unit = l.Unit
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync();

        if (issue is null)
        {
            return NotFound();
        }

        issue.CreatedAt = VietnamTime.FromUtc(issue.CreatedAt);
        if (issue.CompletedAt.HasValue)
        {
            issue.CompletedAt = VietnamTime.FromUtc(issue.CompletedAt.Value);
        }
        if (issue.CancelledAt.HasValue)
        {
            issue.CancelledAt = VietnamTime.FromUtc(issue.CancelledAt.Value);
        }

        issue.CanComplete = StockIssueService.CanComplete(issue.Status) && IsManager();
        issue.CanEdit = issue.CanComplete;
        issue.CanReopen = issue.Status == StockIssue.StatusCompleted && IsManager();
        if (issue.Status == StockIssue.StatusDraft)
        {
            issue.LastReopen = await _context.GetLastReopenAsync("StockIssue", issue.IssueNumber);
        }

        // Phiếu chờ hoàn thành hoặc Nháp: hiển thị tồn hiện tại để biết có đủ hàng không.
        if (StockIssueService.CanComplete(issue.Status))
        {
            var bookIds = issue.Lines.Select(l => l.BookId).Distinct().ToList();
            var balances = await _context.InventoryBalances
                .AsNoTracking()
                .Where(b => bookIds.Contains(b.BookId))
                .Select(b => new { b.BookId, b.Unit, b.QuantityOnHand })
                .ToListAsync();

            foreach (var line in issue.Lines)
            {
                line.Available = balances
                    .Where(b => b.BookId == line.BookId &&
                                string.Equals(b.Unit, line.Unit, StringComparison.OrdinalIgnoreCase))
                    .Sum(b => b.QuantityOnHand);
            }
        }

        return View(issue);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = CompleteRoles)]
    public async Task<IActionResult> Complete(long id)
    {
        var issue = await _context.StockIssues
            .AsNoTracking()
            .Where(i => i.StockIssueId == id)
            .Select(i => new { i.IssueNumber, i.Status })
            .FirstOrDefaultAsync();

        if (issue is null)
        {
            return NotFound();
        }

        if (!StockIssueService.CanComplete(issue.Status))
        {
            TempData["ErrorMessage"] = $"Phiếu {issue.IssueNumber} không còn ở trạng thái chờ hoàn thành.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var now = DateTime.UtcNow;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            var outcome = await _stockIssues.CompleteAsync(id, userId, now, automatic: false);

            if (outcome.Result != CompleteStockIssueResult.Completed)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = outcome.Result == CompleteStockIssueResult.InsufficientStock
                    ? $"Không đủ tồn kho để hoàn thành phiếu {issue.IssueNumber}: {string.Join("; ", outcome.ShortageMessages)}."
                    : $"Phiếu {issue.IssueNumber} không còn ở trạng thái chờ hoàn thành.";
                return RedirectToAction(nameof(Details), new { id });
            }

            await transaction.CommitAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to complete stock issue {IssueNumber} by user {UserId}.",
                issue.IssueNumber,
                userId);
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Không thể hoàn thành phiếu xuất kho. Vui lòng thử lại.";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] = $"Đã hoàn thành phiếu xuất kho {issue.IssueNumber} và trừ tồn kho.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Mở lại phiếu đã hoàn thành (xuất sai): chuyển về Nháp và cộng trả số lượng vào tồn kho.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = ReopenRoles)]
    public async Task<IActionResult> Reopen(long id, string? reason)
    {
        var issue = await _context.StockIssues
            .AsNoTracking()
            .Where(i => i.StockIssueId == id)
            .Select(i => new { i.IssueNumber, i.Status })
            .FirstOrDefaultAsync();

        if (issue is null)
        {
            return NotFound();
        }

        reason = reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 500)
        {
            TempData["ErrorMessage"] = "Vui lòng nhập lý do mở lại phiếu (tối đa 500 ký tự).";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (issue.Status != StockIssue.StatusCompleted)
        {
            TempData["ErrorMessage"] = $"Chỉ mở lại được phiếu đã hoàn thành. Phiếu {issue.IssueNumber} đang ở trạng thái {DocumentStatus.IssueLabel(issue.Status)}.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            if (!await _stockIssues.ReopenAsync(id, userId, DateTime.UtcNow, reason))
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = $"Phiếu {issue.IssueNumber} vừa được người khác mở lại.";
                return RedirectToAction(nameof(Details), new { id });
            }

            await transaction.CommitAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to reopen stock issue {IssueNumber} by user {UserId}.",
                issue.IssueNumber,
                userId);
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Không thể mở lại phiếu xuất kho. Vui lòng thử lại.";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] =
            $"Đã mở lại phiếu {issue.IssueNumber} về trạng thái Nháp và cộng trả số lượng vào tồn kho. Hãy điều chỉnh rồi hoàn thành lại.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Điều chỉnh phiếu Nháp hoặc Chờ hoàn thành (chưa trừ tồn kho): ngày xuất, ghi chú và các dòng.
    [HttpGet]
    [Authorize(Roles = CompleteRoles)]
    public async Task<IActionResult> Edit(long id)
    {
        var issue = await _context.StockIssues
            .AsNoTracking()
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.StockIssueId == id);

        if (issue is null)
        {
            return NotFound();
        }

        if (!StockIssueService.CanComplete(issue.Status))
        {
            return EditDenied(id, issue.IssueNumber, issue.Status);
        }

        var model = new StockIssueEditViewModel
        {
            StockIssueId = issue.StockIssueId,
            IssueNumber = issue.IssueNumber,
            Status = issue.Status,
            SalesOrderId = issue.SalesOrderId,
            OrderNumber = issue.OrderNumberSnapshot,
            CustomerName = issue.CustomerNameSnapshot,
            IssueDate = issue.IssueDate,
            Note = issue.Note,
            Lines = issue.Lines
                .OrderBy(l => l.StockIssueLineId)
                .Select(l => new StockIssueLineInputViewModel { BookId = l.BookId, Quantity = l.Quantity, Unit = l.Unit })
                .ToList()
        };

        await PopulateBooksAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = CompleteRoles)]
    public async Task<IActionResult> Edit(long id, StockIssueEditViewModel model)
    {
        var issue = await _context.StockIssues
            .AsNoTracking()
            .Where(i => i.StockIssueId == id)
            .Select(i => new { i.IssueNumber, i.Status, i.SalesOrderId, i.OrderNumberSnapshot, i.CustomerNameSnapshot })
            .FirstOrDefaultAsync();

        if (issue is null)
        {
            return NotFound();
        }

        if (!StockIssueService.CanComplete(issue.Status))
        {
            return EditDenied(id, issue.IssueNumber, issue.Status);
        }

        model.StockIssueId = id;
        model.IssueNumber = issue.IssueNumber;
        model.Status = issue.Status;
        model.SalesOrderId = issue.SalesOrderId;
        model.OrderNumber = issue.OrderNumberSnapshot;
        model.CustomerName = issue.CustomerNameSnapshot;

        model.Lines = model.Lines.Where(l => l.BookId.HasValue).ToList();
        if (model.Lines.Count == 0)
        {
            ModelState.AddModelError(nameof(model.Lines), "Phiếu xuất kho cần ít nhất một sản phẩm.");
        }
        if (model.Lines.Any(l => string.IsNullOrWhiteSpace(l.Unit)))
        {
            ModelState.AddModelError(nameof(model.Lines), "Vui lòng nhập đơn vị tính cho tất cả sản phẩm.");
        }

        var bookIds = model.Lines.Select(l => l.BookId!.Value).Distinct().ToList();
        var books = await _context.Books
            .AsNoTracking()
            .Where(b => bookIds.Contains(b.BookId))
            .ToDictionaryAsync(b => b.BookId);
        if (books.Count != bookIds.Count)
        {
            ModelState.AddModelError(nameof(model.Lines), "Có sản phẩm không tồn tại trong danh mục.");
        }

        if (!ModelState.IsValid)
        {
            if (model.Lines.Count == 0)
            {
                model.Lines.Add(new StockIssueLineInputViewModel());
            }
            await PopulateBooksAsync(model);
            return View(model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var issueDate = model.IssueDate!.Value.Date;
        var note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim();

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            // Chỉ lưu nếu phiếu vẫn ở trạng thái lúc mở form (chưa bị hoàn thành/hủy trong lúc sửa).
            var updated = await _context.StockIssues
                .Where(i => i.StockIssueId == id && i.Status == issue.Status)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(i => i.IssueDate, issueDate)
                    .SetProperty(i => i.Note, note));

            if (updated != 1)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] =
                    $"Phiếu {issue.IssueNumber} vừa được hoàn thành, hủy hoặc thay đổi trạng thái. Vui lòng kiểm tra lại.";
                return RedirectToAction(nameof(Details), new { id });
            }

            await _context.StockIssueLines
                .Where(l => l.StockIssueId == id)
                .ExecuteDeleteAsync();

            _context.StockIssueLines.AddRange(model.Lines.Select(l =>
            {
                var book = books[l.BookId!.Value];
                return new StockIssueLine
                {
                    StockIssueId = id,
                    BookId = book.BookId,
                    SKUSnapshot = book.SKU,
                    BookTitleSnapshot = book.BookTitle,
                    Quantity = l.Quantity,
                    Unit = l.Unit!.Trim()
                };
            }));

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "Updated",
                EntityName = "StockIssue",
                EntityId = issue.IssueNumber,
                OldValue = issue.Status,
                NewValue = issue.Status,
                Reason = "Điều chỉnh phiếu xuất kho",
                CreatedAt = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to update stock issue {IssueNumber} by user {UserId}.",
                issue.IssueNumber,
                userId);
            await transaction.RollbackAsync();
            _context.ChangeTracker.Clear();
            ModelState.AddModelError(string.Empty, "Không thể lưu điều chỉnh phiếu xuất kho. Vui lòng thử lại.");
            await PopulateBooksAsync(model);
            return View(model);
        }

        TempData["SuccessMessage"] =
            $"Đã lưu điều chỉnh phiếu {issue.IssueNumber}. Hoàn thành phiếu để trừ tồn kho.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private bool IsManager() => User.IsInRole("Administrator") || User.IsInRole("SalesManager");

    private IActionResult EditDenied(long id, string issueNumber, string status)
    {
        TempData["ErrorMessage"] = status == StockIssue.StatusCompleted
            ? $"Phiếu {issueNumber} đã hoàn thành. Bấm \"Mở lại\" để chuyển về Nháp trước khi điều chỉnh."
            : $"Phiếu {issueNumber} đang ở trạng thái {DocumentStatus.IssueLabel(status)}, không thể điều chỉnh.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Sách đang kinh doanh + sách đã có trên phiếu.
    private async Task PopulateBooksAsync(StockIssueEditViewModel model)
    {
        var lineBookIds = model.Lines.Where(l => l.BookId.HasValue).Select(l => l.BookId!.Value).ToList();
        var books = await _context.Books
            .AsNoTracking()
            .Where(b => b.IsActive || lineBookIds.Contains(b.BookId))
            .OrderBy(b => b.BookTitle)
            .Select(b => new { b.BookId, b.SKU, b.BookTitle })
            .ToListAsync();

        model.Books = books
            .Select(b => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem($"{b.SKU} · {b.BookTitle}", b.BookId.ToString()))
            .ToList();
        model.BookSkus = books.ToDictionary(b => b.BookId, b => b.SKU);
    }
}
