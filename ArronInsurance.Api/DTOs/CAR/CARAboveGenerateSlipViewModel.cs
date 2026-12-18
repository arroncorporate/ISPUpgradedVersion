using System;
using System.Collections.Generic;
using System.Globalization;

namespace ArronInsurance.Api.Models.CAR;

/// <summary>
/// View-model for the CAR (Contractors All Risk) Above Risk Generate Slip page.
/// Mirrors EngineeringAboveGenerateSlipViewModel but uses CAR-specific data.
/// </summary>
public sealed class CARAboveGenerateSlipViewModel
{
    public long QuoteId      { get; init; }
    public long QuotationId  { get; init; }
    public int  ProductId    { get; init; }
    public string UniqueNumber { get; init; } = "";

    // ── Header / policy details ───────────────────────────────────────────
    public string InsuredName        { get; set; } = "";
    public string Address            { get; set; } = "";
    public string PolicyType         { get; set; } = "Engineering / Contractors All Risk (CAR)";
    public string Occupancy          { get; set; } = "";
    public string PolicyPeriod       { get; set; } = "";
    public string ProjectPeriod      { get; set; } = "";
    public string ProjectDescription { get; set; } = "";
    public decimal ProjectCost       { get; set; }
    public string Notes              { get; set; } = "";
    public string ErrorMessage       { get; set; } = "";

    // ── Mail defaults ─────────────────────────────────────────────────────
    public string MailError   { get; set; } = "";
    public string MailTo      { get; set; } = "";
    public string MailCC      { get; set; } = "";
    public string MailSubject { get; set; } = "Engineering / Contractors All Risk (CAR) - Quotation";
    public string MailBody    { get; set; } =
        "Dear Sir/Madam,\r\n\r\n" +
        "We request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\r\n\r\n" +
        "Kindly review the attached information and share your most competitive terms and conditions, including:\r\n\r\n" +
        "- Scope of coverage\r\n- Premium\r\n- Deductibles\r\n- Key terms, conditions, warranties, and exclusions\r\n\r\n" +
        "Should you require any additional information or clarification, please let us know.\r\n\r\n" +
        "We appreciate receiving your quotation at your earliest.";

    // ── Child collections ─────────────────────────────────────────────────
    public List<CARAboveGenerateSlipLocation>   Locations        { get; set; } = new();
    public List<CARAboveProjectGroup>           Projects         { get; set; } = new();
    public List<CARAboveGenerateSlipAddon>      Addons           { get; set; } = new();
    public List<CARAboveGenerateSlipClause>     Clauses          { get; set; } = new();
    public List<string>                         SpecialConditions { get; set; } = new();
    public List<string>                         Exclusions       { get; set; } = new();
    public List<CARAboveGenerateSlipDeductible> Deductibles      { get; set; } = new();

    // ── Computed totals (summed from Locations) ───────────────────────────
    public decimal TotalSI               => Sum(x => x.TotalSI);
    public decimal TotalFinalPremium     => Sum(x => x.FinalPremium);
    public decimal TotalBasicPremium     => Sum(x => x.BasicPremium);
    public decimal TotalSTFI             => Sum(x => x.StfiAmt);
    public decimal TotalEQ               => Sum(x => x.EqAmt);
    public decimal TotalNatCat           => TotalBasicPremium + TotalSTFI + TotalEQ;
    public decimal TotalTerrorism        => Sum(x => x.TerrorismAmt);
    public decimal TotalPremiumBeforeGST => Sum(x => x.TotalPremium);
    public decimal TotalGST              => Sum(x => x.GstAmt);
    public decimal GrandTotal            => TotalFinalPremium;

    public string TotalSIDisplay           => TotalSI.ToString("N2", new CultureInfo("hi-IN"));
    public string TotalFinalPremiumDisplay => TotalFinalPremium.ToString("N2", new CultureInfo("hi-IN"));

    private decimal Sum(Func<CARAboveGenerateSlipLocation, decimal> selector)
    {
        decimal total = 0m;
        foreach (var loc in Locations) total += selector(loc);
        return total;
    }
}

public sealed class CARAboveGenerateSlipLocation
{
    public int     LocationNo   { get; set; }
    public string  CompanyName  { get; set; } = "";
    public string  Occupancy    { get; set; } = "";
    public int     StateId      { get; set; }
    public string  StateName    { get; set; } = "";
    public string  EQZone       { get; set; } = "";
    public decimal TotalSI      { get; set; }
    public decimal FinalPremium { get; set; }
    public decimal BasicPremium { get; set; }
    public decimal StfiAmt      { get; set; }
    public decimal EqAmt        { get; set; }
    public decimal TerrorismAmt { get; set; }
    public decimal TotalPremium { get; set; }
    public decimal GstAmt       { get; set; }

    public string TotalSIDisplay      => TotalSI.ToString("N2", new CultureInfo("hi-IN"));
    public string FinalPremiumDisplay => FinalPremium.ToString("N2", new CultureInfo("hi-IN"));
}

public sealed class CARAboveProjectGroup
{
    public string ProjectName   { get; set; } = "Project";
    public List<CARAboveProjectDetailRow> Rows { get; set; } = new();
    public decimal TotalAmount  { get; set; }
}

public sealed class CARAboveProjectDetailRow
{
    public string  SrNo     { get; set; } = "";
    public string  Heading  { get; set; } = "";
    public decimal Amount   { get; set; }
    public string  Remarks  { get; set; } = "";
    public bool    IsTotal  { get; set; }
    public string  AmountDisplay => Amount.ToString("N2", new CultureInfo("hi-IN"));
}

public sealed class CARAboveGenerateSlipAddon
{
    public string Name  { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class CARAboveGenerateSlipClause
{
    public string Name  { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class CARAboveGenerateSlipDeductible
{
    public string Description { get; set; } = "";
    public string Value       { get; set; } = "";
}

public sealed class CARAboveGenerateSlipMailRequest
{
    public long   QuoteId     { get; set; }
    public long   QuotationId { get; set; }
    public int    ProductId   { get; set; }
    public string To          { get; set; } = "";
    public string Cc          { get; set; } = "";
    public string Subject     { get; set; } = "Engineering / Contractors All Risk (CAR) - Quotation";
    public string Body        { get; set; } =
        "Dear Sir/Madam,\r\n\r\n" +
        "We request you to kindly provide your quotation for the captioned insurance based on the enclosed information and documents.\r\n\r\n" +
        "Kindly review the attached information and share your most competitive terms and conditions, including:\r\n\r\n" +
        "- Scope of coverage\r\n- Premium\r\n- Deductibles\r\n- Key terms, conditions, warranties, and exclusions\r\n\r\n" +
        "Should you require any additional information or clarification, please let us know.\r\n\r\n" +
        "We appreciate receiving your quotation at your earliest.";
    public string KeepExcel   { get; set; } = "1";
    public string KeepPdf     { get; set; } = "1";
}
