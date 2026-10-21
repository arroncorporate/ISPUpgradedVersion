using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs
{
    // ─── Drop-down / lookup responses ───────────────────────────────────────────

    public class EntityMasterDto
    {
        public int Id { get; set; }
        public string ListedEntity { get; set; } = string.Empty;
    }

    public class CompanyCodeDto
    {
        public string CoCode { get; set; } = string.Empty;
        public string EntityName { get; set; } = string.Empty;
        public string DisplayText => $"{CoCode} - {EntityName}";
    }

    public class InsuranceCompanyDto
    {
        public int PkCompanyId { get; set; }
        public string CompanyName { get; set; } = string.Empty;
    }

    public class SatClauseDto
    {
        public int ClauseId { get; set; }
        public string ClauseName { get; set; } = string.Empty;
    }

    // ─── Annexure row ────────────────────────────────────────────────────────────

    public class SatAnnexureRowDto
    {
        public long AnnexureId { get; set; }
        public int SerialNo { get; set; }
        public string InsuredName { get; set; } = string.Empty;
        public string LocationAddress { get; set; } = string.Empty;
        public string VillageCity { get; set; } = string.Empty;
        public string State { get; set; } = string.Empty;
        public decimal MaterialDamage { get; set; }
        public decimal BusinessInterruption { get; set; }
        public decimal TotalSumInsured => MaterialDamage + BusinessInterruption;
    }

    // ─── Save / Update request ───────────────────────────────────────────────────

    public class SaveSatQuotationRequest
    {
        public long QuotationId { get; set; } = 0;   // 0 = new
        public int? ProductId { get; set; }

        // Client / Insured
        public int? EntityId { get; set; }
        public string? EntityName { get; set; }
        public string? SelectedCompanyCodes { get; set; }   // CSV of co-codes
        public string? InsuredName { get; set; }
        public string? InsuredAddress { get; set; }

        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        public string? EmailAddress { get; set; }

        [RegularExpression(@"^[6-9]\d{9}$", ErrorMessage = "Enter a valid 10-digit mobile number.")]
        public string? MobileNumber { get; set; }

        // Risk / Policy
        public int? InsuranceCompanyId { get; set; }
        public string? InsuranceCompanyName { get; set; }
        public DateTime? PeriodFrom { get; set; }
        public DateTime? PeriodTo { get; set; }
        public string? RiskLocation { get; set; }
        public string? Occupancy { get; set; }
        public string? LossLimit { get; set; }

        // Other policy details
        public string? Interest { get; set; }
        public string? Deductibles { get; set; }
        public string? ClaimHistory { get; set; }
        public string? Notes { get; set; }

        // Premium
        public decimal SumInsured { get; set; }
        public decimal PremiumBeforeGst { get; set; }
        public decimal GstPercent { get; set; } = 18;
        public decimal GstAmount { get; set; }
        public decimal PremiumWithGst { get; set; }

        // Clauses (CSV of ClauseId values)
        public string? ClausesRequired { get; set; }

        // Annexure rows (sent from the client-side list)
        public List<SatAnnexureRowDto> AnnexureRows { get; set; } = new();

        // FIX: Added LocationID to match DB schema
        public int? LocationID { get; set; }
    }

    // ─── Save response ───────────────────────────────────────────────────────────

    public class SaveSatQuotationResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public long QuotationId { get; set; }
        public string? QuoteNumber { get; set; }
    }

    // ─── Load existing quotation response ────────────────────────────────────────

    public class SatQuotationDetailDto
    {
        public long QuotationId { get; set; }
        public string? QuoteNumber { get; set; }
        public int? EntityId { get; set; }
        public string? EntityName { get; set; }
        public string? InsuredName { get; set; }
        public string? InsuredAddress { get; set; }
        public string? EmailAddress { get; set; }
        public string? MobileNumber { get; set; }
        public int? InsuranceCompanyId { get; set; }
        public string? InsuranceCompanyName { get; set; }
        public DateTime? PeriodFrom { get; set; }
        public DateTime? PeriodTo { get; set; }
        public string? RiskLocation { get; set; }
        public string? Occupancy { get; set; }
        public string? LossLimit { get; set; }
        public string? Interest { get; set; }
        public string? Deductibles { get; set; }
        public string? ClaimHistory { get; set; }
        public string? Notes { get; set; }
        public decimal SumInsured { get; set; }
        public decimal PremiumBeforeGst { get; set; }
        public decimal GstPercent { get; set; }
        public decimal GstAmount { get; set; }
        public decimal PremiumWithGst { get; set; }
        public string? ClausesRequired { get; set; }   // CSV of ClauseId values
        public List<SatAnnexureRowDto> AnnexureRows { get; set; } = new();
        //public string? SelectedCompanyCodes { get; set; }
    }

    // ─── Mark-generated response ─────────────────────────────────────────────────

    public class MarkGeneratedResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    // ─── Compare list ────────────────────────────────────────────────────────────

    public class AddToCompareResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public sealed record SatQuoteListItemDto
    {
        public long QuotationId { get; init; }
        public string QuoteNumber { get; init; } = "";
        public string InsuredName { get; init; } = "";
        public string InsuranceCompanyName { get; init; } = "";
        public DateTime? PeriodFrom { get; init; }
        public DateTime? PeriodTo { get; init; }
        public decimal? PremiumWithGst { get; init; }
        public DateTime? CreatedOn { get; init; }
        public string CreatedByName { get; init; } = "";
        public DateTime? SlipGeneratedOn { get; init; }
        public DateTime? PlacementGeneratedOn { get; init; }
    }

}