using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;

namespace ArronInsurance.Api.Repositories;

public interface IInsuranceCompanyQueryRepository
{
    //Task<long> CreateQueryAsync(
    //    long responseId,
    //    InsuranceCompanyQueryCreateRequest request,
    //    int loginId,
    //    CancellationToken cancellationToken = default);

    Task<(long QueryId, long MessageId)> CreateQueryAsync(
    long responseId,
    InsuranceCompanyQueryCreateRequest request,
    int loginId,
    CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InsuranceCompanyQueryDto>> GetQueriesAsync(
        long responseId,
        int loginId,
        CancellationToken cancellationToken = default);

    //Task<bool> ReplyAsync(
    //    long queryId,
    //    InsuranceCompanyQueryReplyRequest request,
    //    int loginId,
    //    CancellationToken cancellationToken = default);

    Task<long> ReplyAsync(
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



    Task<long> AddAttachmentAsync(
        long messageId,
        string fileName,
        string storedFileName,
        string filePath,
        string contentType,
        long fileSize,
        int loginId,
        CancellationToken cancellationToken = default);

    Task<(string FileName, string ContentType, string FilePath)?>
        GetAttachmentForDownloadAsync(
            long attachmentId,
            int loginId,
            CancellationToken cancellationToken = default);

}
