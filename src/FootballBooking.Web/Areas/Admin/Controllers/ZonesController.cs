using FootballBooking.Application.Fields;
using FootballBooking.Web.ViewModels.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FootballBooking.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Route("admin/zones")]
[Authorize(Policy = "OwnerOnly")]
public sealed class ZonesController(IFieldZoneService zones) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        PrepareViewData();
        return View(await zones.ListAsync(true, cancellationToken));
    }

    [HttpPost("save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(FieldZoneEditorCommand model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            PrepareViewData();
            ViewData["ErrorMessage"] = "Dữ liệu phân khu chưa hợp lệ. Vui lòng kiểm tra mã khu, tên khu và thứ tự hiển thị.";
            ViewData["FailedZoneForm"] = model;
            return View("Index", await zones.ListAsync(true, cancellationToken));
        }

        var result = await zones.SaveAsync(model, cancellationToken);
        if (!result.Succeeded)
        {
            PrepareViewData();
            ViewData["ErrorMessage"] = string.Join(" ", result.Errors);
            ViewData["FailedZoneForm"] = model;
            return View("Index", await zones.ListAsync(true, cancellationToken));
        }

        TempData["SuccessMessage"] = "Đã lưu phân khu.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:guid}/active")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(Guid id, bool enabled, CancellationToken cancellationToken)
    {
        var result = await zones.SetActiveAsync(id, enabled, cancellationToken);
        if (!result.Succeeded)
        {
            PrepareViewData();
            ViewData["ErrorMessage"] = string.Join(" ", result.Errors);
            ViewData["FailedZoneId"] = id;
            return View("Index", await zones.ListAsync(true, cancellationToken));
        }

        TempData["SuccessMessage"] = "Đã cập nhật trạng thái phân khu.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await zones.DeleteAsync(id, cancellationToken);
        if (!result.Succeeded)
        {
            PrepareViewData();
            ViewData["ErrorMessage"] = string.Join(" ", result.Errors);
            ViewData["FailedZoneId"] = id;
            return View("Index", await zones.ListAsync(true, cancellationToken));
        }

        TempData["SuccessMessage"] = "Đã xóa phân khu.";
        return RedirectToAction(nameof(Index));
    }

    private void PrepareViewData()
    {
        ViewData["Title"] = "Quản lý phân khu";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItemViewModel>
        {
            new("Quản trị", "/admin/dashboard"),
            new("Quản lý sân", "/admin/fields"),
            new("Phân khu")
        };
    }
}
