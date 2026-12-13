using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using BookSalesCore.Services;
using BookSalesCore.Services.Catalog;
using BookSalesCore.ViewModels.ProductCategories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Controllers;

// Quản lý ngành hàng (dạng cây). Mọi vai trò được xem; chỉ quản trị viên được thêm/sửa/xóa,
// giống quyền quản lý danh mục sách.
[Authorize(Roles = "Administrator,SalesManager,SalesStaff")]
public class ProductCategoriesController : Controller
{
    private const string ManageRoles = "Administrator";

    private readonly ApplicationDbContext _context;
    private readonly ProductCategoryService _categories;

    public ProductCategoriesController(ApplicationDbContext context, ProductCategoryService categories)
    {
        _context = context;
        _categories = categories;
    }

    public async Task<IActionResult> Index(string? searchTerm)
    {
        var tree = await _categories.GetTreeAsync();
        var productCounts = await GetRolledUpProductCountsAsync(tree);

        IEnumerable<CategoryNode> nodes = tree.Values;
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            nodes = nodes.Where(n =>
                n.Code.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
                n.FullPath.Contains(term, StringComparison.CurrentCultureIgnoreCase));
        }

        var items = nodes
            .OrderBy(n => n.FullPath, StringComparer.CurrentCultureIgnoreCase)
            .Select(n => new ProductCategoryListItemViewModel
            {
                ProductCategoryId = n.Id,
                CategoryCode = n.Code,
                CategoryName = n.Name,
                FullPath = n.FullPath,
                ParentFullPath = n.ParentId.HasValue && tree.TryGetValue(n.ParentId.Value, out var parent)
                    ? parent.FullPath
                    : null,
                Depth = n.Depth,
                ProductCount = productCounts.GetValueOrDefault(n.Id)
            })
            .ToList();

