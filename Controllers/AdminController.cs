using System.Security.Claims;
using BookSalesCore.Data;
using BookSalesCore.Models.Entities;
using BookSalesCore.Services;
using BookSalesCore.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookSalesCore.Controllers;

[Authorize(Roles = "Administrator")]
public class AdminController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly AppSettingsService _settings;

    public AdminController(ApplicationDbContext context, AppSettingsService settings)
    {
        _context = context;
        _settings = settings;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        ViewBag.UserCount = await _context.AppUsers.CountAsync();
        ViewBag.ActiveBookCount = await _context.Books.CountAsync(book => book.IsActive);
        ViewBag.CustomerCount = await _context.Customers.CountAsync(customer => customer.IsActive && customer.IsCustomer);
        ViewBag.OpenOrderCount = await _context.SalesOrders.Where(order => order.OrderType == BookSalesCore.Models.Entities.SalesOrder.TypeSale).CountAsync(
            order => order.Status == "Draft" || order.Status == "Sent");

        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Settings()
    {
        return View(new SystemSettingsViewModel
        {
            AutoCompleteSalesIssue = await _settings.GetAutoCompleteSalesIssueAsync()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(SystemSettingsViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.AutoCompleteSalesIssue = await _settings.GetAutoCompleteSalesIssueAsync();
            ModelState.Clear();
            ModelState.AddModelError(
                string.Empty,
                "Dữ liệu cấu hình không hợp lệ. Cấu hình hiện tại chưa thay đổi.");
            return View(model);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var now = DateTime.UtcNow;

        var oldValue = await _settings.SetAutoCompleteSalesIssueAsync(
            model.AutoCompleteSalesIssue, userId, now);

        if (oldValue != model.AutoCompleteSalesIssue)
        {
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "Updated",
                EntityName = "AppSetting",
                EntityId = AppSettingsService.AutoCompleteSalesIssueKey,
                OldValue = oldValue ? "true" : "false",
                NewValue = model.AutoCompleteSalesIssue ? "true" : "false",
                CreatedAt = now
            });
        }

        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = "Đã lưu cấu hình hệ thống.";
        return RedirectToAction(nameof(Settings));
    }
}
