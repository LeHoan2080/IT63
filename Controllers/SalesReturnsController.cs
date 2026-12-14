using System.Security.Claims;
using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using BookSalesCore.Services;
using BookSalesCore.Services.Inventory;
using BookSalesCore.ViewModels.Sales;
using BookSalesCore.ViewModels.SalesReturns;
using BookSalesCore.ViewModels.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Controllers;

// Đơn trả hàng bán: dùng chung bảng SalesOrders với OrderType = Return, liên kết với đơn bán gốc.
// Nháp -> Chờ duyệt -> Đã duyệt. SalesManager/Administrator duyệt thì sinh phiếu nhập kho
// loại "Nhập trả hàng bán" và cộng lại tồn kho.
[Authorize(Roles = "Administrator,SalesManager,SalesStaff")]
public class SalesReturnsController : Controller
{
    public const string ApproveRoles = "Administrator,SalesManager";

    private readonly ApplicationDbContext _context;
    private readonly SalesReturnService _returns;
    private readonly ILogger<SalesReturnsController> _logger;

    public SalesReturnsController(
        ApplicationDbContext context,
        SalesReturnService returns,
        ILogger<SalesReturnsController> logger)
    {
        _context = context;
        _returns = returns;
        _logger = logger;
    }

    public async Task<IActionResult> Index(
        string? searchTerm,
        string? status,
        DateTime? fromDate,
        DateTime? toDate,
        int page = 1,
        int pageSize = 10)
    {
        page = Math.Max(1, page);
        if (pageSize is not (10 or 20 or 50 or 100))
        {
            pageSize = 10;
        }

        if (status is not ("Draft" or "Sent" or "Confirmed" or "Cancelled"))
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

        var query = ScopedReturns().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(o =>
                o.OrderNumber.Contains(term) ||
                o.OriginalSalesOrder!.OrderNumber.Contains(term) ||
                o.CustomerNameSnapshot.Contains(term) ||
                o.Customer.CustomerCode.Contains(term));
        }

        if (status is not null)
        {
            query = query.Where(o => o.Status == status);
        }

        if (fromDate.HasValue)
        {
            var fromUtc = VietnamDateToUtc(fromDate.Value.Date);
            query = query.Where(o => o.OrderDate >= fromUtc);
        }

        if (toDate.HasValue)
        {
            var toUtc = VietnamDateToUtc(toDate.Value.Date.AddDays(1));
            query = query.Where(o => o.OrderDate < toUtc);
        }

        var totalItems = await query.CountAsync();
        var totalReturnAmount = await query
            .Where(o => o.Status == "Confirmed")
            .SumAsync(o => (decimal?)o.TotalAfterTax) ?? 0m;
        var totalPages = totalItems == 0 ? 0 : (int)Math.Ceiling((double)totalItems / pageSize);
        page = totalPages == 0 ? 1 : Math.Min(page, totalPages);

        var items = await query
            .OrderByDescending(o => o.OrderDate)
            .ThenByDescending(o => o.SalesOrderId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new SalesReturnListItemViewModel
            {
                SalesReturnId = o.SalesOrderId,
                OrderNumber = o.OrderNumber,
                OriginalSalesOrderId = o.OriginalSalesOrderId ?? 0,
                OriginalOrderNumber = o.OriginalSalesOrder!.OrderNumber,
                CustomerName = o.CustomerNameSnapshot,
                OrderDate = o.OrderDate,
                Status = o.Status,
                ReturnReason = o.ReturnReason,
                TotalQuantity = o.Lines.Sum(l => (int?)l.Quantity) ?? 0,
                TotalAmount = o.TotalAfterTax
            })
            .ToListAsync();

        foreach (var item in items)
        {
            item.OrderDate = VietnamTime.FromUtc(item.OrderDate);
        }

        ViewData["Pagination"] = new PaginationViewModel
        {
            Action = nameof(Index),
            Controller = "SalesReturns",
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            RouteValues = new Dictionary<string, string?>
            {
                ["searchTerm"] = searchTerm,
                ["status"] = status,
                ["fromDate"] = fromDate?.ToString("yyyy-MM-dd"),
                ["toDate"] = toDate?.ToString("yyyy-MM-dd")
            }
        };

