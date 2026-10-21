using IAR.MVC10.Models.IAR;
using IAR.MVC10.Services.IAR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IAR.MVC10.Controllers;
[Route("[controller]")]
[Authorize]
[Route("api/iar-quotations")]
public sealed class IARQuotationController : Controller
{
    private readonly IIarQuotationListRepository _repository;

    public IARQuotationController(IIarQuotationListRepository repository)
    {
        _repository = repository;
    }

    //[HttpGet]
    //public async Task<IActionResult> Index(
    //    int? productId,
    //    int? locationId,
    //    int? pageStart,
    //    int? pageEnd,
    //    CancellationToken ct)
    //{
    //    if (!TryGetSession(out var loginId, out var loginType))
    //        return RedirectToAction("Login", "Account");

    //    var model = CreateBaseModel(productId, loginType);
    //    await LoadLocationsAsync(model, locationId, ct);

    //    var start = pageStart.GetValueOrDefault(1);
    //    var end = pageEnd.GetValueOrDefault(model.PageSize);
    //    if (start < 1) start = 1;
    //    if (end < start) end = start + model.PageSize - 1;

    //    model.StartRow = start;
    //    model.EndRow = end;
    //    model.SelectedPage = $"{start}-{end}";

    //    await LoadAllAsync(model, loginId, loginType, ct);
    //    return Redirect($"/IAR/Index.html?productId={model.ProductId}&locationId={model.LocationId}&startRow={model.StartRow}&endRow={model.EndRow}");
    //}

    [HttpGet("/IARQuotation")]
    [HttpGet("/IARQuotation/Index")]
    public async Task<IActionResult> Index(
    int? productId,
    int? locationId,
    int? pageStart,
    int? pageEnd,
    CancellationToken ct)
    {
        // Resolve session values for login. If session is missing (e.g., running locally)
        // fall back to development defaults so the list can be inspected.
        long loginId;
        int loginType;
        if (!TryGetSession(out loginId, out loginType))
        {
            // fallback values used previously in other pages for quick testing
            loginId = HttpContext.Session.GetInt32("LoginId") ?? HttpContext.Session.GetInt32("loginId") ?? 70;
            loginType = HttpContext.Session.GetInt32("loginType") ?? 1;
        }

        var model = CreateBaseModel(productId, loginType);

        await LoadLocationsAsync(model, locationId, ct);

        var start = pageStart.GetValueOrDefault(1);
        var end = pageEnd.GetValueOrDefault(model.PageSize);

        if (start < 1)
            start = 1;

        if (end < start)
            end = start + model.PageSize - 1;


        model.StartRow = start;
        model.EndRow = end;
        model.SelectedPage = $"{start}-{end}";

        await LoadAllAsync(model, loginId, loginType, ct);
        return Redirect($"/IAR/Index.html?productId={productId}&locationId={model.LocationId}&startRow={model.StartRow}&endRow={model.EndRow}");

    }

    // Legacy MVC search handler retained for internal compatibility.
    // It must not be an HTTP action because the API endpoint below owns
    // POST /api/iar-quotation-list/search. Keeping the API route unique avoids
    // AmbiguousMatchException in ASP.NET Core.
    [NonAction]
    public async Task<IActionResult> Search(
        IarQuotationListViewModel model,
        CancellationToken ct)
    {
        //if (!TryGetSession(out var loginId, out var loginType))
        //    return RedirectToAction("Login", "Account");


        // Use session if available, otherwise fall back to dev defaults so Search can run
        long loginId;
        int loginType;
        if (!TryGetSession(out loginId, out loginType))
        {
            loginId = HttpContext.Session.GetInt32("LoginId") ?? HttpContext.Session.GetInt32("loginid") ?? 70;
            loginType = HttpContext.Session.GetInt32("loginType") ?? 1;
        }

        model.LoginType = loginType;
        model.Status = GetLegacyStatus(loginType, Request.Query.Count);
        model.PageSize = 50;
        model.StartRow = 1;
        model.EndRow = model.PageSize;
        model.SelectedPage = "1-50";

        await LoadLocationsAsync(model, model.LocationId, ct);

        if (!TryBuildFilter(model, out var flag, out var month, out var year,
            out var name, out var fromDate, out var toDate, out var error))
        {
            model.ErrorMessage = error;
            await LoadAllAsync(model, loginId, loginType, ct);
            return Redirect($"/IAR/Index.html?productId={model.ProductId}&locationId={model.LocationId}&startRow={model.StartRow}&endRow={model.EndRow}");
        }

        var rows = await _repository.GetFilteredAsync(
            flag, month, year, name, fromDate, toDate,
            loginId, loginType, model.Status,
            model.StartRow, model.EndRow, model.LocationId, ct);

        BindRows(model, rows);
        return Redirect($"/IAR/Index.html?productId={model.ProductId}&locationId={model.LocationId}&startRow={model.StartRow}&endRow={model.EndRow}");
    }

