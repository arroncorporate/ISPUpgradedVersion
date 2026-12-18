using System.Globalization;
using ArronInsurance.Api.DTOs.MBD;
using ArronInsurance.Api.Repositories.MBD;

namespace ArronInsurance.Api.Services.MBD;

/// <summary>
/// MBD quotation list logic — same flags and paging as the old View_MBD_Details.aspx.cs
/// (GetAllDetail / GetFilteredData), structured like CpmQuotationService.
/// </summary>
public sealed class MbdQuotationService : IMbdQuotationService
{
    /// <summary>Old page bound 50 rows per page (StartRow/EndRow 1–50, 51–100 …).</summary>
    private const int PageSize = 50;
    private static readonly DateTime NullDate = new(1800, 1, 1);

    private readonly IMbdQuotationRepository _repo;

    public MbdQuotationService(IMbdQuotationRepository repo) => _repo = repo;

    public async Task<MbdQuotationPagedDto> GetAllAsync(
        long loginId, int loginType, bool status, int page = 1, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        var rows = await _repo.GetAllAsync(loginId, loginType, status,
            (page - 1) * PageSize + 1, page * PageSize, ct);
        return BuildPaged(rows, page);
    }

    public async Task<MbdQuotationSearchResultDto> SearchAsync(
        MbdQuotationSearchRequestDto req, long loginId, int loginType, bool status, CancellationToken ct = default)
    {
        bool combine = req.CombineFilters;
        string mode = req.SearchMode?.Trim() ?? string.Empty;

        if (!combine && string.IsNullOrEmpty(mode))
            return MbdQuotationSearchResultDto.Fail("Please select a filter option to search.");

        // Old flags: 1 = month+year, 2 = name, 3 = date, 4 = combined, 5 = year only.
        int flag, month = 0, year = 0;
        string name = string.Empty;
        DateTime fromDate = NullDate, toDate = NullDate;

        if (!combine)
        {
            switch (mode)
            {
                case "Month":
                    if (req.Month == 0 && req.Year == 0)
                        return MbdQuotationSearchResultDto.Fail("Please select a month or year.");
                    if (req.Month != 0) { flag = 1; month = req.Month; year = req.Year; }
                    else { flag = 5; year = req.Year; }
                    break;

                case "Name":
                    if (string.IsNullOrWhiteSpace(req.Name))
                        return MbdQuotationSearchResultDto.Fail("Please enter a name to search.");
                    flag = 2;
                    name = "%" + req.Name.Trim() + "%";
                    break;

                case "Date":
                    if (!TryParseDate(req.GenerateDate, out var d))
                        return MbdQuotationSearchResultDto.Fail("Please enter a valid date (dd/mm/yyyy).");
                    flag = 3;
                    fromDate = d;
                    toDate = d.AddDays(1);
                    break;

                default:
                    return MbdQuotationSearchResultDto.Fail("Unknown search mode.");
            }
        }
        else
        {
            var missing = new List<string>();
            if (req.Month == 0) missing.Add("month");
            if (string.IsNullOrWhiteSpace(req.Name)) missing.Add("name");
            if (!TryParseDate(req.GenerateDate, out var cd)) missing.Add("date");
            if (missing.Count > 0)
                return MbdQuotationSearchResultDto.Fail(
                    $"Please fill in all required fields for combined search: {string.Join(", ", missing)}.");

            flag = 4;
            month = req.Month;
            year = req.Year;
            name = "%" + req.Name.Trim() + "%";
            fromDate = cd;
            toDate = cd.AddDays(1);
        }

        int page = Math.Max(1, req.Page);
        var rows = await _repo.GetFilteredAsync(flag, month, year, name, fromDate, toDate,
            loginId, loginType, status, (page - 1) * PageSize + 1, page * PageSize, ct);

        return MbdQuotationSearchResultDto.Ok(BuildPaged(rows, page));
    }

    public async Task<List<MbdQuotationDetailRowDto>> GetDetailByQuoteIdAsync(
        long quoteId, bool status, CancellationToken ct = default)
    {
        var rows = await _repo.GetDetailByQuoteIdAsync(quoteId, status, ct);
        // Old FillClientDetail(): an empty header is deleted.
        if (rows.Count == 0) await _repo.DeleteHeaderAsync(quoteId, ct);
        return rows;
    }

    public Task<long?> GetLatestQuotationIdAsync(long quoteId, bool status, CancellationToken ct = default)
        => _repo.GetLatestQuotationIdAsync(quoteId, status, ct);

    public Task DeleteHeaderAsync(long quoteId, CancellationToken ct = default)
        => _repo.DeleteHeaderAsync(quoteId, ct);

    public async Task DeleteDetailAsync(long quotationId, long quoteId, bool status, CancellationToken ct = default)
    {
        await _repo.DeleteDetailAsync(quotationId, ct);
        var remaining = await _repo.GetDetailByQuoteIdAsync(quoteId, status, ct);
        if (remaining.Count == 0) await _repo.DeleteHeaderAsync(quoteId, ct);
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private static MbdQuotationPagedDto BuildPaged(List<MbdQuotationHeaderDto> rows, int page) => new()
    {
        // Old page sorted each page by MBD_Cdate descending.
        Rows = rows.OrderByDescending(r => r.MbdCdate).ToList(),
        TotalRows = rows.Count > 0 ? rows[0].TotalRow : 0,
        Page = page,
        PageSize = PageSize
    };

    private static bool TryParseDate(string s, out DateTime dt)
    {
        dt = NullDate;
        return !string.IsNullOrWhiteSpace(s)
            && DateTime.TryParseExact(s, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt);
    }
}
