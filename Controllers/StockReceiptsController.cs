using System.Security.Claims;
using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using BookSalesCore.Services;
using BookSalesCore.Services.Inventory;
using BookSalesCore.ViewModels.StockReceipts;
using BookSalesCore.ViewModels.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Controllers;

// Màn hình Kho: quản lý phiếu nhập kho.
// Nhân viên, quản lý và quản trị viên đều tạo được phiếu; chỉ quản lý (và quản trị viên)
// được xác nhận phiếu. Khi xác nhận, số lượng trên phiếu được cộng vào tồn kho.
[Authorize(Roles = "Administrator,SalesManager,SalesStaff")]
public class StockReceiptsController : Controller
{
    public const string ConfirmRoles = "Administrator,SalesManager";

    // Mở lại phiếu đã xác nhận (nhập sai) để điều chỉnh: quản lý bán hàng (và quản trị viên).
    public const string ReopenRoles = "Administrator,SalesManager";

    private readonly ApplicationDbContext _context;
    private readonly InventoryService _inventory;
    private readonly ILogger<StockReceiptsController> _logger;

    public StockReceiptsController(
        ApplicationDbContext context,
        InventoryService inventory,
        ILogger<StockReceiptsController> logger)
    {
        _context = context;
        _inventory = inventory;
        _logger = logger;
    }

    public async Task<IActionResult> Index(
        string? searchTerm,
        DateTime? fromDate,
        DateTime? toDate,
        string? status,
        string? receiptType,
        int page = 1,
        int pageSize = 10)
    {
        page = Math.Max(1, page);
        if (receiptType is not (StockReceipt.TypePurchase or StockReceipt.TypeSalesReturn))
        {
            receiptType = null;
        }

        if (!new[] { 10, 20, 50, 100 }.Contains(pageSize))
        {
            pageSize = 10;
        }

        if (status is not (StockReceipt.StatusDraft or StockReceipt.StatusPending or StockReceipt.StatusConfirmed))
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

        var query = _context.StockReceipts.AsNoTracking();

        // Tìm theo số phiếu, đơn vị nhập kho hoặc mã/tên sản phẩm trong phiếu.
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(r =>
                r.ReceiptNumber.Contains(term) ||
                r.SupplierName.Contains(term) ||
                r.Lines.Any(l => l.SKUSnapshot.Contains(term) || l.BookTitleSnapshot.Contains(term)));
        }

        if (fromDate.HasValue)
        {
            var from = fromDate.Value.Date;
            query = query.Where(r => r.ReceiptDate >= from);
        }

        if (toDate.HasValue)
        {
            var to = toDate.Value.Date;
            query = query.Where(r => r.ReceiptDate <= to);
        }

        if (status is not null)
        {
            query = query.Where(r => r.Status == status);
        }

        if (receiptType is not null)
        {
            query = query.Where(r => r.ReceiptType == receiptType);
        }

        var totalItems = await query.CountAsync();
        var totalPages = totalItems == 0 ? 0 : (int)Math.Ceiling((double)totalItems / pageSize);
        page = totalPages == 0 ? 1 : Math.Min(page, totalPages);

        var receipts = await query
            .OrderByDescending(r => r.ReceiptDate)
            .ThenByDescending(r => r.StockReceiptId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new StockReceiptListItemViewModel
            {
                StockReceiptId = r.StockReceiptId,
                ReceiptNumber = r.ReceiptNumber,
                ReceiptDate = r.ReceiptDate,
                SupplierName = r.SupplierName,
                Status = r.Status,
                LineCount = r.Lines.Count,
                ReceiptType = r.ReceiptType,
                TotalQuantity = r.Lines.Sum(l => (int?)l.Quantity) ?? 0
            })
            .ToListAsync();

        ViewData["Pagination"] = new PaginationViewModel
        {
            Action = nameof(Index),
            Controller = "StockReceipts",
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            RouteValues = new Dictionary<string, string?>
            {
                ["searchTerm"] = searchTerm,
                ["fromDate"] = fromDate?.ToString("yyyy-MM-dd"),
                ["toDate"] = toDate?.ToString("yyyy-MM-dd"),
                ["status"] = status,
                ["receiptType"] = receiptType
            }
        };

