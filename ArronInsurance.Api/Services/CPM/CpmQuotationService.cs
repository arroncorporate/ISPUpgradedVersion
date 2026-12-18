// Services/CPM/CpmQuotationService.cs
using IAR.MVC10.DTOs.CPM;
using IAR.MVC10.Repositories.CPM;

namespace IAR.MVC10.Services.CPM;

/// <inheritdoc />
public sealed class CpmQuotationService : ICpmQuotationService
{
    private readonly ICpmQuotationRepository _repo;

    // Matches the old ASPX page size; JS pagination uses the same value.
    private const int PageSize = 50;

    // Sentinel "null date" passed to the SP when no date filter is active.
    private static readonly DateTime NullDate = new(1800, 1, 1, 0, 0, 0);

    public CpmQuotationService(ICpmQuotationRepository repo) => _repo = repo;

    // ─────────────────────────────────────────────────────────────────────────
    // GetAllAsync  (replaces ASPX GetAllDetail – first load / reset / page nav)
    // ─────────────────────────────────────────────────────────────────────────
    public async Task<CpmQuotationPagedDto> GetAllAsync(
        long loginId, int loginType, bool status,
        int page = 1, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        int startRow = (page - 1) * PageSize + 1;
        int endRow = page * PageSize;

        var rows = await _repo.GetAllAsync(
            loginId, loginType, status, startRow, endRow, ct);

        return BuildPaged(rows, page);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // SearchAsync  (replaces ASPX GetFilteredData / btnSearch_Click)
    // ─────────────────────────────────────────────────────────────────────────
    public async Task<CpmQuotationSearchResultDto> SearchAsync(
        CpmQuotationSearchRequestDto req,
        long loginId, int loginType, bool status,
        CancellationToken ct = default)
    {
        bool combine = req.CombineFilters;
        string mode = req.SearchMode?.Trim() ?? string.Empty;

        if (!combine && string.IsNullOrEmpty(mode))
            return CpmQuotationSearchResultDto.Fail(
                "Please select a filter option to search.");

        // ── Resolve SP flag + parameters ──────────────────────────────────
        int flag = 0;
        int month = 0;
        int year = 0;
        string name = string.Empty;
        DateTime fromDate = NullDate;
        DateTime toDate = NullDate;

        if (!combine)
        {
            switch (mode)
            {
                case "Month":
                    if (req.Month == 0 && req.Year == 0)
                        return CpmQuotationSearchResultDto.Fail(
                            "Please select a month or year.");
                    if (req.Month != 0)
                    {
                        flag = 1;   // month + year
                        month = req.Month;
                        year = req.Year;
                    }
                    else
                    {
                        flag = 5;    // year only
                        year = req.Year;
                    }
                    break;

                case "Name":
                    if (string.IsNullOrWhiteSpace(req.Name))
                        return CpmQuotationSearchResultDto.Fail(
                            "Please enter a name to search.");
                    flag = 2;
                    name = "%" + req.Name.Trim() + "%";
                    break;

                case "Date":
                    if (!TryParseDate(req.GenerateDate, out var d))
                        return CpmQuotationSearchResultDto.Fail(
                            "Please enter a valid date (dd/mm/yyyy).");
                    flag = 3;
                    fromDate = d;
                    toDate = d.AddDays(1);
                    break;

                default:
                    return CpmQuotationSearchResultDto.Fail("Unknown search mode.");
            }
        }
        else
        {
            // Combined (flag = 4) — all three fields required
            var errors = new List<string>();
            if (req.Month == 0) errors.Add("month");
            if (string.IsNullOrWhiteSpace(req.Name)) errors.Add("name");
            if (!TryParseDate(req.GenerateDate, out var cd)) errors.Add("date");

            if (errors.Count > 0)
                return CpmQuotationSearchResultDto.Fail(
                    $"Please fill in all required fields for combined search: {string.Join(", ", errors)}.");

            flag = 4;
            month = req.Month;
            year = req.Year;
            name = "%" + req.Name.Trim() + "%";
            TryParseDate(req.GenerateDate, out var sd);
            fromDate = sd;
            toDate = sd.AddDays(1);
        }

        int page = Math.Max(1, req.Page);
        int startRow = (page - 1) * PageSize + 1;
        int endRow = page * PageSize;

        var rows = await _repo.GetFilteredAsync(
            flag, month, year, name, fromDate, toDate,
            loginId, loginType, status,
            startRow, endRow,
            ct);

        return CpmQuotationSearchResultDto.Ok(BuildPaged(rows, page));
    }

    // ─────────────────────────────────────────────────────────────────────────
    // GetDetailByQuoteIdAsync
    // ─────────────────────────────────────────────────────────────────────────
    public Task<List<CpmQuotationDetailDto>> GetDetailByQuoteIdAsync(
        long quoteId, bool status, CancellationToken ct = default)
        => _repo.GetDetailByQuoteIdAsync(quoteId, status, ct);

    // ─────────────────────────────────────────────────────────────────────────
    // GetLatestQuotationIdAsync
    // ─────────────────────────────────────────────────────────────────────────
    public Task<long?> GetLatestQuotationIdAsync(
        long quoteId, bool status, CancellationToken ct = default)
        => _repo.GetLatestQuotationIdAsync(quoteId, status, ct);

    // ─────────────────────────────────────────────────────────────────────────
    // DeleteHeaderAsync
    // ─────────────────────────────────────────────────────────────────────────
    public Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default)
        => _repo.DeleteHeaderAsync(quoteId, ct);

    // ─────────────────────────────────────────────────────────────────────────
    // DeleteDetailAsync — cascade to header when last detail is removed
    // ─────────────────────────────────────────────────────────────────────────
    public async Task DeleteDetailAsync(
        long quotationId, long quoteId, bool status, CancellationToken ct = default)
    {
        await _repo.DeleteDetailAsync(quotationId, ct);

        var remaining = await _repo.GetDetailByQuoteIdAsync(quoteId, status, ct);
        if (remaining.Count == 0)
            await _repo.DeleteHeaderAsync(quoteId, ct);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────────────────────────────────────
    private static CpmQuotationPagedDto BuildPaged(List<CpmQuotationHeaderDto> rows, int page)
    {
        // TotalRow is the grand-total count returned by the SP's DENSE_RANK window.
        // Every row in the page carries the same TotalRow value — take the first.
        long totalRow = rows.Count > 0 ? rows[0].TotalRow : 0;

        return new CpmQuotationPagedDto
        {
            Rows = rows,
            TotalRows = totalRow,
            Page = page,
            PageSize = PageSize
        };
    }

    private static bool TryParseDate(string s, out DateTime dt)
    {
        dt = NullDate;
        if (string.IsNullOrWhiteSpace(s)) return false;
        return DateTime.TryParseExact(
            s, "dd/MM/yyyy",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,
            out dt);
    }
}