        return View(new ProductCategoryListViewModel
        {
            SearchTerm = searchTerm,
            TotalItems = items.Count,
            Categories = items
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(long id)
    {
        var category = await _context.ProductCategories
            .AsNoTracking()
            .Where(c => c.ProductCategoryId == id)
            .Select(c => new
            {
                c.ProductCategoryId,
                c.CategoryCode,
                c.CategoryName,
                c.ParentCategoryId,
                c.CreatedAt,
                c.UpdatedAt,
                Children = c.Children
                    .OrderBy(ch => ch.CategoryName)
                    .Select(ch => new ProductCategoryChildViewModel
                    {
                        ProductCategoryId = ch.ProductCategoryId,
                        CategoryCode = ch.CategoryCode,
                        CategoryName = ch.CategoryName
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync();

        if (category is null)
        {
            return NotFound();
        }

        var tree = await _categories.GetTreeAsync();
        var ids = ProductCategoryService.GetSelfAndDescendantIds(tree, id);

        return View(new ProductCategoryDetailsViewModel
        {
            ProductCategoryId = category.ProductCategoryId,
            CategoryCode = category.CategoryCode,
            CategoryName = category.CategoryName,
            FullPath = tree[id].FullPath,
            ParentCategoryId = category.ParentCategoryId,
            ParentFullPath = category.ParentCategoryId.HasValue
                ? tree.GetValueOrDefault(category.ParentCategoryId.Value)?.FullPath
                : null,
            CreatedAt = VietnamTime.FromUtc(category.CreatedAt),
            UpdatedAt = category.UpdatedAt.HasValue ? VietnamTime.FromUtc(category.UpdatedAt.Value) : null,
            ProductCount = await _context.Books.CountAsync(b =>
                b.ProductCategoryId.HasValue && ids.Contains(b.ProductCategoryId.Value)),
            DirectProductCount = await _context.Books.CountAsync(b => b.ProductCategoryId == id),
            Children = category.Children
        });
    }

    [Authorize(Roles = ManageRoles)]
    public async Task<IActionResult> Create(long? parentId)
    {
        var model = new ProductCategoryFormViewModel { ParentCategoryId = parentId };
        await PopulateParentOptionsAsync(model);
        return View("Form", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = ManageRoles)]
    public async Task<IActionResult> Create(ProductCategoryFormViewModel model)
    {
        model.ProductCategoryId = null;
        await ValidateAsync(model);

        if (!ModelState.IsValid)
        {
            await PopulateParentOptionsAsync(model);
            return View("Form", model);
        }

        var category = new ProductCategory
        {
            CategoryCode = NormalizeCode(model.CategoryCode),
            CategoryName = model.CategoryName.Trim(),
            ParentCategoryId = model.ParentCategoryId,
            CreatedAt = DateTime.UtcNow
        };
        _context.ProductCategories.Add(category);

        if (!await TrySaveAsync(model))
        {
            await PopulateParentOptionsAsync(model);
            return View("Form", model);
        }

        TempData["SuccessMessage"] = $"Đã thêm ngành hàng {category.CategoryCode}.";
        return RedirectToAction(nameof(Details), new { id = category.ProductCategoryId });
    }

    [Authorize(Roles = ManageRoles)]
    public async Task<IActionResult> Edit(long id)
    {
        var category = await _context.ProductCategories.AsNoTracking()
            .FirstOrDefaultAsync(c => c.ProductCategoryId == id);
        if (category is null)
        {
            return NotFound();
        }

        var model = new ProductCategoryFormViewModel
        {
            ProductCategoryId = category.ProductCategoryId,
            CategoryCode = category.CategoryCode,
            CategoryName = category.CategoryName,
            ParentCategoryId = category.ParentCategoryId
        };
        await PopulateParentOptionsAsync(model);
        return View("Form", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = ManageRoles)]
    public async Task<IActionResult> Edit(long id, ProductCategoryFormViewModel model)
    {
        if (model.ProductCategoryId != id)
        {
            return BadRequest();
        }

        var category = await _context.ProductCategories.FirstOrDefaultAsync(c => c.ProductCategoryId == id);
        if (category is null)
        {
            return NotFound();
        }

        await ValidateAsync(model);

        if (!ModelState.IsValid)
        {
            await PopulateParentOptionsAsync(model);
            return View("Form", model);
        }

        category.CategoryCode = NormalizeCode(model.CategoryCode);
        category.CategoryName = model.CategoryName.Trim();
        category.ParentCategoryId = model.ParentCategoryId;
        category.UpdatedAt = DateTime.UtcNow;

        if (!await TrySaveAsync(model))
        {
            await PopulateParentOptionsAsync(model);
            return View("Form", model);
        }

        TempData["SuccessMessage"] = $"Đã cập nhật ngành hàng {category.CategoryCode}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Chỉ xóa được ngành hàng không có ngành hàng con và không có sản phẩm.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = ManageRoles)]
    public async Task<IActionResult> Delete(long id)
    {
        var category = await _context.ProductCategories.FirstOrDefaultAsync(c => c.ProductCategoryId == id);
        if (category is null)
        {
            return NotFound();
        }

        if (await _context.ProductCategories.AnyAsync(c => c.ParentCategoryId == id))
        {
            TempData["ErrorMessage"] = "Không thể xóa ngành hàng đang có ngành hàng con.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (await _context.Books.AnyAsync(b => b.ProductCategoryId == id))
        {
            TempData["ErrorMessage"] = "Không thể xóa ngành hàng đang có sản phẩm. Hãy chuyển sản phẩm sang ngành hàng khác trước.";
            return RedirectToAction(nameof(Details), new { id });
        }

        _context.ProductCategories.Remove(category);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            TempData["ErrorMessage"] = "Không thể xóa ngành hàng. Vui lòng thử lại.";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["SuccessMessage"] = $"Đã xóa ngành hàng {category.CategoryCode}.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidateAsync(ProductCategoryFormViewModel model)
    {
        var code = NormalizeCode(model.CategoryCode);
        if (!string.IsNullOrEmpty(code) &&
            await _context.ProductCategories.AnyAsync(c =>
                c.CategoryCode == code && c.ProductCategoryId != model.ProductCategoryId))
        {
            ModelState.AddModelError(nameof(model.CategoryCode), "Mã ngành hàng đã tồn tại.");
        }

        if (!model.ParentCategoryId.HasValue)
        {
            return;
        }

        var tree = await _categories.GetTreeAsync();
        if (!tree.ContainsKey(model.ParentCategoryId.Value))
        {
            ModelState.AddModelError(nameof(model.ParentCategoryId), "Ngành hàng cấp cha không tồn tại.");
        }
        else if (model.ProductCategoryId.HasValue &&
                 ProductCategoryService.GetSelfAndDescendantIds(tree, model.ProductCategoryId.Value)
                     .Contains(model.ParentCategoryId.Value))
        {
            // Không được chọn chính nó hoặc ngành hàng con cháu làm cha (tạo vòng lặp).
            ModelState.AddModelError(
                nameof(model.ParentCategoryId),
                "Không thể chọn chính ngành hàng này hoặc ngành hàng con của nó làm ngành hàng cấp cha.");
        }
    }

    private async Task<bool> TrySaveAsync(ProductCategoryFormViewModel model)
    {
        try
        {
            await _context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(string.Empty, "Không thể lưu ngành hàng. Mã ngành hàng có thể đã tồn tại.");
            return false;
        }
    }

    private async Task PopulateParentOptionsAsync(ProductCategoryFormViewModel model)
    {
        var tree = await _categories.GetTreeAsync();
        var exclude = model.ProductCategoryId.HasValue
            ? ProductCategoryService.GetSelfAndDescendantIds(tree, model.ProductCategoryId.Value)
            : null;
        model.ParentOptions = ProductCategoryService.ToSelectList(tree, exclude);
    }

    // Số sản phẩm của mỗi ngành hàng, cộng dồn cả ngành hàng con cháu.
    private async Task<Dictionary<long, int>> GetRolledUpProductCountsAsync(
        IReadOnlyDictionary<long, CategoryNode> tree)
    {
        var direct = await _context.Books
            .AsNoTracking()
            .Where(b => b.ProductCategoryId.HasValue)
            .GroupBy(b => b.ProductCategoryId!.Value)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryId, x => x.Count);

        var result = new Dictionary<long, int>();
        foreach (var (categoryId, count) in direct)
        {
            // Cộng số sản phẩm vào ngành hàng và mọi ngành hàng tổ tiên.
            var visited = new HashSet<long>();
            long? current = categoryId;
            while (current.HasValue && tree.TryGetValue(current.Value, out var node) && visited.Add(node.Id))
            {
                result[node.Id] = result.GetValueOrDefault(node.Id) + count;
                current = node.ParentId;
            }
        }

        return result;
    }

    private static string NormalizeCode(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();
}
