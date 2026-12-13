using System.Security.Claims;
using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using BookSalesCore.ViewModels.TaxRates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Controllers;

// Cấu hình các loại thuế bán hàng. Đơn bán lưu % thuế tại thời điểm lập,
// nên đổi thuế suất ở đây không làm thay đổi đơn đã lập.
[Authorize(Roles = "Administrator,SalesManager")]
public class TaxRatesController : Controller
{
    private readonly ApplicationDbContext _context;

    public TaxRatesController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index()
    {
        var rates = await _context.TaxRates
            .AsNoTracking()
            .OrderByDescending(t => t.IsActive)
            .ThenBy(t => t.RatePercent)
            .ThenBy(t => t.TaxCode)
            .Select(t => new TaxRateListItemViewModel
            {
                TaxRateId = t.TaxRateId,
                TaxCode = t.TaxCode,
                TaxName = t.TaxName,
                RatePercent = t.RatePercent,
                IsDefault = t.IsDefault,
                IsActive = t.IsActive,
                Description = t.Description,
                UsedLineCount = _context.SalesOrderLines.Count(l => l.TaxRateId == t.TaxRateId)
            })
            .ToListAsync();

        return View(rates);
    }

    [HttpGet]
    public IActionResult Create() => View("Form", new TaxRateFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TaxRateFormViewModel model)
    {
        model.TaxRateId = null;
        await ValidateAsync(model);
        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var now = DateTime.UtcNow;
        await using var transaction = await _context.Database.BeginTransactionAsync();
        if (model.IsDefault)
        {
            await ClearDefaultAsync(null);
        }

        var rate = new TaxRate
        {
            TaxCode = model.TaxCode.Trim().ToUpperInvariant(),
            TaxName = model.TaxName.Trim(),
            RatePercent = model.RatePercent!.Value,
            IsDefault = model.IsDefault,
            IsActive = model.IsActive,
            Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(),
            CreatedAt = now
        };
        _context.TaxRates.Add(rate);
        AddAudit("Created", rate.TaxCode, null, Describe(rate), now);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["SuccessMessage"] = $"Đã thêm loại thuế {rate.TaxCode}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(long id)
    {
        var rate = await _context.TaxRates.AsNoTracking().FirstOrDefaultAsync(t => t.TaxRateId == id);
        if (rate is null)
        {
            return NotFound();
        }

        return View("Form", new TaxRateFormViewModel
        {
            TaxRateId = rate.TaxRateId,
            TaxCode = rate.TaxCode,
            TaxName = rate.TaxName,
            RatePercent = rate.RatePercent,
            IsDefault = rate.IsDefault,
            IsActive = rate.IsActive,
            Description = rate.Description,
            UsedLineCount = await _context.SalesOrderLines.CountAsync(l => l.TaxRateId == id)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(long id, TaxRateFormViewModel model)
    {
        if (id != model.TaxRateId)
        {
            return BadRequest();
        }

        var rate = await _context.TaxRates.FirstOrDefaultAsync(t => t.TaxRateId == id);
        if (rate is null)
        {
            return NotFound();
        }

        await ValidateAsync(model);
        if (!ModelState.IsValid)
        {
            model.UsedLineCount = await _context.SalesOrderLines.CountAsync(l => l.TaxRateId == id);
            return View("Form", model);
        }

        var now = DateTime.UtcNow;
        var before = Describe(rate);
        await using var transaction = await _context.Database.BeginTransactionAsync();
        if (model.IsDefault && !rate.IsDefault)
        {
            await ClearDefaultAsync(rate.TaxRateId);
        }

        rate.TaxCode = model.TaxCode.Trim().ToUpperInvariant();
        rate.TaxName = model.TaxName.Trim();
        rate.RatePercent = model.RatePercent!.Value;
        rate.IsDefault = model.IsDefault;
        rate.IsActive = model.IsActive;
        rate.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        rate.UpdatedAt = now;
        AddAudit("Updated", rate.TaxCode, before, Describe(rate), now);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["SuccessMessage"] = $"Đã cập nhật loại thuế {rate.TaxCode}.";
        return RedirectToAction(nameof(Index));
    }

    // Chỉ xóa được loại thuế chưa dùng trên đơn nào; đã dùng thì chuyển sang "Ngừng sử dụng".
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(long id)
    {
        var rate = await _context.TaxRates.FirstOrDefaultAsync(t => t.TaxRateId == id);
        if (rate is null)
        {
            return NotFound();
        }

        if (await _context.SalesOrderLines.AnyAsync(l => l.TaxRateId == id))
        {
            TempData["ErrorMessage"] =
                $"Loại thuế {rate.TaxCode} đã được dùng trên đơn bán nên không xóa được. Hãy bỏ chọn \"Đang sử dụng\" để ngừng áp dụng.";
            return RedirectToAction(nameof(Index));
        }

        _context.TaxRates.Remove(rate);
        AddAudit("Deleted", rate.TaxCode, Describe(rate), null, DateTime.UtcNow);
        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = $"Đã xóa loại thuế {rate.TaxCode}.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidateAsync(TaxRateFormViewModel model)
    {
        var code = (model.TaxCode ?? string.Empty).Trim().ToUpperInvariant();
        if (code.Length > 0 &&
            await _context.TaxRates.AnyAsync(t => t.TaxCode == code && t.TaxRateId != model.TaxRateId))
        {
            ModelState.AddModelError(nameof(model.TaxCode), "Mã thuế đã tồn tại.");
        }

        if (model.IsDefault && !model.IsActive)
        {
            ModelState.AddModelError(nameof(model.IsDefault), "Loại thuế mặc định phải đang sử dụng.");
        }
    }

    private Task<int> ClearDefaultAsync(long? exceptId) =>
        _context.TaxRates
            .Where(t => t.IsDefault && t.TaxRateId != exceptId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsDefault, false));

    private static string Describe(TaxRate rate) =>
        $"{rate.TaxName} {rate.RatePercent:0.##}%{(rate.IsDefault ? ", mặc định" : "")}{(rate.IsActive ? "" : ", ngừng sử dụng")}";

    private void AddAudit(string action, string code, string? oldValue, string? newValue, DateTime now) =>
        _context.AuditLogs.Add(new AuditLog
        {
            UserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
            Action = action,
            EntityName = "TaxRate",
            EntityId = code,
            OldValue = oldValue,
            NewValue = newValue,
            CreatedAt = now
        });
}
