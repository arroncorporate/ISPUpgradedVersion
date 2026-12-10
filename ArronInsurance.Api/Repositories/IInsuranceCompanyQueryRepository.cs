using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;

namespace ArronInsurance.Api.Repositories;

public interface IInsuranceCompanyQueryRepository
{
    Task<long> CreateQueryAsync(
        long responseId,
        InsuranceCompanyQueryCreateRequest request,
        int loginId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InsuranceCompanyQueryDto>> GetQueriesAsync(
        long responseId,
        int loginId,
        CancellationToken cancellationToken = default);

    Task<bool> ReplyAsync(
        long queryId,
        InsuranceCompanyQueryReplyRequest request,
        int loginId,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<QueryManagementListDto>> GetMyOpenQueriesAsync(
    int loginId,
    CancellationToken cancellationToken = default);


    // Returns false if query does not exist or is already closed.
    Task<bool> CloseQueryAsync(
        long queryId,
        int loginId,
        CancellationToken cancellationToken = default);
}