        return View(new SalesReturnListViewModel
        {
            SearchTerm = searchTerm,
            Status = status,
            FromDate = fromDate,
            ToDate = toDate,
            TotalItems = totalItems,
            TotalReturnAmount = totalReturnAmount,
            Items = items
        });
    }

    // Nút "Trả hàng" trên đơn bán: mở biểu mẫu đơn trả với các dòng của đơn gốc.
    [HttpGet]
    public async Task<IActionResult> Create(long originalId)
    {
        var original = await LoadOriginalAsync(originalId);
        if (original is null)
        {
            return NotFound();
        }

        var blockReason = await _returns.GetOriginalBlockReasonAsync(original);
        if (blockReason is not null)
        {
            return BackToOriginal(originalId, blockReason);
        }

        var returnable = await _returns.GetReturnableLinesAsync(originalId);
        if (returnable.All(l => l.ReturnableQuantity == 0))
        {
            return BackToOriginal(originalId,
                $"Đơn {original.OrderNumber} đã được trả hết (hoặc đã có đơn trả cho toàn bộ số lượng).");
        }

        var model = new SalesReturnFormViewModel
        {
            // Mặc định trả toàn bộ số còn được trả; người dùng giảm hoặc nhập 0 cho sách không trả.
            Lines = returnable
                .Where(l => l.ReturnableQuantity > 0)
                .Select(l => new SalesReturnLineInputViewModel { BookId = l.BookId, Quantity = l.ReturnableQuantity })
                .ToList()
        };
        RefillForm(model, original, returnable);

        return View("Form", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(long originalId, SalesReturnFormViewModel model)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var original = await LoadOriginalAsync(originalId);
        if (original is null)
        {
            return NotFound();
        }

        var blockReason = await _returns.GetOriginalBlockReasonAsync(original);
        if (blockReason is not null)
        {
            return BackToOriginal(originalId, blockReason);
        }

        var returnable = await _returns.GetReturnableLinesAsync(originalId);
        model.SalesReturnId = null;
        model.Status = "Draft";
        var requested = ValidateForm(model, returnable);
        if (!ModelState.IsValid)
        {
            RefillForm(model, original, returnable);
            return View("Form", model);
        }

        var now = DateTime.UtcNow;
        var submit = model.SubmitForApproval;
        var order = new SalesOrder
        {
            OrderType = SalesOrder.TypeReturn,
            OrderNumber = $"TH-{await _context.Database.NextValueAsync(SqlServerSequence.SalesReturnNumber):D6}",
            OrderDate = now,
            OriginalSalesOrderId = original.SalesOrderId,
            CustomerId = original.CustomerId,
            CustomerNameSnapshot = original.CustomerNameSnapshot,
            CreatedByUserId = userId,
            CreatedAt = now,
            Status = submit ? "Sent" : "Draft",
            SentByUserId = submit ? userId : null,
            SentAt = submit ? now : null,
            ReturnReason = model.ReturnReason!.Trim(),
            Note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim(),
            Lines = BuildLines(requested, returnable)
        };
        order.TotalAmount = order.Lines.Sum(l => l.LineTotal);
        order.TaxAmount = order.Lines.Sum(l => l.TaxAmount);

        _context.SalesOrders.Add(order);
        AddAudit(userId, "Created", order.OrderNumber, null, "Draft",
            $"Trả hàng cho đơn {original.OrderNumber}: {order.ReturnReason}", now);
        if (submit)
        {
            AddAudit(userId, "Sent", order.OrderNumber, "Draft", "Sent", null, now);
        }

        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = submit
            ? $"Đã tạo đơn trả hàng {order.OrderNumber} và gửi quản lý duyệt."
            : $"Đã lưu nháp đơn trả hàng {order.OrderNumber}. Bấm Gửi duyệt khi đã kiểm tra xong.";
        return RedirectToAction(nameof(Details), new { id = order.SalesOrderId });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(long id)
    {
        var order = await ScopedReturns()
            .AsNoTracking()
            .Include(o => o.Lines)
            .Include(o => o.OriginalSalesOrder)
            .FirstOrDefaultAsync(o => o.SalesOrderId == id);
        if (order is null)
        {
            return NotFound();
        }

        if (!CanEdit(order))
        {
            return Denied(order, "Chỉ sửa được đơn trả hàng ở trạng thái Nháp.");
        }

        var returnable = await _returns.GetReturnableLinesAsync(order.OriginalSalesOrderId!.Value, order.SalesOrderId);
        var model = new SalesReturnFormViewModel
        {
            SalesReturnId = order.SalesOrderId,
            OrderNumber = order.OrderNumber,
            Status = order.Status,
            ReturnReason = order.ReturnReason,
            Note = order.Note,
            Lines = order.Lines
                .Select(l => new SalesReturnLineInputViewModel { BookId = l.BookId, Quantity = l.Quantity })
                .ToList()
        };
        RefillForm(model, order.OriginalSalesOrder!, returnable);

        return View("Form", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(long id, SalesReturnFormViewModel model)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var order = await ScopedReturns()
            .AsNoTracking()
            .Include(o => o.OriginalSalesOrder)
            .FirstOrDefaultAsync(o => o.SalesOrderId == id);
        if (order is null)
        {
            return NotFound();
        }

        if (!CanEdit(order))
        {
            return Denied(order, "Chỉ sửa được đơn trả hàng ở trạng thái Nháp.");
        }

        var returnable = await _returns.GetReturnableLinesAsync(order.OriginalSalesOrderId!.Value, order.SalesOrderId);
        model.SalesReturnId = order.SalesOrderId;
        model.OrderNumber = order.OrderNumber;
        model.Status = order.Status;
        var requested = ValidateForm(model, returnable);
        if (!ModelState.IsValid)
        {
            RefillForm(model, order.OriginalSalesOrder!, returnable);
            return View("Form", model);
        }

        var now = DateTime.UtcNow;
        var submit = model.SubmitForApproval;
        var lines = BuildLines(requested, returnable);
        var total = lines.Sum(l => l.LineTotal);
        var totalTax = lines.Sum(l => l.TaxAmount);
        var reason = model.ReturnReason!.Trim();
        var note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim();
        var newStatus = submit ? "Sent" : "Draft";
        string? sentBy = submit ? userId : null;
        DateTime? sentAt = submit ? now : null;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var updated = await _context.SalesOrders
            .Where(o => o.SalesOrderId == id && o.Status == "Draft")
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.ReturnReason, reason)
                .SetProperty(o => o.Note, note)
                .SetProperty(o => o.TotalAmount, total)
                .SetProperty(o => o.TaxAmount, totalTax)
                .SetProperty(o => o.UpdatedAt, now)
                .SetProperty(o => o.Status, newStatus)
                .SetProperty(o => o.SentByUserId, sentBy)
                .SetProperty(o => o.SentAt, sentAt));
        if (updated == 0)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Đơn trả hàng vừa được người khác xử lý, không còn ở trạng thái Nháp.";
            return RedirectToAction(nameof(Details), new { id });
        }

        await _context.SalesOrderLines.Where(l => l.SalesOrderId == id).ExecuteDeleteAsync();
        foreach (var line in lines)
        {
            line.SalesOrderId = id;
        }

        _context.SalesOrderLines.AddRange(lines);
        AddAudit(userId, "Updated", order.OrderNumber, "Draft", "Draft", "Cập nhật đơn trả hàng", now);
        if (submit)
        {
            AddAudit(userId, "Sent", order.OrderNumber, "Draft", "Sent", null, now);
        }

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["SuccessMessage"] = submit
            ? $"Đã lưu và gửi duyệt đơn trả hàng {order.OrderNumber}."
            : $"Đã lưu đơn trả hàng {order.OrderNumber}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Gửi duyệt: Nháp -> Chờ duyệt.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(long id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var order = await ScopedReturns().AsNoTracking().FirstOrDefaultAsync(o => o.SalesOrderId == id);
        if (order is null)
        {
            return NotFound();
        }

        if (!CanEdit(order))
        {
            return Denied(order, "Chỉ gửi duyệt được đơn trả hàng ở trạng thái Nháp.");
        }

        var now = DateTime.UtcNow;
        var updated = await _context.SalesOrders
            .Where(o => o.SalesOrderId == id && o.Status == "Draft")
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, "Sent")
                .SetProperty(o => o.SentByUserId, userId)
                .SetProperty(o => o.SentAt, now)
                .SetProperty(o => o.UpdatedAt, now));
        if (updated == 0)
        {
            TempData["ErrorMessage"] = "Đơn trả hàng không còn ở trạng thái Nháp.";
            return RedirectToAction(nameof(Details), new { id });
        }

        AddAudit(userId, "Sent", order.OrderNumber, "Draft", "Sent", null, now);
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Đã gửi đơn trả hàng {order.OrderNumber} cho quản lý duyệt.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Duyệt đơn trả: sinh phiếu nhập kho "Nhập trả hàng bán" và cộng tồn. Chỉ SalesManager / Administrator.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = ApproveRoles)]
    public async Task<IActionResult> Approve(long id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        try
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable);
            var (receipt, error) = await _returns.ApproveAsync(id, userId, DateTime.UtcNow);
            if (receipt is null)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = error;
                return RedirectToAction(nameof(Details), new { id });
            }

            await transaction.CommitAsync();
            TempData["SuccessMessage"] =
                $"Đã duyệt đơn trả hàng, sinh phiếu nhập trả hàng bán {receipt.ReceiptNumber} và cộng lại tồn kho.";
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Approve sales return {Id} failed", id);
            TempData["ErrorMessage"] = "Không thể duyệt đơn trả hàng do dữ liệu vừa thay đổi. Vui lòng thử lại.";
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    // Hủy / từ chối đơn trả chưa duyệt (lý do bắt buộc).
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(long id, string? reason)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return Challenge();
        }

        var order = await ScopedReturns().AsNoTracking().FirstOrDefaultAsync(o => o.SalesOrderId == id);
        if (order is null)
        {
            return NotFound();
        }

        if (!CanCancel(order))
        {
            return Denied(order, "Không thể hủy đơn trả hàng này. Đơn đã duyệt đã nhập lại kho nên không hủy được.");
        }

        reason = reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 500)
        {
            TempData["ErrorMessage"] = "Vui lòng nhập lý do hủy (tối đa 500 ký tự).";
            return RedirectToAction(nameof(Details), new { id });
        }

        var now = DateTime.UtcNow;
        var oldStatus = order.Status;
        var updated = await _context.SalesOrders
            .Where(o => o.SalesOrderId == id && o.Status == oldStatus)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, "Cancelled")
                .SetProperty(o => o.CancelledByUserId, userId)
                .SetProperty(o => o.CancelledAt, now)
                .SetProperty(o => o.CancellationReason, reason)
                .SetProperty(o => o.UpdatedAt, now));
        if (updated == 0)
        {
            TempData["ErrorMessage"] = "Đơn trả hàng vừa được người khác xử lý. Vui lòng tải lại trang.";
            return RedirectToAction(nameof(Details), new { id });
        }

        AddAudit(userId, "Cancelled", order.OrderNumber, oldStatus, "Cancelled", reason, now);
        await _context.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Đã hủy đơn trả hàng {order.OrderNumber}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Details(long id)
    {
        var order = await ScopedReturns()
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Lines)
            .Include(o => o.OriginalSalesOrder)
            .FirstOrDefaultAsync(o => o.SalesOrderId == id);
        if (order is null)
        {
            return NotFound();
        }

        var userIds = new[] { order.CreatedByUserId, order.ConfirmedByUserId, order.CancelledByUserId }
            .Where(u => u is not null)
            .Distinct()
            .ToList();
        var userNames = await _context.AppUsers
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.UserName ?? u.Id);
        string NameOf(string? uid) =>
            uid is null ? "" : userNames.GetValueOrDefault(uid, "Tài khoản không còn hoạt động");

        var receipt = await _context.StockReceipts
            .AsNoTracking()
            .Where(r => r.SalesOrderId == order.SalesOrderId)
            .Select(r => new { r.StockReceiptId, r.ReceiptNumber })
            .FirstOrDefaultAsync();

        var history = await (
            from audit in _context.AuditLogs.AsNoTracking()
            join user in _context.AppUsers on audit.UserId equals user.Id into users
            from user in users.DefaultIfEmpty()
            where audit.EntityName == "SalesReturn" && audit.EntityId == order.OrderNumber
            orderby audit.CreatedAt, audit.AuditLogId
            select new SalesOrderAuditEventViewModel
            {
                Action = audit.Action,
                OldValue = audit.OldValue,
                NewValue = audit.NewValue,
                Reason = audit.Reason,
                LocalCreatedAt = audit.CreatedAt,
                ActorName = user == null ? "Tài khoản không còn hoạt động" : user.UserName!
            })
            .ToListAsync();
        history.ForEach(h => h.LocalCreatedAt = VietnamTime.FromUtc(h.LocalCreatedAt));

        return View(new SalesReturnDetailsViewModel
        {
            Order = order,
            OriginalOrderNumber = order.OriginalSalesOrder?.OrderNumber ?? "",
            LocalOrderDate = VietnamTime.FromUtc(order.OrderDate),
            CreatedByName = NameOf(order.CreatedByUserId),
            ConfirmedByName = order.ConfirmedByUserId is null ? null : NameOf(order.ConfirmedByUserId),
            LocalConfirmedAt = order.ConfirmedAt is DateTime confirmedAt ? VietnamTime.FromUtc(confirmedAt) : null,
            CancelledByName = order.CancelledByUserId is null ? null : NameOf(order.CancelledByUserId),
            LocalCancelledAt = order.CancelledAt is DateTime cancelledAt ? VietnamTime.FromUtc(cancelledAt) : null,
            StockReceiptId = receipt?.StockReceiptId,
            StockReceiptNumber = receipt?.ReceiptNumber,
            CanEdit = CanEdit(order),
            CanApprove = order.Status == "Sent" && IsManager(),
            CanCancel = CanCancel(order),
            History = history
        });
    }

    // Nhân viên chỉ thấy đơn trả do mình tạo; quản lý và quản trị thấy tất cả.
    private IQueryable<SalesOrder> ScopedReturns()
    {
        var query = _context.SalesOrders.Where(o => o.OrderType == SalesOrder.TypeReturn);
        if (!IsManager())
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            query = query.Where(o => o.CreatedByUserId == userId);
        }

        return query;
    }

    // Đơn bán gốc trong phạm vi người dùng được xem (nhân viên: đơn do mình tạo).
    private Task<SalesOrder?> LoadOriginalAsync(long originalId)
    {
        var query = _context.SalesOrders
            .AsNoTracking()
            .Where(o => o.SalesOrderId == originalId && o.OrderType == SalesOrder.TypeSale);
        if (!IsManager())
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            query = query.Where(o => o.CreatedByUserId == userId);
        }

        return query.FirstOrDefaultAsync();
    }

    // Kiểm tra biểu mẫu, trả về số lượng trả theo sách (chỉ các dòng > 0).
    private Dictionary<long, int> ValidateForm(SalesReturnFormViewModel model, IReadOnlyList<ReturnableLine> returnable)
    {
        if (string.IsNullOrWhiteSpace(model.ReturnReason))
        {
            ModelState.AddModelError(nameof(model.ReturnReason), "Vui lòng nhập lý do trả hàng.");
        }

        var requested = model.Lines
            .Where(l => l.Quantity > 0)
            .GroupBy(l => l.BookId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        if (requested.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "Nhập số lượng trả cho ít nhất một sách.");
        }

        foreach (var error in SalesReturnService.ValidateQuantities(requested, returnable))
        {
            ModelState.AddModelError(string.Empty, error);
        }

        return requested;
    }

    // Điền lại thông tin hiển thị (mã, tên, số đã bán, còn được trả, đơn giá) từ dữ liệu gốc,
    // không dùng các giá trị này từ dữ liệu gửi lên.
    private static void RefillForm(SalesReturnFormViewModel model, SalesOrder original, IReadOnlyList<ReturnableLine> returnable)
    {
        model.OriginalSalesOrderId = original.SalesOrderId;
        model.OriginalOrderNumber = original.OrderNumber;
        model.CustomerName = original.CustomerNameSnapshot;
        var quantities = model.Lines
            .GroupBy(l => l.BookId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        model.Lines = returnable
            .Where(r => r.ReturnableQuantity > 0 || quantities.GetValueOrDefault(r.BookId) > 0)
            .Select(r => new SalesReturnLineInputViewModel
            {
                BookId = r.BookId,
                SKU = r.SKU,
                BookTitle = r.BookTitle,
                SoldQuantity = r.SoldQuantity,
                ReturnableQuantity = r.ReturnableQuantity,
                UnitPrice = r.UnitPrice,
                TaxCode = r.TaxCode,
                TaxRatePercent = r.TaxRatePercent,
                Quantity = quantities.GetValueOrDefault(r.BookId)
            })
            .ToList();
    }

    private static List<SalesOrderLine> BuildLines(Dictionary<long, int> requested, IReadOnlyList<ReturnableLine> returnable) =>
        returnable
            .Where(r => requested.ContainsKey(r.BookId))
            .Select(r => new SalesOrderLine
            {
                BookId = r.BookId,
                SKUSnapshot = r.SKU,
                BookTitleSnapshot = r.BookTitle,
                Quantity = requested[r.BookId],
                UnitPrice = r.UnitPrice,
                LineTotal = requested[r.BookId] * r.UnitPrice,
                TaxRateId = r.TaxRateId,
                TaxCodeSnapshot = r.TaxCode,
                TaxRatePercent = r.TaxRatePercent,
                TaxAmount = SalesTax.Calculate(requested[r.BookId] * r.UnitPrice, r.TaxRatePercent)
            })
            .ToList();

    private void AddAudit(string userId, string action, string orderNumber, string? oldValue, string? newValue, string? reason, DateTime now) =>
        _context.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = action,
            EntityName = "SalesReturn",
            EntityId = orderNumber,
            OldValue = oldValue,
            NewValue = newValue,
            Reason = reason,
            CreatedAt = now
        });

    private bool IsManager() => User.IsInRole("Administrator") || User.IsInRole("SalesManager");

    // Nháp: người tạo hoặc quản lý được sửa / gửi duyệt.
    private bool CanEdit(SalesOrder order) =>
        order.Status == "Draft" &&
        (IsManager() || order.CreatedByUserId == User.FindFirstValue(ClaimTypes.NameIdentifier));

    // Nháp / Chờ duyệt: người tạo hoặc quản lý được hủy (quản lý hủy đơn chờ duyệt = từ chối).
    private bool CanCancel(SalesOrder order) =>
        order.Status is "Draft" or "Sent" &&
        (IsManager() || order.CreatedByUserId == User.FindFirstValue(ClaimTypes.NameIdentifier));

    private IActionResult Denied(SalesOrder order, string message)
    {
        TempData["ErrorMessage"] = message;
        return RedirectToAction(nameof(Details), new { id = order.SalesOrderId });
    }

    private IActionResult BackToOriginal(long originalId, string message)
    {
        TempData["ErrorMessage"] = message;
        return RedirectToAction("Details", "Sales", new { id = originalId });
    }

    private static DateTime VietnamDateToUtc(DateTime vietnamDate) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(vietnamDate, DateTimeKind.Unspecified), VietnamTime.Zone);
}
