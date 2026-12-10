using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;

namespace ArronInsurance.Api.Repositories
{
    public interface IInsuranceCompanyRfqRepository
    {
        Task<List<ArronInsurance.Api.DTOs.InsuranceCompanyRfq.InsuranceCompanyDto>> GetCompaniesAsync();

        Task<List<InsuranceCompanyRecipientDto>> GetRecipientsAsync(long companyId);

        Task<bool> SaveAssignmentAsync(
            InsuranceCompanyRfqAssignmentRequest request,
            int loginId);

        //Task<IReadOnlyList<InsuranceCompanyRfqDto>>GetInsuranceCompanyRfqsAsync(
        //int loginId,
        //string productCode,
        //CancellationToken cancellationToken = default);

        Task<IReadOnlyList<InsuranceCompanyRfqDto>>GetInsuranceCompanyRfqsAsync(
        int loginId,
        string productCode,
        CancellationToken cancellationToken = default);


        // Common RFQ Response Save
        Task<InsuranceCompanyRfqResponseSaveResultDto>SaveInsuranceCompanyRfqResponseAsync(
                long assignmentId,
                InsuranceCompanyRfqResponseSaveRequest request,
                int loginId,
                CancellationToken cancellationToken = default);

        // Common RFQ Response Fetch
        Task<InsuranceCompanyRfqResponseDto?>GetInsuranceCompanyRfqResponseAsync(
                long assignmentId,
                int loginId,
                CancellationToken cancellationToken = default);


        Task<bool> SaveIarOverallRemarkAsync(
    long responseId,
    string? overallRemark,
    CancellationToken cancellationToken = default);

        Task<string?> GetIarOverallRemarkAsync(
            long responseId,
            CancellationToken cancellationToken = default);
   

    Task<bool> SaveIarOverallRemarkForAssignmentAsync(
    long assignmentId,
    string? overallRemark,
    int loginId,
    CancellationToken cancellationToken = default);

        Task<string?> GetIarOverallRemarkForAssignmentAsync(
            long assignmentId,
            int loginId,
            CancellationToken cancellationToken = default);



        Task<IReadOnlyList<InsuranceCompanySubmittedIarRfqDto>>
            GetSubmittedIarRfqsAsync(
                int loginId,
                CancellationToken cancellationToken = default);

    }



}