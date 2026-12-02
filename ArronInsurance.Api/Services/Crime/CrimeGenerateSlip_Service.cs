using System.Globalization;
using ArronInsurance.Api.Crime.DTOs;
using ArronInsurance.Api.Crime.Repositories;

namespace ArronInsurance.Api.Services.Crime;

/// <summary>
/// View page (quotation list) + Generate Slip page rules. All SQL lives in ICrime_GenerateSlip_Repository.
/// The slip contains only the Crime RFQ data: RFQ-CRIME, Annexure A (locations), Annexure B (annexure rows + note), Notes.
/// </summary>
public class Crime_GenerateSlip_Service : ICrime_GenerateSlip_Service
{
    private readonly ICrime_GenerateSlip_Repository _repo;

    public Crime_GenerateSlip_Service(ICrime_GenerateSlip_Repository repo) => _repo = repo;

    // =====================================================================
    //  SEND MAIL POPUP : same rules as the PEEI slip (2..400 characters)
    // =====================================================================
    public Task<List<CrimeEmailRecipientDto>> SearchEmailRecipientsAsync(string searchTerm)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            throw new ArgumentException("Search term is required.");

        var term = searchTerm.Trim();
        if (term.Length > 400)
            throw new ArgumentException("Search term cannot exceed 400 characters.");

        return term.Length < 2
            ? Task.FromResult(new List<CrimeEmailRecipientDto>())
            : _repo.SearchEmailRecipientsAsync(term);
    }

    // =====================================================================
    //  VIEW PAGE (quotation list)
    // =====================================================================
    public Task<List<CrimeQuoteListDto>> GetQuoteListAsync() => _repo.GetQuoteListAsync();

    public Task<long> GetQuotationIdAsync(long quoteId) => _repo.GetQuotationIdByQuoteAsync(quoteId);

    public async Task<CrimeResponse> DeleteQuoteAsync(long quoteId)
    {
        if (quoteId <= 0) return Fail("Invalid quotation.");
        try
        {
            await _repo.DeleteQuoteAsync(quoteId);
            return new CrimeResponse { Success = true, Message = "Quotation deleted successfully." };
        }
        catch (Exception ex) { return Fail("Unable to delete quotation: " + ex.Message); }
    }

    // =====================================================================
    //  GENERATE SLIP PAGE
    // =====================================================================
    public async Task<CrimeSlipDto> GetSlipAsync(long quoteId, long quotationId)
    {
        var h = await _repo.GetSlipHeaderAsync(quoteId, quotationId)
            ?? throw new InvalidOperationException("Quotation was not found for this quote.");

        var locs = await _repo.GetLocationsAsync(quotationId);
        var coverage = await _repo.GetCoverageLinesAsync(quotationId);
        var notes = await _repo.GetQuotationNotesAsync(quotationId);

        return new CrimeSlipDto
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            QuoteNumber = h.QuoteNumber,
            InsuredName = h.InsuredName,
            PolicyType = string.IsNullOrWhiteSpace(h.PolicyType) ? "Crime Insurance" : h.PolicyType,
            PolicyPeriod = Period(h.PolicyFrom, h.PolicyTo),

            // coverage: main bullets and their sub-points (sub-points have a parent)
            Coverage = coverage
                .OrderBy(c => c.SortOrder)
                .Select(c => new CrimeSlipCoverageDto { Text = c.Text, IsSub = c.ParentId.HasValue })
                .ToList(),

            Locations = locs
                .OrderBy(l => int.TryParse(l.LocationNo, out var n) ? n : int.MaxValue).ThenBy(l => l.LocationNo)
                .Select((l, i) => new CrimeSlipLocationDto
                {
                    SrNo = int.TryParse(l.LocationNo, out var no) ? no : i + 1,
                    InsuredName = l.InsuredName,
                    BusinessDescription = l.BusinessDescription,
                    Address = l.Address,
                    Territory = l.Territory,
                    LimitOfIndemnity = !string.IsNullOrWhiteSpace(l.LimitText)
                        ? l.LimitText!
                        : Crime_Risk_Calc_Service.FormatLoi(l.LimitOfIndemnity, l.LimitBasis),
                    Annexure = l.Annexure.Select((a, k) => new CrimeSlipAnnexRowDto
                    {
                        SrNo = k + 1,
                        Description = a.Description,
                        Remarks = a.Remarks ?? ""
                    }).ToList(),
                    Note = l.Note ?? ""
                }).ToList(),

            Notes = notes
        };
    }

    // ---------------- helpers ----------------
    private static CrimeResponse Fail(string message) => new() { Success = false, Message = message };

    /// <summary>"04/12/2025 - 03/12/2026" (dd/MM/yyyy, same format as the pages).</summary>
    private static string Period(DateTime? from, DateTime? to)
    {
        if (from == null && to == null) return "";
        string F(DateTime? d) => d.HasValue ? d.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
        return F(from) + " - " + F(to);
    }
}