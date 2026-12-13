using BookSalesCore.Data;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Services.Catalog;

// Một nút trong cây ngành hàng, kèm đường dẫn đầy đủ "Cha / Con / Cháu".
public record CategoryNode(long Id, string Code, string Name, long? ParentId, string FullPath, int Depth);

// Cây ngành hàng. Bảng ngành hàng nhỏ nên nạp toàn bộ rồi xử lý trong bộ nhớ.
public class ProductCategoryService
{
    public const string PathSeparator = " / ";

    private readonly ApplicationDbContext _context;

    public ProductCategoryService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Dictionary<long, CategoryNode>> GetTreeAsync()
    {
        var rows = await _context.ProductCategories
            .AsNoTracking()
            .Select(c => new { c.ProductCategoryId, c.CategoryCode, c.CategoryName, c.ParentCategoryId })
            .ToListAsync();

        var byId = rows.ToDictionary(r => r.ProductCategoryId);
        var result = new Dictionary<long, CategoryNode>();

        foreach (var row in rows)
        {
            var names = new List<string>();
            var visited = new HashSet<long>();
            long? current = row.ProductCategoryId;

            // Đi ngược lên cha; visited chặn vòng lặp nếu dữ liệu bị lỗi.
            while (current.HasValue && byId.TryGetValue(current.Value, out var node) && visited.Add(node.ProductCategoryId))
            {
                names.Add(node.CategoryName);
                current = node.ParentCategoryId;
            }

            names.Reverse();
            result[row.ProductCategoryId] = new CategoryNode(
                row.ProductCategoryId,
                row.CategoryCode,
                row.CategoryName,
                row.ParentCategoryId,
                string.Join(PathSeparator, names),
                names.Count - 1);
        }

        return result;
    }

    // Id của ngành hàng và toàn bộ ngành hàng con cháu.
    public static HashSet<long> GetSelfAndDescendantIds(IReadOnlyDictionary<long, CategoryNode> tree, long categoryId)
    {
        var childrenByParent = tree.Values
            .Where(n => n.ParentId.HasValue)
            .ToLookup(n => n.ParentId!.Value, n => n.Id);

        var result = new HashSet<long>();
        var stack = new Stack<long>();
        stack.Push(categoryId);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            if (!result.Add(id))
            {
                continue;
            }

            foreach (var childId in childrenByParent[id])
            {
                stack.Push(childId);
            }
        }

        return result;
    }

    // Danh sách chọn ngành hàng, sắp theo đường dẫn đầy đủ. excludeIds: bỏ các nút không được chọn.
    public static List<SelectListItem> ToSelectList(
        IReadOnlyDictionary<long, CategoryNode> tree,
        IReadOnlySet<long>? excludeIds = null) =>
        tree.Values
            .Where(n => excludeIds is null || !excludeIds.Contains(n.Id))
            .OrderBy(n => n.FullPath, StringComparer.CurrentCultureIgnoreCase)
            .Select(n => new SelectListItem($"{n.FullPath} ({n.Code})", n.Id.ToString()))
            .ToList();
}
