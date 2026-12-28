using System.Security.Claims;
using FootballBooking.Application.Common.Formatting;
using FootballBooking.Application.Common.Time;
using FootballBooking.Application.Fields;
using FootballBooking.Domain.Fields;
using FootballBooking.Web.Areas.Admin.ViewModels;
using FootballBooking.Web.ViewModels.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FootballBooking.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Route("admin/fields")]
[Authorize(Policy = "CanManageCatalog")]
public sealed class FieldsController(
    IFieldService fieldService,
    IFieldZoneService? zoneService = null,
    ISystemClock? clock = null) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Quản lý sân";
        ViewData["Breadcrumbs"] = new List<BreadcrumbItemViewModel>
        {
            new("Quản trị", "/admin/dashboard"),
            new("Quản lý sân")
        };

        var fields = await fieldService.ListAdminFieldsAsync(cancellationToken);
        ViewData["Zones"] = zoneService is null ? Array.Empty<FieldZoneDto>() : await zoneService.ListAsync(true, cancellationToken);
        return View(fields);
    }

    [HttpGet("create")]
    public async Task<IActionResult> Create(CancellationToken cancellationToken = default)
    {
        PrepareEditView("Thêm sân mới");
        await PopulateZoneOptionsAsync(cancellationToken);
        return View("Edit", FieldFormViewModel.CreateDefault(BusinessToday()));
    }

    [HttpPost("create")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(FieldFormViewModel model, CancellationToken cancellationToken)
    {
        PrepareEditView("Thêm sân mới");
        await PopulateZoneOptionsAsync(cancellationToken);
        NormalizeAndValidateTimeInputs(model);

        if (!ModelState.IsValid)
        {
            return View("Edit", model);
        }

        var result = await fieldService.CreateFieldAsync(model.ToCommand(), cancellationToken);
        if (!result.Succeeded)
        {
            AddErrors(result.Errors);
            return View("Edit", model);
        }

        TempData["SuccessMessage"] = "Đã thêm sân mới.";
        return RedirectToAction(nameof(Details), new { id = result.FieldId });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var field = await fieldService.GetFieldDetailByIdAsync(id, cancellationToken);
        if (field is null)
        {
            return NotFound();
        }

        ViewData["Title"] = field.Name;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItemViewModel>
        {
            new("Quản trị", "/admin/dashboard"),
            new("Quản lý sân", "/admin/fields"),
            new(field.Name)
        };

        ViewData["BlockForm"] = new FieldBlockFormViewModel
        {
            FieldId = id,
            BlockDateText = VietnameseDisplay.Date(BusinessToday()),
            StartMinute = 1080,
            EndMinute = 1200,
            StartTimeText = "18:00",
            EndTimeText = "20:00"
        };
        return View(field);
    }

    [HttpGet("{id:guid}/edit")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var field = await fieldService.GetFieldDetailByIdAsync(id, cancellationToken);
        if (field is null)
        {
            return NotFound();
        }

        PrepareEditView($"Cập nhật {field.Name}");
        await PopulateZoneOptionsAsync(cancellationToken);
        return View(FieldFormViewModel.FromDetail(field));
    }

    [HttpPost("{id:guid}/edit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, FieldFormViewModel model, CancellationToken cancellationToken)
    {
        model.Id = id;
        PrepareEditView($"Cập nhật {model.Name}");
        await PopulateZoneOptionsAsync(cancellationToken);
        NormalizeAndValidateTimeInputs(model);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await fieldService.UpdateFieldAsync(id, model.ToCommand(), cancellationToken);
        if (!result.Succeeded)
        {
            AddErrors(result.Errors);
            return View(model);
        }

        TempData["SuccessMessage"] = "Đã cập nhật thông tin sân.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("{id:guid}/blocks")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddBlock(Guid id, FieldBlockFormViewModel model, CancellationToken cancellationToken)
    {
        var field = await fieldService.GetFieldDetailByIdAsync(id, cancellationToken);
        if (field is null) return NotFound();

        model.FieldId = id;
        var blockDate = model.ParseBlockDate();
        if (blockDate is null)
        {
            ModelState.AddModelError(nameof(model.BlockDateText), "Ngày khóa sân cần nhập theo định dạng dd/MM/yyyy.");
        }

        int startMinute = model.StartMinute;
        int endMinute = model.EndMinute;
        if (!string.IsNullOrWhiteSpace(model.StartTimeText))
        {
            var parsedStart = VietnameseDisplay.ParseMinute(model.StartTimeText);
            if (parsedStart is null)
                ModelState.AddModelError(nameof(model.StartTimeText), "Giờ bắt đầu phải theo định dạng HH:mm (00:00 – 24:00).");
            else
                startMinute = parsedStart.Value;
        }
        if (!string.IsNullOrWhiteSpace(model.EndTimeText))
        {
            var parsedEnd = VietnameseDisplay.ParseMinute(model.EndTimeText);
            if (parsedEnd is null)
                ModelState.AddModelError(nameof(model.EndTimeText), "Giờ kết thúc phải theo định dạng HH:mm (00:00 – 24:00).");
            else
                endMinute = parsedEnd.Value;
        }

        if (endMinute <= startMinute)
        {
            ModelState.AddModelError(nameof(model.EndTimeText), "Giờ kết thúc phải lớn hơn giờ bắt đầu.");
        }

        model.StartMinute = startMinute;
        model.EndMinute = endMinute;

        if (!ModelState.IsValid || blockDate is null)
        {
            ViewData["Title"] = field.Name;
            ViewData["Breadcrumbs"] = new List<BreadcrumbItemViewModel>
            {
                new("Quản trị", "/admin/dashboard"),
                new("Quản lý sân", "/admin/fields"),
                new(field.Name)
            };
            ViewData["BlockForm"] = model;
            ViewData["BlockFormErrors"] = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Where(m => !string.IsNullOrWhiteSpace(m)).ToArray();
            return View(nameof(Details), field);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userId, out var ownerUserId))
        {
            return Forbid();
        }

        var result = await fieldService.AddBlockAsync(
            new FieldBlockCommand(id, blockDate.Value, startMinute, endMinute, model.BlockType, model.Reason, ownerUserId),
            cancellationToken);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", result.Errors);
        }
        else
        {
            TempData["SuccessMessage"] = "Đã thêm lịch khóa sân.";
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    private void NormalizeAndValidateTimeInputs(FieldFormViewModel model)
    {
        for (var i = 0; i < model.OperatingHours.Count; i++)
        {
            var hour = model.OperatingHours[i];
            if (hour.IsClosed)
            {
                hour.OpenTimeText = hour.OpenMinute is null ? hour.OpenTimeText : VietnameseDisplay.Minute(hour.OpenMinute.Value);
                hour.CloseTimeText = hour.CloseMinute is null ? hour.CloseTimeText : VietnameseDisplay.Minute(hour.CloseMinute.Value);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(hour.OpenTimeText))
            {
                var parsed = VietnameseDisplay.ParseMinute(hour.OpenTimeText);
                if (parsed is null)
                    ModelState.AddModelError($"OperatingHours[{i}].OpenTimeText", "Giờ mở cửa phải theo định dạng HH:mm (00:00 – 24:00).");
                else
                    hour.OpenMinute = parsed.Value;
            }
            else if (hour.OpenMinute is not null)
            {
                hour.OpenTimeText = VietnameseDisplay.Minute(hour.OpenMinute.Value);
            }

            if (!string.IsNullOrWhiteSpace(hour.CloseTimeText))
            {
                var parsed = VietnameseDisplay.ParseMinute(hour.CloseTimeText);
                if (parsed is null)
                    ModelState.AddModelError($"OperatingHours[{i}].CloseTimeText", "Giờ đóng cửa phải theo định dạng HH:mm (00:00 – 24:00).");
                else
                    hour.CloseMinute = parsed.Value;
            }
            else if (hour.CloseMinute is not null)
            {
                hour.CloseTimeText = VietnameseDisplay.Minute(hour.CloseMinute.Value);
            }

            if (hour.OpenMinute is not null && hour.CloseMinute is not null && hour.CloseMinute <= hour.OpenMinute)
            {
                ModelState.AddModelError($"OperatingHours[{i}].CloseTimeText", "Giờ đóng cửa phải sau giờ mở cửa.");
            }
        }

        for (var i = 0; i < model.PricingRules.Count; i++)
        {
            var rule = model.PricingRules[i];
            if (!string.IsNullOrWhiteSpace(rule.StartTimeText))
            {
                var parsed = VietnameseDisplay.ParseMinute(rule.StartTimeText);
                if (parsed is null)
                    ModelState.AddModelError($"PricingRules[{i}].StartTimeText", "Giờ bắt đầu bảng giá phải theo định dạng HH:mm (00:00 – 24:00).");
                else
                    rule.StartMinute = parsed.Value;
            }
            else
            {
                rule.StartTimeText = VietnameseDisplay.Minute(rule.StartMinute);
            }

            if (!string.IsNullOrWhiteSpace(rule.EndTimeText))
            {
                var parsed = VietnameseDisplay.ParseMinute(rule.EndTimeText);
                if (parsed is null)
                    ModelState.AddModelError($"PricingRules[{i}].EndTimeText", "Giờ kết thúc bảng giá phải theo định dạng HH:mm (00:00 – 24:00).");
                else
                    rule.EndMinute = parsed.Value;
            }
            else
            {
                rule.EndTimeText = VietnameseDisplay.Minute(rule.EndMinute);
            }

            if (rule.EndMinute <= rule.StartMinute)
            {
                ModelState.AddModelError($"PricingRules[{i}].EndTimeText", "Giờ kết thúc bảng giá phải sau giờ bắt đầu.");
            }
        }
    }

    private DateOnly BusinessToday() => VietnameseDisplay.BusinessDate(clock?.UtcNow ?? DateTimeOffset.UtcNow);

    private async Task PopulateZoneOptionsAsync(CancellationToken cancellationToken)
    {
        ViewData["Zones"] = zoneService is null ? Array.Empty<FieldZoneDto>() : await zoneService.ListAsync(true, cancellationToken);
    }

    private void PrepareEditView(string title)
    {
        ViewData["Title"] = title;
        ViewData["Breadcrumbs"] = new List<BreadcrumbItemViewModel>
        {
            new("Quản trị", "/admin/dashboard"),
            new("Quản lý sân", "/admin/fields"),
            new(title)
        };
    }

    private void AddErrors(IEnumerable<string> errors)
    {
        foreach (var error in errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }
    }
}
