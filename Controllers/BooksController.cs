
using BookSalesCore.Data;
using System.Security.Claims;
using BookSalesCore.Models.Entities;
using BookSalesCore.Services.Inventory;
using BookSalesCore.Services.Catalog;
using BookSalesCore.ViewModels.Books;
using BookSalesCore.ViewModels.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Controllers;

[Authorize(Roles = "Administrator,SalesManager,SalesStaff")]
public class BooksController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ProductCategoryService _categories;

    public BooksController(ApplicationDbContext context, ProductCategoryService categories)
    {
        _context = context;
        _categories = categories;
    }

    // categoryId: lọc theo ngành hàng, gồm cả ngành hàng con (smart button của Ngành hàng dẫn tới đây).
    public async Task<IActionResult> Index(
        string? searchTerm,
        string? status,
        long? categoryId,
        int page = 1,
        int pageSize = 10)
    {
        var tree = await _categories.GetTreeAsync();
        if (categoryId.HasValue && !tree.ContainsKey(categoryId.Value))
        {
            categoryId = null;
        }

        // Giới hạn page và pageSize để tránh giá trị không hợp lệ.
        page = Math.Max(1, page);

        var allowedPageSizes = new[] { 10, 20, 50, 100 };

        if (!allowedPageSizes.Contains(pageSize))
        {
            pageSize = 10;
        }

        var query = _context.Books.AsNoTracking();

        // Tìm kiếm theo SKU, ISBN hoặc tên sách.
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();

            query = query.Where(b =>
                b.SKU.Contains(term) ||
                (b.ISBN != null && b.ISBN.Contains(term)) ||
                b.BookTitle.Contains(term));
        }

        // Lọc theo trạng thái sách.
        if (status == "active")
        {
            query = query.Where(b => b.IsActive);
        }
        else if (status == "inactive")
        {
            query = query.Where(b => !b.IsActive);
        }

        if (categoryId.HasValue)
        {
            var categoryIds = ProductCategoryService.GetSelfAndDescendantIds(tree, categoryId.Value).ToList();
            query = query.Where(b =>
                b.ProductCategoryId.HasValue && categoryIds.Contains(b.ProductCategoryId.Value));
        }

        // Đếm số bản ghi sau khi áp dụng bộ lọc.
        var totalItems = await query.CountAsync();

        var totalPages = totalItems == 0
            ? 0
            : (int)Math.Ceiling((double)totalItems / pageSize);

        // Nếu trang được yêu cầu vượt quá tổng số trang,
        // đưa người dùng về trang cuối cùng hợp lệ.
        if (totalPages > 0 && page > totalPages)
        {
            page = totalPages;
        }

        // Chỉ lấy dữ liệu của trang hiện tại từ database.
        var books = await query
            .OrderBy(b => b.BookId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(b => new BookListItemViewModel
            {
                BookId = b.BookId,
                SKU = b.SKU,
                ISBN = b.ISBN,
                BookTitle = b.BookTitle,
                ProductCategoryId = b.ProductCategoryId,
                SalePrice = b.SalePrice,
                IsActive = b.IsActive
            })
            .ToListAsync();

        foreach (var book in books.Where(b => b.ProductCategoryId.HasValue))
        {
            book.CategoryName = tree.GetValueOrDefault(book.ProductCategoryId!.Value)?.FullPath;
        }

        var model = new BookListViewModel
        {
            SearchTerm = searchTerm,
            Status = status,
            CategoryId = categoryId,
            CategoryPath = categoryId.HasValue ? tree[categoryId.Value].FullPath : null,
            CategoryOptions = ProductCategoryService.ToSelectList(tree),
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            Books = books
        };

        // Chuẩn bị thông tin cho paging dùng chung.
        ViewData["Pagination"] = new PaginationViewModel
        {
            Action = nameof(Index),
            Controller = "Books",
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            RouteValues = new Dictionary<string, string?>
            {
                ["searchTerm"] = searchTerm,
                ["status"] = status,
                ["categoryId"] = categoryId?.ToString()
            }
        };

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(long id)
    {
        var book = await _context.Books
            .AsNoTracking()
            .Where(item => item.BookId == id)
            .Select(item => new BookDetailsViewModel
            {
                BookId = item.BookId,
                SKU = item.SKU,
                ISBN = item.ISBN,
                BookTitle = item.BookTitle,
                ProductCategoryId = item.ProductCategoryId,
                SalePrice = item.SalePrice,
                IsActive = item.IsActive,
                CreatedAt = item.CreatedAt,
                UpdatedAt = item.UpdatedAt
            })
            .FirstOrDefaultAsync();

        if (book is null)
        {
            return NotFound();
        }

        if (book.ProductCategoryId.HasValue)
        {
            var tree = await _categories.GetTreeAsync();
            book.CategoryName = tree.GetValueOrDefault(book.ProductCategoryId.Value)?.FullPath;
        }

        var vietnamTimeZone = GetVietnamTimeZone();
        book.CreatedAt = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(book.CreatedAt, DateTimeKind.Utc),
            vietnamTimeZone);
        if (book.UpdatedAt.HasValue)
        {
            book.UpdatedAt = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(book.UpdatedAt.Value, DateTimeKind.Utc),
                vietnamTimeZone);
        }

        book.SalesUnit = InventoryService.DefaultSalesUnit;
        book.CanUpdatePrice = CanUpdatePrice();
        book.PriceHistory = await (
                from history in _context.BookPriceHistories.AsNoTracking()
                join user in _context.AppUsers on history.ChangedByUserId equals user.Id into users
                from user in users.DefaultIfEmpty()
                where history.BookId == id
                orderby history.ChangedAt descending, history.BookPriceHistoryId descending
                select new BookPriceHistoryItemViewModel
                {
                    ChangedAt = history.ChangedAt,
                    OldPrice = history.OldPrice,
                    NewPrice = history.NewPrice,
                    Unit = history.Unit,
                    ChangedBy = user == null ? null : user.UserName,
                    Note = history.Note
                })
            .ToListAsync();
        foreach (var item in book.PriceHistory)
        {
            item.ChangedAt = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(item.ChangedAt, DateTimeKind.Utc),
                vietnamTimeZone);
        }

        return View(book);
    }

    // Cập nhật giá bán từ cửa sổ "Cập nhật giá" và ghi lịch sử giá.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "SalesManager")]
    public async Task<IActionResult> UpdatePrice(BookPriceUpdateViewModel model)
    {
        var book = await _context.Books
            .AsNoTracking()
            .Where(b => b.BookId == model.BookId)
            .Select(b => new { b.BookId, b.SKU, b.SalePrice })
            .FirstOrDefaultAsync();

        if (book is null)
        {
            return NotFound();
        }

        if (!ModelState.IsValid || model.NewPrice is not decimal newPrice)
        {
            TempData["ErrorMessage"] = string.Join(" ", ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .DefaultIfEmpty("Giá mới không hợp lệ."));
            return RedirectToAction(nameof(Details), new { id = model.BookId });
        }

        newPrice = decimal.Round(newPrice, 0, MidpointRounding.AwayFromZero);

        if (book.SalePrice != model.CurrentPrice)
        {
            TempData["ErrorMessage"] =
                $"Giá của sách đã được người khác đổi thành {book.SalePrice.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"))} ₫. Vui lòng kiểm tra lại trước khi cập nhật.";
            return RedirectToAction(nameof(Details), new { id = model.BookId });
        }

        if (newPrice == book.SalePrice)
        {
            TempData["ErrorMessage"] = "Giá mới trùng với giá hiện tại.";
            return RedirectToAction(nameof(Details), new { id = model.BookId });
        }

        var now = DateTime.UtcNow;
        var note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim();

        await using var transaction = await _context.Database.BeginTransactionAsync();

        // Chỉ đổi khi giá vẫn là giá người dùng đang thấy (tránh ghi đè lẫn nhau).
        var updated = await _context.Books
            .Where(b => b.BookId == book.BookId && b.SalePrice == book.SalePrice)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(b => b.SalePrice, newPrice)
                .SetProperty(b => b.UpdatedAt, now));

        if (updated != 1)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Giá của sách vừa thay đổi. Vui lòng tải lại trang.";
            return RedirectToAction(nameof(Details), new { id = model.BookId });
        }

        _context.BookPriceHistories.Add(new BookPriceHistory
        {
            BookId = book.BookId,
            OldPrice = book.SalePrice,
            NewPrice = newPrice,
            Unit = InventoryService.DefaultSalesUnit,
            ChangedAt = now,
            ChangedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Note = note
        });
        _context.AuditLogs.Add(new AuditLog
        {
            UserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
            Action = "PriceChanged",
            EntityName = "Book",
            EntityId = book.SKU,
            OldValue = book.SalePrice.ToString("0"),
            NewValue = newPrice.ToString("0"),
            Reason = note,
            CreatedAt = now
        });
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        var culture = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
        TempData["SuccessMessage"] =
            $"Đã cập nhật giá {book.SKU}: {book.SalePrice.ToString("N0", culture)} ₫ → {newPrice.ToString("N0", culture)} ₫ / {InventoryService.DefaultSalesUnit}.";

        return RedirectToAction(nameof(Details), new { id = model.BookId });
    }

    // Chỉ Quản lý bán hàng được cập nhật giá bán.
    private bool CanUpdatePrice() => User.IsInRole("SalesManager");


    // Chỉ Administrator được thêm sách.
    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Create(long? categoryId)
    {
        var model = new BookCreateViewModel { ProductCategoryId = categoryId };
        model.CategoryOptions = await GetCategoryOptionsAsync();
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Create(BookCreateViewModel model)
    {
        var category = await ValidateCategoryAsync(model.ProductCategoryId);

        if (!ModelState.IsValid)
        {
            model.CategoryOptions = await GetCategoryOptionsAsync();
            return View(model);
        }

        var book = new Book
        {
            SKU = await GenerateNextSkuAsync(),
            ISBN = string.IsNullOrWhiteSpace(model.ISBN)
                ? null
                : model.ISBN.Trim(),
            BookTitle = model.BookTitle.Trim(),
            ProductCategoryId = category?.ProductCategoryId,
            // Giữ cột thể loại cũ đồng bộ với tên ngành hàng.
            CategoryName = category?.CategoryName,
            SalePrice = model.SalePrice,
            IsActive = model.IsActive,
            CreatedAt = DateTime.UtcNow
        };

        _context.Books.Add(book);
        // Ghi giá khởi tạo vào lịch sử giá.
        _context.BookPriceHistories.Add(new BookPriceHistory
        {
            Book = book,
            OldPrice = null,
            NewPrice = book.SalePrice,
            Unit = InventoryService.DefaultSalesUnit,
            ChangedAt = book.CreatedAt,
            ChangedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Note = "Giá khởi tạo"
        });
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu sách. Vui lòng kiểm tra dữ liệu và thử lại.");

            model.CategoryOptions = await GetCategoryOptionsAsync();
            return View(model);
        }

        TempData["SuccessMessage"] = "Đã thêm sách thành công.";

        return RedirectToAction(nameof(Index));
    }

    // Chỉ Administrator được sửa sách.
    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Edit(long id)
    {
        var book = await _context.Books.FindAsync(id);

        if (book == null)
        {
            return NotFound();
        }

        var model = new BookEditViewModel
        {
            BookId = book.BookId,
            ISBN = book.ISBN,
            BookTitle = book.BookTitle,
            ProductCategoryId = book.ProductCategoryId,
            SalePrice = book.SalePrice,
            IsActive = book.IsActive,
            CategoryOptions = await GetCategoryOptionsAsync()
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Edit(
        long id,
        BookEditViewModel model)
    {
        // Kiểm tra ID trên URL có khớp với ID trong dữ liệu gửi lên không.
        if (id != model.BookId)
        {
            return BadRequest();
        }

        // Tìm sách trong cơ sở dữ liệu.
        var book = await _context.Books.FindAsync(id);

        if (book == null)
        {
            return NotFound();
        }

        // Lưu SKU để hiển thị lại trên form nếu dữ liệu không hợp lệ.
        ViewData["SKU"] = book.SKU;

        var category = await ValidateCategoryAsync(model.ProductCategoryId);

        // Kiểm tra dữ liệu nhập vào.
        if (!ModelState.IsValid)
        {
            model.CategoryOptions = await GetCategoryOptionsAsync();
            return View(model);
        }

        // Cập nhật thông tin sách.
        // SKU không được thay đổi.
        book.ISBN = string.IsNullOrWhiteSpace(model.ISBN)
            ? null
            : model.ISBN.Trim();

        book.BookTitle = model.BookTitle.Trim();

        book.ProductCategoryId = category?.ProductCategoryId;
        book.CategoryName = category?.CategoryName;

        // Giá bán chỉ đổi qua thao tác "Cập nhật giá" để luôn ghi lịch sử giá.
        book.IsActive = model.IsActive;
        book.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(
                string.Empty,
                "Không thể cập nhật sách. Vui lòng kiểm tra dữ liệu và thử lại.");

            // Gán lại SKU trước khi hiển thị form lỗi.
            ViewData["SKU"] = book.SKU;

            model.CategoryOptions = await GetCategoryOptionsAsync();
            return View(model);
        }

        // Thông báo thành công và quay về danh sách sách.
        TempData["SuccessMessage"] = "Đã cập nhật sách thành công.";

        return RedirectToAction(nameof(Index));
    }
    private async Task<List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> GetCategoryOptionsAsync() =>
        ProductCategoryService.ToSelectList(await _categories.GetTreeAsync());

    // Ngành hàng không bắt buộc; nếu chọn thì phải tồn tại.
    private async Task<ProductCategory?> ValidateCategoryAsync(long? categoryId)
    {
        if (!categoryId.HasValue)
        {
            return null;
        }

        var category = await _context.ProductCategories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.ProductCategoryId == categoryId.Value);

        if (category is null)
        {
            ModelState.AddModelError(nameof(BookCreateViewModel.ProductCategoryId), "Ngành hàng không tồn tại.");
        }

        return category;
    }

    private async Task<string> GenerateNextSkuAsync()
    {
        var nextNumber = await _context.Database
            .NextValueAsync(SqlServerSequence.BookCode);

        return $"BK-{nextNumber:D6}";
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
