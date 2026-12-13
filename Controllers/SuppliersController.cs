using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using BookSalesCore.ViewModels.Customers;
using BookSalesCore.ViewModels.Shared;
using BookSalesCore.ViewModels.Suppliers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Controllers;

// Danh mục Nhà cung cấp: dùng chung bảng Customers (đối tác), lọc theo IsSupplier.
// Một đối tác có thể vừa là khách hàng vừa là nhà cung cấp.
// Danh mục nhà cung cấp: chỉ quản lý bán hàng và quản trị viên.
[Authorize(Roles = "Administrator,SalesManager")]
public class SuppliersController : Controller
{
    private readonly ApplicationDbContext _context;

    public SuppliersController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index(
        string? searchTerm,
        string? status,
        int page = 1,
        int pageSize = 10)
    {
        if (!new[] { 10, 20, 50, 100 }.Contains(pageSize))
        {
            pageSize = 10;
        }

        page = Math.Max(1, page);

        var query = _context.Customers.AsNoTracking().Where(c => c.IsSupplier);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(c =>
                c.CustomerCode.Contains(term) ||
                c.CustomerName.Contains(term) ||
                (c.Phone != null && c.Phone.Contains(term)) ||
                (c.Email != null && c.Email.Contains(term)));
        }

        if (status == "active")
        {
            query = query.Where(c => c.IsActive);
        }
        else if (status == "inactive")
        {
            query = query.Where(c => !c.IsActive);
        }

        var totalItems = await query.CountAsync();
        var totalPages = (int)Math.Ceiling((double)totalItems / pageSize);
        if (totalPages > 0 && page > totalPages)
        {
            page = totalPages;
        }