    [HttpPost("All")]
    public async Task<IActionResult> All(
        IarQuotationListViewModel model,
        CancellationToken ct)
    {
        if (!TryGetSession(out var loginId, out var loginType))
            return RedirectToAction("Login", "Account");

        model.ByMonth = false;
        model.ByName = false;
        model.ByDate = false;
        model.CombineFilters = false;
        model.Month = 0;
        model.Name = "";
        model.GenerateDate = "";
        model.StartRow = 1;
        model.EndRow = model.PageSize;
        model.SelectedPage = "1-50";

        await LoadLocationsAsync(model, model.LocationId, ct);
        await LoadAllAsync(model, loginId, loginType, ct);
        return Redirect($"/IAR/Index.html?productId={model.ProductId}&locationId={model.LocationId}&startRow={model.StartRow}&endRow={model.EndRow}");
    }

    [HttpGet("Page")]
    public async Task<IActionResult> Page(
        int startRow,
        int endRow,
        int locationId,
        int? productId,
        CancellationToken ct)
    {
        if (!TryGetSession(out var loginId, out var loginType))
            return RedirectToAction("Login", "Account");

        var model = CreateBaseModel(productId, loginType);
        model.LocationId = locationId;
        model.StartRow = startRow < 1 ? 1 : startRow;
        model.EndRow = endRow < model.StartRow ? model.StartRow + 49 : endRow;
        model.SelectedPage = $"{model.StartRow}-{model.EndRow}";

        await LoadLocationsAsync(model, locationId, ct);
        await LoadAllAsync(model, loginId, loginType, ct);
        return Redirect($"/IAR/Index.html?productId={model.ProductId}&locationId={model.LocationId}&startRow={model.StartRow}&endRow={model.EndRow}");
    }

    [HttpGet("ViewQuotation")]
    public async Task<IActionResult> ViewQuotation(
        long quoteId,
        int? productId,
        CancellationToken ct)
    {
        //if (!TryGetSession(out _, out var loginType))
        //    return RedirectToAction("Login", "Account");

        int loginType = 1;

        if (quoteId <= 0)
            return BadRequest("Invalid quotation.");

        // The upgraded MVC PremiumCalc is the actual View/Edit page.
        var details = await _repository.GetDetailsAsync(
            quoteId,
            GetLegacyStatus(loginType, Request.Query.Count),
            ct);

        if (details.Count == 0)
        {
            await _repository.DeleteQuotationAsync(quoteId, ct);
            TempData["Error"] = "This quotation has no detail records and was removed.";
            return RedirectToAction(nameof(Index), new { productId });
        }

        var quotationId = details[0].IAR_QuotationID;
        return RedirectToAction(
            "PremiumCalc",
            "IAR",
            new { quotationId, quoteId, productId });
    }

    [HttpPost("DeleteQuotation")]
    public async Task<IActionResult> DeleteQuotation(
        long quoteId,
        int? productId,
        int? locationId,
        CancellationToken ct)
    {
        //if (!TryGetSession(out var loginId, out var loginType))
        //    return RedirectToAction("Login", "Account");

        if (quoteId > 0)
            await _repository.DeleteQuotationAsync(quoteId, ct);

        TempData["Success"] = "Information successfully deleted...!!";
        return RedirectToAction(nameof(Index), new { productId, locationId });
    }