        return View(new StockReceiptListViewModel
        {
            SearchTerm = searchTerm,
            FromDate = fromDate,
            ToDate = toDate,
            Status = status,
            ReceiptType = receiptType,
            TotalItems = totalItems,
            Receipts = receipts
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(long id)
    {
        var receipt = await _context.StockReceipts
            .AsNoTracking()
            .Where(r => r.StockReceiptId == id)
            .Select(r => new StockReceiptDetailsViewModel
            {
                StockReceiptId = r.StockReceiptId,
                ReceiptNumber = r.ReceiptNumber,
                ReceiptDate = r.ReceiptDate,
                SupplierId = r.SupplierId,
                SupplierCode = r.Supplier != null ? r.Supplier.CustomerCode : null,
                SupplierName = r.SupplierName,
                SupplierPhone = r.Supplier != null ? r.Supplier.Phone : null,
                SupplierAddress = r.Supplier != null ? r.Supplier.Address : null,
                Note = r.Note,
                Status = r.Status,
                ReceiptType = r.ReceiptType,
                SalesReturnId = r.SalesOrderId,
                SalesReturnNumber = r.SalesOrder != null ? r.SalesOrder.OrderNumber : null,
                OriginalSalesOrderId = r.SalesOrder != null ? r.SalesOrder.OriginalSalesOrderId : null,
                OriginalOrderNumber = r.SalesOrder != null && r.SalesOrder.OriginalSalesOrder != null ? r.SalesOrder.OriginalSalesOrder.OrderNumber : null,
                CreatedBy = _context.AppUsers
                    .Where(u => u.Id == r.CreatedByUserId)
                    .Select(u => u.UserName)
                    .FirstOrDefault(),
                CreatedAt = r.CreatedAt,
                ConfirmedBy = _context.AppUsers
                    .Where(u => u.Id == r.ConfirmedByUserId)
                    .Select(u => u.UserName)
                    .FirstOrDefault(),
                ConfirmedAt = r.ConfirmedAt,
                Lines = r.Lines
                    .OrderBy(l => l.StockReceiptLineId)
                    .Select(l => new StockReceiptLineViewModel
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

        if (receipt is null)
        {
            return NotFound();
        }

        var timeZone = GetVietnamTimeZone();
        receipt.CreatedAt = ToVietnamTime(receipt.CreatedAt, timeZone);
        if (receipt.ConfirmedAt.HasValue)
        {
            receipt.ConfirmedAt = ToVietnamTime(receipt.ConfirmedAt.Value, timeZone);
        }

        var createdByUserId = await _context.StockReceipts
            .Where(r => r.StockReceiptId == id)
            .Select(r => r.CreatedByUserId)
            .FirstOrDefaultAsync();
        receipt.CanEdit = !receipt.IsSalesReturn && CanEdit(receipt.Status, createdByUserId);
        receipt.CanConfirm = IsOpenStatus(receipt.Status) && IsManager();
        receipt.CanReopen = !receipt.IsSalesReturn && receipt.Status == StockReceipt.StatusConfirmed && IsManager();
        if (receipt.Status == StockReceipt.StatusDraft)
        {
            receipt.LastReopen = await _context.GetLastReopenAsync("StockReceipt", receipt.ReceiptNumber);
        }

        return View(receipt);
    }

    public async Task<IActionResult> Create(long? supplierId)
    {
        var model = new StockReceiptCreateViewModel
        {
            ReceiptDate = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, GetVietnamTimeZone()).Date,
            SupplierId = supplierId
        };
        await PopulateBooksAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StockReceiptCreateViewModel model)
    {
        model.StockReceiptId = null;
        var (books, supplier) = await ValidateAsync(model, currentSupplierId: null);

        if (!ModelState.IsValid)
        {
            if (model.Lines.Count == 0)
            {
                model.Lines.Add(new StockReceiptLineInputViewModel());
            }
            await PopulateBooksAsync(model);
            return View(model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var now = DateTime.UtcNow;

        var receipt = new StockReceipt
        {
            ReceiptNumber = $"NK-{await _context.Database.NextValueAsync(SqlServerSequence.StockReceiptNumber):D6}",
            ReceiptDate = model.ReceiptDate!.Value.Date,
            SupplierId = supplier!.Value.Id,
            SupplierName = supplier.Value.Name,
            Note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim(),
            Status = StockReceipt.StatusPending,
            CreatedByUserId = userId,
            CreatedAt = now,
            Lines = model.Lines.Select(l =>
            {
                var book = books[l.BookId!.Value];
                return new StockReceiptLine
                {
                    BookId = book.BookId,
                    SKUSnapshot = book.SKU,
                    BookTitleSnapshot = book.BookTitle,
                    Quantity = l.Quantity,
                    Unit = l.Unit!.Trim()
                };
            }).ToList()
        };

        _context.StockReceipts.Add(receipt);
        _context.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = "Created",
            EntityName = "StockReceipt",
            EntityId = receipt.ReceiptNumber,
            NewValue = StockReceipt.StatusPending,
            CreatedAt = now
        });

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException exception)
        {
            _logger.LogError(exception, "Failed to create stock receipt by user {UserId}.", userId);
            ModelState.AddModelError(string.Empty, "Không thể lưu phiếu nhập kho. Vui lòng thử lại.");
            await PopulateBooksAsync(model);
            return View(model);
        }

        TempData["SuccessMessage"] =
            $"Đã tạo phiếu nhập kho {receipt.ReceiptNumber}. Phiếu đang chờ quản lý xác nhận để cộng tồn kho.";
        return RedirectToAction(nameof(Details), new { id = receipt.StockReceiptId });
    }

    // Điều chỉnh phiếu Nháp (đã mở lại) hoặc Chờ xác nhận: sửa ngày, nhà cung cấp, ghi chú và các dòng.
    // Phiếu chưa xác nhận nên chưa ảnh hưởng tồn kho; tồn chỉ tăng khi xác nhận lại.
    [HttpGet]
    public async Task<IActionResult> Edit(long id)
    {
        var receipt = await _context.StockReceipts
            .AsNoTracking()
            .Include(r => r.Lines)
            .FirstOrDefaultAsync(r => r.StockReceiptId == id);

        if (receipt is null)
        {
            return NotFound();
        }

        if (receipt.ReceiptType == StockReceipt.TypeSalesReturn)
        {
            return SalesReturnLocked(id);
        }

        if (!CanEdit(receipt.Status, receipt.CreatedByUserId))
        {
            return EditDenied(id, receipt.ReceiptNumber, receipt.Status);
        }

        var model = new StockReceiptCreateViewModel
        {
            StockReceiptId = receipt.StockReceiptId,
            ReceiptNumber = receipt.ReceiptNumber,
            Status = receipt.Status,
            ReceiptDate = receipt.ReceiptDate,
            SupplierId = receipt.SupplierId,
            Note = receipt.Note,
            Lines = receipt.Lines
                .OrderBy(l => l.StockReceiptLineId)
                .Select(l => new StockReceiptLineInputViewModel
                {
                    BookId = l.BookId,
                    Quantity = l.Quantity,
                    Unit = l.Unit
                })
                .ToList()
        };

        await PopulateBooksAsync(model, receipt.SupplierId);
        return View("Create", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(long id, StockReceiptCreateViewModel model)
    {
        var receipt = await _context.StockReceipts
            .AsNoTracking()
            .Where(r => r.StockReceiptId == id)
            .Select(r => new { r.ReceiptNumber, r.Status, r.CreatedByUserId, r.SupplierId, r.ReceiptType })
            .FirstOrDefaultAsync();

        if (receipt is null)
        {
            return NotFound();
        }

        if (receipt.ReceiptType == StockReceipt.TypeSalesReturn)
        {
            return SalesReturnLocked(id);
        }

        if (!CanEdit(receipt.Status, receipt.CreatedByUserId))
        {
            return EditDenied(id, receipt.ReceiptNumber, receipt.Status);
        }

        model.StockReceiptId = id;
        model.ReceiptNumber = receipt.ReceiptNumber;
        model.Status = receipt.Status;

        var (books, supplier) = await ValidateAsync(model, receipt.SupplierId);

        if (!ModelState.IsValid)
        {
            if (model.Lines.Count == 0)
            {
                model.Lines.Add(new StockReceiptLineInputViewModel());
            }
            await PopulateBooksAsync(model, receipt.SupplierId);
            return View("Create", model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var now = DateTime.UtcNow;
        var receiptDate = model.ReceiptDate!.Value.Date;
        var supplierId = supplier!.Value.Id;
        var supplierName = supplier.Value.Name;
        var note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim();

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            // Chỉ lưu nếu phiếu vẫn ở trạng thái lúc mở form (chưa bị xác nhận trong lúc sửa).
            // Lệnh cập nhật giữ khóa dòng phiếu đến khi commit, nên xác nhận đồng thời phải chờ.
            var updated = await _context.StockReceipts
                .Where(r => r.StockReceiptId == id && r.Status == receipt.Status)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.ReceiptDate, receiptDate)
                    .SetProperty(r => r.SupplierId, supplierId)
                    .SetProperty(r => r.SupplierName, supplierName)
                    .SetProperty(r => r.Note, note));

            if (updated != 1)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] =
                    $"Phiếu {receipt.ReceiptNumber} vừa được xác nhận hoặc thay đổi trạng thái. Vui lòng kiểm tra lại.";
                return RedirectToAction(nameof(Details), new { id });
            }

            await _context.StockReceiptLines
                .Where(l => l.StockReceiptId == id)
                .ExecuteDeleteAsync();

            _context.StockReceiptLines.AddRange(model.Lines.Select(l =>
            {
                var book = books[l.BookId!.Value];
                return new StockReceiptLine
                {
                    StockReceiptId = id,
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
                EntityName = "StockReceipt",
                EntityId = receipt.ReceiptNumber,
                OldValue = receipt.Status,
                NewValue = receipt.Status,
                Reason = "Điều chỉnh phiếu nhập kho",
                CreatedAt = now
            });
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to update stock receipt {ReceiptNumber} by user {UserId}.",
                receipt.ReceiptNumber,
                userId);
            await transaction.RollbackAsync();
            _context.ChangeTracker.Clear();
            ModelState.AddModelError(string.Empty, "Không thể lưu điều chỉnh phiếu nhập kho. Vui lòng thử lại.");
            await PopulateBooksAsync(model, receipt.SupplierId);
            return View("Create", model);
        }

        TempData["SuccessMessage"] = receipt.Status == StockReceipt.StatusDraft
            ? $"Đã lưu điều chỉnh phiếu {receipt.ReceiptNumber}. Xác nhận lại phiếu để cộng vào tồn kho."
            : $"Đã lưu điều chỉnh phiếu {receipt.ReceiptNumber}. Phiếu đang chờ quản lý xác nhận.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Mở lại phiếu đã xác nhận (nhập sai): chuyển về Nháp và trừ lại số lượng đã cộng vào tồn kho.
    // Không cho mở lại nếu số lượng đó đã được bán hoặc đang giữ cho phiếu xuất kho.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = ReopenRoles)]
    public async Task<IActionResult> Reopen(long id, string? reason)
    {
        var receipt = await _context.StockReceipts
            .AsNoTracking()
            .Where(r => r.StockReceiptId == id)
            .Select(r => new { r.ReceiptNumber, r.Status, r.ReceiptType })
            .FirstOrDefaultAsync();

        if (receipt is null)
        {
            return NotFound();
        }

        if (receipt.ReceiptType == StockReceipt.TypeSalesReturn)
        {
            return SalesReturnLocked(id);
        }

        reason = reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 500)
        {
            TempData["ErrorMessage"] = "Vui lòng nhập lý do mở lại phiếu (tối đa 500 ký tự).";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (receipt.Status != StockReceipt.StatusConfirmed)
        {
            TempData["ErrorMessage"] = $"Chỉ mở lại được phiếu đã xác nhận. Phiếu {receipt.ReceiptNumber} đang ở trạng thái {DocumentStatus.ReceiptLabel(receipt.Status)}.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var now = DateTime.UtcNow;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            var updated = await _context.StockReceipts
                .Where(r => r.StockReceiptId == id && r.Status == StockReceipt.StatusConfirmed)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.Status, StockReceipt.StatusDraft)
                    .SetProperty(r => r.ConfirmedByUserId, (string?)null)
                    .SetProperty(r => r.ConfirmedAt, (DateTime?)null));

            if (updated != 1)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = $"Phiếu {receipt.ReceiptNumber} vừa được người khác mở lại.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var lines = await _context.StockReceiptLines
                .AsNoTracking()
                .Where(l => l.StockReceiptId == id)
                .Select(l => new { l.BookId, l.SKUSnapshot, l.Unit, l.Quantity })
                .ToListAsync();
            var changes = lines.Select(l => new StockChange(l.BookId, l.Unit, l.Quantity)).ToList();

            // Tồn khả dụng (tồn - phần giữ cho phiếu xuất) phải còn đủ để trừ lại.
            var shortages = await _inventory.CheckAvailabilityAsync(changes);
            if (shortages.Count == 0)
            {
                shortages = await _inventory.TryDecreaseAsync(changes, now);
            }

            if (shortages.Count > 0)
            {
                await transaction.RollbackAsync();
                var skus = lines.GroupBy(l => l.BookId).ToDictionary(g => g.Key, g => g.First().SKUSnapshot);
                TempData["ErrorMessage"] =
                    $"Không thể mở lại phiếu {receipt.ReceiptNumber}: hàng đã nhập đã được bán hoặc đang giữ cho phiếu xuất kho. " +
                    string.Join("; ", shortages.Select(s =>
                        $"{skus.GetValueOrDefault(s.BookId, s.BookId.ToString())}: cần trừ {s.Required:N0}, khả dụng {s.Available:N0} {s.Unit}")) + ".";
                return RedirectToAction(nameof(Details), new { id });
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "Reopened",
                EntityName = "StockReceipt",
                EntityId = receipt.ReceiptNumber,
                OldValue = StockReceipt.StatusConfirmed,
                NewValue = StockReceipt.StatusDraft,
                Reason = reason,
                CreatedAt = now
            });
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to reopen stock receipt {ReceiptNumber} by user {UserId}.",
                receipt.ReceiptNumber,
                userId);
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Không thể mở lại phiếu nhập kho. Vui lòng thử lại.";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] =
            $"Đã mở lại phiếu {receipt.ReceiptNumber} về trạng thái Nháp và trừ lại số lượng khỏi tồn kho. Hãy điều chỉnh rồi xác nhận lại.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Quản lý xác nhận phiếu nhập: chuyển trạng thái sang Confirmed và cộng tồn kho
    // trong cùng một transaction.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = ConfirmRoles)]
    public async Task<IActionResult> Confirm(long id)
    {
        var receipt = await _context.StockReceipts
            .AsNoTracking()
            .Where(r => r.StockReceiptId == id)
            .Select(r => new { r.StockReceiptId, r.ReceiptNumber, r.Status })
            .FirstOrDefaultAsync();

        if (receipt is null)
        {
            return NotFound();
        }

        if (!IsOpenStatus(receipt.Status))
        {
            TempData["ErrorMessage"] = $"Phiếu {receipt.ReceiptNumber} đã được xác nhận trước đó.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var now = DateTime.UtcNow;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            // Chỉ cập nhật nếu phiếu vẫn ở trạng thái lúc đọc (Nháp hoặc Chờ xác nhận), tránh cộng tồn hai lần
            // khi hai người bấm xác nhận cùng lúc.
            var updated = await _context.StockReceipts
                .Where(r => r.StockReceiptId == id && r.Status == receipt.Status)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.Status, StockReceipt.StatusConfirmed)
                    .SetProperty(r => r.ConfirmedByUserId, userId)
                    .SetProperty(r => r.ConfirmedAt, now));

            if (updated != 1)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = $"Phiếu {receipt.ReceiptNumber} đã được xác nhận trước đó.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var lines = await _context.StockReceiptLines
                .AsNoTracking()
                .Where(l => l.StockReceiptId == id)
                .Select(l => new { l.BookId, l.Unit, l.Quantity })
                .ToListAsync();

            await _inventory.IncreaseAsync(
                lines.Select(l => new StockChange(l.BookId, l.Unit, l.Quantity)),
                now);

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "Confirmed",
                EntityName = "StockReceipt",
                EntityId = receipt.ReceiptNumber,
                OldValue = receipt.Status,
                NewValue = StockReceipt.StatusConfirmed,
                CreatedAt = now
            });
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to confirm stock receipt {ReceiptNumber} by user {UserId}.",
                receipt.ReceiptNumber,
                userId);
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Không thể xác nhận phiếu nhập kho. Vui lòng thử lại.";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] =
            $"Đã xác nhận phiếu nhập kho {receipt.ReceiptNumber} và cộng vào tồn kho.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private bool IsManager() => User.IsInRole("Administrator") || User.IsInRole("SalesManager");

    // Nháp hoặc Chờ xác nhận: chưa cộng tồn kho, còn sửa và xác nhận được.
    private static bool IsOpenStatus(string status) =>
        status is StockReceipt.StatusDraft or StockReceipt.StatusPending;

    // Nháp (đã mở lại): chỉ quản lý điều chỉnh. Chờ xác nhận: quản lý hoặc người lập phiếu.
    // Phiếu nhập trả hàng bán gắn với đơn trả đã duyệt: không mở lại / điều chỉnh trên phiếu.
    private IActionResult SalesReturnLocked(long id)
    {
        TempData["ErrorMessage"] = "Phiếu nhập trả hàng bán được sinh từ đơn trả hàng đã duyệt nên không mở lại hoặc điều chỉnh trực tiếp.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private bool CanEdit(string status, string? createdByUserId) => status switch
    {
        StockReceipt.StatusDraft => IsManager(),
        StockReceipt.StatusPending => IsManager() ||
            createdByUserId == User.FindFirstValue(ClaimTypes.NameIdentifier),
        _ => false
    };

    private IActionResult EditDenied(long id, string receiptNumber, string status)
    {
        if (IsOpenStatus(status))
        {
            return Forbid();
        }

        TempData["ErrorMessage"] = IsManager()
            ? $"Phiếu {receiptNumber} đã xác nhận. Bấm \"Mở lại\" để chuyển về Nháp trước khi điều chỉnh."
            : $"Phiếu {receiptNumber} đã xác nhận. Liên hệ quản lý bán hàng để mở lại phiếu nếu cần điều chỉnh.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Kiểm tra dữ liệu phiếu (dùng chung cho tạo mới và điều chỉnh). Lỗi được ghi vào ModelState.
    // currentSupplierId: nhà cung cấp đang gắn với phiếu, vẫn được giữ dù đã ngừng hoạt động.
    private async Task<(Dictionary<long, Book> Books, (long Id, string Name)? Supplier)> ValidateAsync(
        StockReceiptCreateViewModel model,
        long? currentSupplierId)
    {
        // Bỏ các dòng trống (chưa chọn sản phẩm).
        model.Lines = model.Lines.Where(l => l.BookId.HasValue).ToList();

        if (model.Lines.Count == 0)
        {
            ModelState.AddModelError(nameof(model.Lines), "Phiếu nhập kho cần ít nhất một sản phẩm.");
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

        var supplier = model.SupplierId.HasValue
            ? await _context.Customers
                .AsNoTracking()
                .Where(c => c.CustomerId == model.SupplierId.Value && c.IsSupplier &&
                            (c.IsActive || c.CustomerId == currentSupplierId))
                .Select(c => new { c.CustomerId, c.CustomerName })
                .FirstOrDefaultAsync()
            : null;

        if (model.SupplierId.HasValue && supplier is null)
        {
            ModelState.AddModelError(
                nameof(model.SupplierId),
                "Nhà cung cấp không tồn tại hoặc đã ngừng hoạt động.");
        }

        return (books, supplier is null ? null : (supplier.CustomerId, supplier.CustomerName));
    }

    // Danh sách chọn: sách đang kinh doanh + sách đã có trên phiếu; NCC đang hoạt động + NCC hiện tại của phiếu.
    private async Task PopulateBooksAsync(StockReceiptCreateViewModel model, long? currentSupplierId = null)
    {
        var lineBookIds = model.Lines.Where(l => l.BookId.HasValue).Select(l => l.BookId!.Value).ToList();
        var books = await _context.Books
            .AsNoTracking()
            .Where(b => b.IsActive || lineBookIds.Contains(b.BookId))
            .OrderBy(b => b.BookTitle)
            .Select(b => new { b.BookId, b.SKU, b.BookTitle })
            .ToListAsync();

        model.Books = books
            .Select(b => new SelectListItem($"{b.SKU} · {b.BookTitle}", b.BookId.ToString()))
            .ToList();
        model.BookSkus = books.ToDictionary(b => b.BookId, b => b.SKU);

        model.Suppliers = await _context.Customers
            .AsNoTracking()
            .Where(c => c.IsSupplier && (c.IsActive || c.CustomerId == currentSupplierId))
            .OrderBy(c => c.CustomerName)
            .Select(c => new SelectListItem
            {
                Value = c.CustomerId.ToString(),
                Text = c.CustomerCode + " - " + c.CustomerName
            })
            .ToListAsync();
    }

    private static DateTime ToVietnamTime(DateTime utc, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone);

    private static TimeZoneInfo GetVietnamTimeZone() => VietnamTime.Zone;
}