        var suppliers = await query
            .OrderBy(c => c.CustomerName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        ViewData["Pagination"] = new PaginationViewModel
        {
            Action = nameof(Index),
            Controller = "Suppliers",
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            RouteValues = new Dictionary<string, string?>
            {
                ["searchTerm"] = searchTerm,
                ["status"] = status
            }
        };

        return View(new SupplierListViewModel
        {
            SearchTerm = searchTerm,
            Status = status,
            TotalItems = totalItems,
            Suppliers = suppliers
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(long id, int page = 1)
    {
        const int pageSize = 10;
        page = Math.Max(1, page);

        var supplier = await _context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CustomerId == id && c.IsSupplier);

        if (supplier is null)
        {
            return NotFound();
        }

        var receiptsQuery = _context.StockReceipts
            .AsNoTracking()
            .Where(r => r.SupplierId == id);

        var totalReceipts = await receiptsQuery.CountAsync();
        var totalPages = (int)Math.Ceiling(totalReceipts / (double)pageSize);
        if (totalPages > 0 && page > totalPages)
        {
            page = totalPages;
        }

        var confirmed = receiptsQuery.Where(r => r.Status == StockReceipt.StatusConfirmed);
        var confirmedReceipts = await confirmed.CountAsync();
        var confirmedQuantity = await confirmed
            .SelectMany(r => r.Lines)
            .SumAsync(l => (int?)l.Quantity) ?? 0;

        var receipts = await receiptsQuery
            .OrderByDescending(r => r.ReceiptDate)
            .ThenByDescending(r => r.StockReceiptId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new SupplierReceiptListItemViewModel
            {
                StockReceiptId = r.StockReceiptId,
                ReceiptNumber = r.ReceiptNumber,
                ReceiptDate = r.ReceiptDate,
                Status = r.Status,
                LineCount = r.Lines.Count,
                TotalQuantity = r.Lines.Sum(l => (int?)l.Quantity) ?? 0
            })
            .ToListAsync();

        ViewData["Pagination"] = new PaginationViewModel
        {
            Action = nameof(Details),
            Controller = "Suppliers",
            Page = page,
            PageSize = pageSize,
            TotalItems = totalReceipts,
            RouteValues = new Dictionary<string, string?> { ["id"] = id.ToString() }
        };

        return View(new SupplierDetailsViewModel
        {
            SupplierId = supplier.CustomerId,
            SupplierCode = supplier.CustomerCode,
            SupplierName = supplier.CustomerName,
            Phone = supplier.Phone,
            Email = supplier.Email,
            Address = supplier.Address,
            IsActive = supplier.IsActive,
            IsCustomer = supplier.IsCustomer,
            TotalReceipts = totalReceipts,
            ConfirmedReceipts = confirmedReceipts,
            ConfirmedQuantity = confirmedQuantity,
            Receipts = receipts
        });
    }

    public IActionResult Create()
    {
        return View(new CustomerCreateViewModel { IsCustomer = false, IsSupplier = true });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CustomerCreateViewModel model)
    {
        PartnerTypeValidation.Validate(ModelState, model.IsCustomer, model.IsSupplier);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var nextNumber = await _context.Database.NextValueAsync(SqlServerSequence.CustomerCode);
        var supplier = new Customer
        {
            // Dùng chung sequence với khách hàng, tiền tố NCC để dễ nhận biết.
            CustomerCode = $"NCC-{nextNumber:D6}",
            CustomerName = model.CustomerName.Trim(),
            Phone = NormalizeOptional(model.Phone),
            Email = NormalizeOptional(model.Email),
            Address = NormalizeOptional(model.Address),
            IsActive = !User.IsInRole("Administrator") || model.IsActive,
            IsCustomer = model.IsCustomer,
            IsSupplier = model.IsSupplier,
            CreatedAt = DateTime.UtcNow
        };

        _context.Customers.Add(supplier);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu nhà cung cấp. Vui lòng kiểm tra dữ liệu và thử lại.");
            return View(model);
        }

        TempData["SuccessMessage"] = $"Đã thêm nhà cung cấp {supplier.CustomerCode}.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(long id)
    {
        var supplier = await _context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CustomerId == id && c.IsSupplier);

        if (supplier is null || supplier.CustomerCode == PartnerTypeValidation.WalkInCustomerCode)
        {
            return NotFound();
        }

        return View(new CustomerEditViewModel
        {
            CustomerId = supplier.CustomerId,
            CustomerCode = supplier.CustomerCode,
            CustomerName = supplier.CustomerName,
            Phone = supplier.Phone,
            Email = supplier.Email,
            Address = supplier.Address,
            IsActive = supplier.IsActive,
            IsCustomer = supplier.IsCustomer,
            IsSupplier = supplier.IsSupplier
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(long id, CustomerEditViewModel model)
    {
        if (id != model.CustomerId)
        {
            return BadRequest();
        }

        var supplier = await _context.Customers
            .FirstOrDefaultAsync(c => c.CustomerId == id && c.IsSupplier);

        if (supplier is null || supplier.CustomerCode == PartnerTypeValidation.WalkInCustomerCode)
        {
            return NotFound();
        }

        var isAdministrator = User.IsInRole("Administrator");
        if (!isAdministrator)
        {
            ModelState.Remove(nameof(model.IsActive));
            model.IsActive = supplier.IsActive;
        }

        PartnerTypeValidation.Validate(ModelState, model.IsCustomer, model.IsSupplier);

        if (!ModelState.IsValid)
        {
            model.CustomerCode = supplier.CustomerCode;
            return View(model);
        }

        supplier.CustomerName = model.CustomerName.Trim();
        supplier.Phone = NormalizeOptional(model.Phone);
        supplier.Email = NormalizeOptional(model.Email);
        supplier.Address = NormalizeOptional(model.Address);
        supplier.IsCustomer = model.IsCustomer;
        supplier.IsSupplier = model.IsSupplier;
        if (isAdministrator)
        {
            supplier.IsActive = model.IsActive;
        }
        supplier.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(string.Empty, "Không thể cập nhật nhà cung cấp. Vui lòng thử lại.");
            model.CustomerCode = supplier.CustomerCode;
            return View(model);
        }

        TempData["SuccessMessage"] = $"Đã cập nhật nhà cung cấp {supplier.CustomerCode}.";
        return RedirectToAction(nameof(Index));
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