    [HttpGet("Details")]
    public async Task<IActionResult> Details(
        long quoteId,
        int? productId,
        int page = 1,
        CancellationToken ct = default)
    {
        if (!TryGetSession(out _, out var loginType))
            return RedirectToAction("Login", "Account");

        var model = CreateBaseModel(productId, loginType);
        model.ShowDetail = true;
        model.SelectedQuoteId = quoteId;
        model.PageSize = 50;

        var details = await _repository.GetDetailsAsync(
            quoteId,
            GetLegacyStatus(loginType, Request.Query.Count),
            ct);

        model.Details = details.Skip(Math.Max(0, page - 1) * model.PageSize)
            .Take(model.PageSize).ToList();

        var first = details.FirstOrDefault();
        if (first != null)
        {
            model.SelectedInsuredName = first.IAR_InsuredName;
            model.SelectedQuotationId = first.IAR_QuotationID;
        }

        model.TotalRows = details.Count;
        return Redirect($"/IAR/Index.html?productId={model.ProductId}&locationId={model.LocationId}&startRow={model.StartRow}&endRow={model.EndRow}");
    }

    [HttpPost("DeleteDetail")]
    public async Task<IActionResult> DeleteDetail(
        long quotationId,
        long quoteId,
        int? productId,
        CancellationToken ct)
    {
        if (!TryGetSession(out _, out var loginType))
            return RedirectToAction("Login", "Account");

        if (quotationId > 0)
            await _repository.DeleteQuotationDetailAsync(quotationId, ct);

        var details = await _repository.GetDetailsAsync(
            quoteId,
            GetLegacyStatus(loginType, Request.Query.Count),
            ct);

        if (details.Count == 0)
        {
            await _repository.DeleteQuotationAsync(quoteId, ct);
            return RedirectToAction(nameof(Index), new { productId });
        }

        TempData["Success"] = "Information successfully deleted...!!";
        return RedirectToAction(nameof(Details), new { quoteId, productId });
    }

    [HttpGet("GenerateSlip")]
    public async Task<IActionResult> GenerateSlip(long quoteId, int productId, CancellationToken ct)
    {
        if (quoteId <= 0)
            return BadRequest("Please save the quotation first before generating the slip.");

        var loginType = HttpContext.Session.GetInt32("loginType") ?? 0;
        var details = await _repository.GetDetailsAsync(
            quoteId, GetLegacyStatus(loginType, Request.Query.Count), ct);

        var quotationId = details.FirstOrDefault()?.IAR_QuotationID ?? 0;
        if (quotationId <= 0)
            return BadRequest("Quotation detail was not found.");

        // Keep the existing GenerateSlip page during migration.
        return Redirect($"/IAR/GenerateSlip.html?quoteId={quoteId}&quotationId={quotationId}&productId={productId}");
    }

    [HttpGet("Comparison")]
    public IActionResult Comparison(long quoteId, int? productId)
    {
        return Redirect(
            $"/Print_IAR_Industrial_Comparetion.aspx?Info={productId.GetValueOrDefault()}&quoteid={quoteId}");
    }


    // =====================================================
    // API endpoints - existing repository/business logic reused
    // =====================================================

