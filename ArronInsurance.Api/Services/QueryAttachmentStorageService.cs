
using Microsoft.AspNetCore.Http;

namespace ArronInsurance.Api.Services;

public sealed class QueryAttachmentStorageService
{
    private readonly string _uploadPath;

    private const long MaxFileSize = 10 * 1024 * 1024; // 10 MB

    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf",
            ".doc",
            ".docx",
            ".xls",
            ".xlsx",
            ".jpg",
            ".jpeg",
            ".png"
        };

    public QueryAttachmentStorageService(IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        var configuredPath = configuration["FileStorage:QueryAttachmentPath"]
            ?? throw new InvalidOperationException(
                "Query attachment storage path is not configured.");

        _uploadPath = Path.GetFullPath(
            Path.Combine(environment.ContentRootPath, configuredPath));

        Directory.CreateDirectory(_uploadPath);
    }

    public async Task<(string StoredFileName, string FilePath)> SaveAsync(
        IFormFile file,
        CancellationToken cancellationToken = default)
    {
        if (file == null || file.Length == 0)
            throw new ArgumentException("Please select a valid file.");

        if (file.Length > MaxFileSize)
            throw new ArgumentException("Maximum file size allowed is 10 MB.");

        var extension = Path.GetExtension(file.FileName);

        if (!AllowedExtensions.Contains(extension))
            throw new ArgumentException("This file type is not allowed.");

        var storedFileName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";

        var fullPath = Path.Combine(_uploadPath, storedFileName);

        await using var stream = new FileStream(
            fullPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None);

        await file.CopyToAsync(stream, cancellationToken);

        return (storedFileName, fullPath);
    }
}
