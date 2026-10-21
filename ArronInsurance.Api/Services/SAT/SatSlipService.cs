using System.Globalization;
using ArronInsurance.Api.DTOs;

namespace ArronInsurance.Api.Services;

public sealed class SatSlipService : ISatSlipService
{
    private readonly ISatService _sat;

    public SatSlipService(ISatService sat)
    {
        _sat = sat;
    }

    public async Task<SatSlipResponse?> GetSlipAsync(long quotationId)
    {
        var quote = await _sat.GetQuotationAsync(quotationId);
        if (quote is null)
            return null;

        var allClauses = await _sat.GetClausesAsync();

        // ClausesRequired is a CSV of clause IDs — same convention the legacy
        // SAT_GenerateSlip.aspx.cs used in BuildClausesInline()/btnWord_Click/BuildExcelExport.
        var selectedIds = (quote.ClausesRequired ?? string.Empty)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var clauseNames = allClauses
            .Where(clause => selectedIds.Contains(clause.ClauseId.ToString(CultureInfo.InvariantCulture)))
            .Select(clause => clause.ClauseName)
            .ToArray();

        return new SatSlipResponse(quote, clauseNames);
    }
}