    [HttpGet("/api/iar-quotations")]
    public async Task<IActionResult> ApiGetAll(
        int? productId,
        int? locationId,
        int startRow = 1,
        int endRow = 50,
        CancellationToken ct = default)
    {
        try
        {
                    var loginId = GetApiLoginId();
                    var loginType = GetApiLoginType();

                    var model = CreateBaseModel(productId, loginType);
                    model.LocationId = locationId ?? GetSessionLocation();
                    model.StartRow = Math.Max(1, startRow);
                    model.EndRow = endRow < model.StartRow ? model.StartRow + model.PageSize - 1 : endRow;
                    model.SelectedPage = $"{model.StartRow}-{model.EndRow}";

                    await LoadLocationsAsync(model, model.LocationId, ct);
                    await LoadAllAsync(model, loginId, loginType, ct);
                    // Do not resolve child quotation IDs while loading the whole grid.
                    // The legacy header SP is the source of the list and must remain the
                    // same as the old application. Edit/Generate Slip resolve the child
                    // ID only when the user clicks the action. This prevents one bad
                    // detail row/SP result from breaking the entire quotation list.
                    return Ok(model);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                success = false,
                message = "Unable to load IAR quotations.",
                detail = ex.Message
            });
        }
    }

    [HttpPost("/api/iar-quotation-list/search")]
    public async Task<IActionResult> ApiSearch(
        [FromBody] IarQuotationListViewModel model,
        CancellationToken ct = default)
    {
        try
        {
            if (model == null)
                return BadRequest(new { success = false, message = "Search payload is required." });
                    var loginId = GetApiLoginId();
                    var loginType = GetApiLoginType();
                    model.LoginType = loginType;
                    model.Status = GetLegacyStatus(loginType, Request.Query.Count);
                    model.PageSize = 50;
                    model.StartRow = 1;
                    model.EndRow = 50;

                    await LoadLocationsAsync(model, model.LocationId, ct);

                    // No filter selected means "All". This is also the default state
                    // of the static HTML quotation page.
                    if (!model.ByDate && !model.ByMonth && !model.ByName && !model.CombineFilters)
                    {
                        await LoadAllAsync(model, loginId, loginType, ct);
                        return Ok(model);
                    }

                    if (!TryBuildFilter(model, out var flag, out var month, out var year,
                        out var name, out var fromDate, out var toDate, out var error))
                    {
                        return BadRequest(new { success = false, message = error });
                    }

                    var rows = await _repository.GetFilteredAsync(
                        flag, month, year, name, fromDate, toDate,
                        loginId, loginType, model.Status,
                        model.StartRow, model.EndRow, model.LocationId, ct);

                    BindRows(model, rows);
                    return Ok(model);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                success = false,
                message = "Unable to search IAR quotations.",
                detail = ex.Message
            });
        }
    }

    [HttpGet("/api/iar-quotations/{quoteId:long}")]
    public async Task<IActionResult> ApiViewQuotation(
        long quoteId,
        int? productId,
        CancellationToken ct = default)
    {
        if (quoteId <= 0)
            return BadRequest(new { success = false, message = "Invalid quotation." });

        var loginType = GetApiLoginType();
        var details = await _repository.GetDetailsAsync(
            quoteId, GetLegacyStatus(loginType, Request.Query.Count), ct);

        if (details.Count == 0)
            return NotFound(new { success = false, message = "Quotation has no detail records." });

        return Ok(new
        {
            success = true,
            quoteId,
            productId,
            quotationId = details[0].IAR_QuotationID,
            details
        });
    }

    [HttpDelete("/api/iar-quotations/{quoteId:long}")]
    public async Task<IActionResult> ApiDeleteQuotation(long quoteId, CancellationToken ct = default)
    {
        if (quoteId <= 0)
            return BadRequest(new { success = false, message = "Invalid quote ID." });

        await _repository.DeleteQuotationAsync(quoteId, ct);
        return Ok(new { success = true, message = "Quotation deleted successfully.", quoteId });
    }

    [HttpDelete("/api/iar-quotations/{quoteId:long}/details/{quotationId:long}")]
    public async Task<IActionResult> ApiDeleteDetail(
        long quoteId,
        long quotationId,
        CancellationToken ct = default)
    {
        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "Valid IDs are required." });

        await _repository.DeleteQuotationDetailAsync(quotationId, ct);
        return Ok(new
        {
            success = true,
            message = "Quotation detail deleted successfully.",
            quoteId,
            quotationId
        });
    }

    [HttpGet("/api/iar-quotations/{quoteId:long}/slip")]
    public async Task<IActionResult> ApiGenerateSlip(
        long quoteId,
        int productId,
        CancellationToken ct = default)
    {
        if (quoteId <= 0)
            return BadRequest(new { success = false, message = "Please save the quotation first." });

        var loginType = GetApiLoginType();
        var details = await _repository.GetDetailsAsync(
            quoteId, GetLegacyStatus(loginType, Request.Query.Count), ct);
        var quotationId = details.FirstOrDefault()?.IAR_QuotationID ?? 0;

        if (quotationId <= 0)
            return NotFound(new { success = false, message = "Quotation detail was not found." });

        return Ok(new
        {
            success = true,
            quoteId,
            quotationId,
            productId,
            url = $"/GenerateSlip?quoteId={quoteId}&quotationId={quotationId}&productId={productId}"
        });
    }

    private long GetApiLoginId()
    {
        // The authenticated ASP.NET session is authoritative. The browser
        // sessionStorage values can be stale after login/logout and must not
        // override the server-side identity.
        var sessionId = HttpContext.Session.GetInt32("LoginId")
                        ?? HttpContext.Session.GetInt32("loginId");
        if (sessionId.HasValue && sessionId.Value > 0)
            return sessionId.Value;

        if (long.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out var id) && id > 0)
            return id;

        return 70;
    }

    private int GetApiLoginType()
    {
        var sessionType = HttpContext.Session.GetInt32("loginType");
        if (sessionType.HasValue && sessionType.Value > 0)
            return sessionType.Value;

        if (int.TryParse(Request.Headers["X-Login-Type"].FirstOrDefault(), out var type) && type > 0)
            return type;

        return 1;
    }

    private async Task LoadAllAsync(
        IarQuotationListViewModel model,
        long loginId,
        int loginType,
        CancellationToken ct)
    {
        var rows = await _repository.GetAllAsync(
            loginId, loginType, model.Status,
            model.StartRow, model.EndRow,
            model.LocationId, ct);

        BindRows(model, rows);
    }

    private async Task EnrichQuotationIdsAsync(
        IReadOnlyList<IarQuotationListRow> rows,
        int loginType,
        bool status,
        CancellationToken ct)
    {
        if (rows.Count == 0)
            return;

        // sp_getAll_IAR_QuotationHeader returns the Quote/Header ID, while the
        // PremiumCalc and GenerateSlip HTML pages require the child QuotationID.
        // Resolve it here once per visible row so Edit/Generate Slip always receive
        // both IDs instead of sending quotationId=0.
        var tasks = rows
            .Where(x => x.IAR_QuoteId > 0 && x.IAR_QuotationID <= 0)
            .Select(async row =>
            {
                var details = await _repository.GetDetailsAsync(
                    row.IAR_QuoteId,
                    status,
                    ct);
                row.IAR_QuotationID = details.FirstOrDefault()?.IAR_QuotationID ?? 0;

                // Some legacy detail result sets also return QuoteId/ProductID.
                // Keep the header QuoteId untouched because it is the parent key.
            })
            .ToArray();

        await Task.WhenAll(tasks);
    }

    private static void BindRows(
        IarQuotationListViewModel model,
        IReadOnlyList<IarQuotationListRow> rows)
    {
        model.Quotations = rows.ToList();
        model.TotalRows = rows.FirstOrDefault()?.TotalRow ?? 0;
        BuildPages(model);
        model.ErrorMessage = model.Quotations.Count == 0
            ? "No Quotation Available...."
            : "";
    }

    private static void BuildPages(IarQuotationListViewModel model)
    {
        model.Pages.Clear();

        if (model.TotalRows <= 0)
            return;

        var pageCount = (int)Math.Ceiling(model.TotalRows / (double)model.PageSize);
        for (var i = 0; i < pageCount; i++)
        {
            var start = i * model.PageSize + 1;
            var end = Math.Min((i + 1) * model.PageSize, model.TotalRows);
            var text = i == 0 ? "First" : i == pageCount - 1 ? "Last" : (i + 1).ToString();

            model.Pages.Add(new SelectListItem
            {
                Text = text,
                Value = $"{start}-{end}",
                Selected = model.StartRow == start
            });
        }
    }

    private async Task LoadLocationsAsync(
        IarQuotationListViewModel model,
        int? requestedLocationId,
        CancellationToken ct)
    {
        var rows = await _repository.GetLocationsAsync(ct);

        model.Locations = new List<SelectListItem>
        {
            new() { Text = "All Location", Value = "0" }
        };

        model.Locations.AddRange(rows.Select(x => new SelectListItem
        {
            Text = x.Location_Name,
            Value = x.PK_LocatioID.ToString(),
            Selected = (requestedLocationId ?? GetSessionLocation()) == x.PK_LocatioID
        }));

        model.LocationId = requestedLocationId ?? GetSessionLocation();
        if (model.LocationId < 0)
            model.LocationId = 0;

        var selected = model.Locations.FirstOrDefault(x => x.Value == model.LocationId.ToString());
        if (selected != null)
            selected.Selected = true;

        model.ShowLocation = GetSessionLocation() == 1;
    }

    private bool TryBuildFilter(
        IarQuotationListViewModel model,
        out int flag,
        out int month,
        out int year,
        out string name,
        out DateTime fromDate,
        out DateTime toDate,
        out string error)
    {
        flag = 0;
        month = 0;
        year = model.Year;
        name = "";
        fromDate = DateTime.Now.Date;
        toDate = DateTime.Now.Date;
        error = "";

        if (!model.ByDate && !model.ByMonth && !model.ByName && !model.CombineFilters)
        {
            error = "Please select filter Option to search...!!!";
            return false;
        }

        if (model.CombineFilters)
        {
            flag = 4;

            if (model.Month <= 0)
            {
                error = "Please select Month.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(model.Name))
            {
                error = "Please enter Insured Name.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(model.GenerateDate))
            {
                error = "Please enter Generate Date.";
                return false;
            }

            month = model.Month;
            year = model.Year;
            name = "%" + model.Name.Trim() + "%";
        }
        else if (model.ByMonth)
        {
            if (model.Month <= 0 && model.Year <= 0)
            {
                error = "Please fill minimum requirement...!!";
                return false;
            }

            if (model.Month > 0)
            {
                flag = 1;
                month = model.Month;
                year = model.Year;
            }
            else
            {
                flag = 5;
                year = model.Year;
            }
        }
        else if (model.ByName)
        {
            if (string.IsNullOrWhiteSpace(model.Name))
            {
                error = "Please enter Insured Name.";
                return false;
            }

            flag = 2;
            name = "%" + model.Name.Trim() + "%";
        }
        else if (model.ByDate)
        {
            if (!DateTime.TryParseExact(
                model.GenerateDate,
                "dd/MM/yyyy",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out var selectedDate))
            {
                error = "Please enter a valid date in dd/MM/yyyy format.";
                return false;
            }

            flag = 3;
            fromDate = selectedDate.Date;
            toDate = selectedDate.Date.AddDays(1);
        }

        if (model.CombineFilters)
        {
            DateTime.TryParseExact(
                model.GenerateDate,
                "dd/MM/yyyy",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out var selectedDate);
            fromDate = selectedDate.Date;
            toDate = selectedDate.Date.AddDays(1);
        }

        return true;
    }

    private IarQuotationListViewModel CreateBaseModel(int? productId, int loginType)
    {
        return new IarQuotationListViewModel
        {
            ProductId = productId.GetValueOrDefault(0),
            LoginType = loginType,
            Status = GetLegacyStatus(loginType, Request.Query.Count),
            Year = DateTime.Today.Year,
            ShowLocation = GetSessionLocation() == 1,
            CanEdit = true,
            CanDelete = true,
            CanPlacementSlip = true
        };
    }

    private static bool GetLegacyStatus(int loginType, int queryCount)
    {
        if (loginType == 6)
            return false;

        return queryCount <= 1;
    }

    private bool TryGetSession(out long loginId, out int loginType)
    {
        var loginText = HttpContext.Session.GetString("LoginId")
                        ?? HttpContext.Session.GetString("loginId");

        if (!long.TryParse(loginText, out loginId))
            loginId = HttpContext.Session.GetInt32("LoginId")
                      ?? HttpContext.Session.GetInt32("loginId")
                      ?? 0;

        loginType = HttpContext.Session.GetInt32("loginType") ?? 0;
        if (loginType == 0 && int.TryParse(HttpContext.Session.GetString("loginType"), out var parsedType))
            loginType = parsedType;

        return loginId > 0 && loginType > 0;
    }

    private int GetSessionLocation()
    {
        return HttpContext.Session.GetInt32("LocationID") ?? 0;
    }
}
