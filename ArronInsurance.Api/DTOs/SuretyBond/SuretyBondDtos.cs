using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.DTOs.SuretyBond;

public sealed record SuretyBondSaveRequest
{
    [StringLength(4000)]
    public string? ProjectDetails { get; init; }

    [StringLength(300)]
    public string? BiddingCompany { get; init; }

    [StringLength(300)]
    public string? Beneficiary { get; init; }

    [StringLength(4000)]
    public string? RfpLoaDetails { get; init; }

    [StringLength(4000)]
    public string? BeneficiaryAddress { get; init; }

    [Range(typeof(decimal), "0", "999999999999999")]
    public decimal? ContractValue { get; init; }

    [StringLength(100)]
    public string? ProjectTenor { get; init; }

    [StringLength(100)]
    public string? TenderId { get; init; }

    [StringLength(100)]
    public string? BondType { get; init; }

    [Range(typeof(decimal), "0", "999999999999999")]
    public decimal? BondValue { get; init; }

    [StringLength(100)]
    public string? BondTenor { get; init; }

    [StringLength(4000)]
    public string? Notes { get; init; }

    public DateTime? SubmissionDate { get; init; }
    public DateTime? StartDate { get; init; }
    public DateTime? EndDate { get; init; }

    [Required]
    [RegularExpression("Draft|Ready")]
    public string Status { get; init; } = "Draft";

    public long? QuotationId { get; init; }
    public string? RowVersion { get; init; }
}

public sealed record SuretyBondQuoteDetails(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string ProjectDetails,
    string BiddingCompany,
    string Beneficiary,
    string RfpLoaDetails,
    string BeneficiaryAddress,
    decimal? ContractValue,
    string ProjectTenor,
    string TenderId,
    string BondType,
    decimal? BondValue,
    string BondTenor,
    string Notes,
    DateTime? SubmissionDate,
    DateTime? StartDate,
    DateTime? EndDate,
    string Status,
    DateTime? GeneratedOn,
    DateTime CreatedOn,
    string RowVersion,
    IReadOnlyList<SuretyBondDocumentDto> Documents);

public sealed record SuretyBondQuoteListQuery(
    int Page = 1,
    int PageSize = 20,
    string? Search = null,
    string? BondType = null,
    string? Status = null,
    DateTime? CreatedFrom = null,
    DateTime? CreatedTo = null,
    DateTime? SubmissionFrom = null,
    DateTime? SubmissionTo = null);

public sealed record SuretyBondQuoteListItem(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string TenderId,
    string BiddingCompany,
    decimal? ContractValue,
    string Beneficiary,
    string BondType,
    decimal? BondValue,
    DateTime? SubmissionDate,
    string Status,
    DateTime CreatedOn,
    DateTime? GeneratedOn);

public sealed record SuretyBondQuoteListPage(
    int Page,
    int PageSize,
    long TotalCount,
    IReadOnlyList<SuretyBondQuoteListItem> Quotations);

public sealed record SuretyBondSaveResponse(
    long QuoteId,
    long QuotationId,
    string QuoteNumber,
    string Status,
    string RowVersion);

public sealed record SuretyBondDocumentDto(
    long DocumentId,
    string DocumentType,
    string OriginalFileName,
    string ContentType,
    long FileSize,
    DateTime UploadedOn);

public sealed record SuretyBondDocumentMetadata(
    long DocumentId,
    long QuoteId,
    string DocumentType,
    string OriginalFileName,
    string StorageKey,
    string ContentType,
    long FileSize);

public sealed record SuretyBondDocumentSaveResponse(
    long DocumentId,
    string DocumentType,
    string OriginalFileName,
    long FileSize);

public sealed record SuretyBondEmailRequest
{
    [Required, StringLength(1000)]
    public string To { get; init; } = "";

    [StringLength(1000)]
    public string Cc { get; init; } = "";

    [Required, StringLength(255)]
    public string Subject { get; init; } = "";

    [StringLength(4000)]
    public string Message { get; init; } = "";

    [MinLength(1)]
    public IReadOnlyList<string> Formats { get; init; } = ["pdf"];
}

public sealed record SuretyBondMessageResponse(string Message);

public sealed record SuretyBondGeneratedFile(byte[] Content, string ContentType, string FileName);

public sealed record SuretyBondFileDownload(Stream Content, string ContentType, string FileName);
