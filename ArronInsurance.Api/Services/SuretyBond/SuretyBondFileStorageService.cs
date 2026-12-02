using Microsoft.AspNetCore.Hosting;

namespace ArronInsurance.Api.Services.SuretyBond;

public sealed class SuretyBondFileStorageService
{
    private const long MaximumFileLength = 20 * 1024 * 1024;
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".doc", ".docx", ".xls", ".xlsx" };

    private readonly string _rootPath;

    public SuretyBondFileStorageService(IWebHostEnvironment environment, IConfiguration configuration)
    {
        var configuredPath = configuration["SuretyBond:DocumentStoragePath"];
        _rootPath = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "SuretyBond", "SupportingDocuments")
            : configuredPath);
    }

    public async Task<(string StorageKey, string ContentType)> SaveAsync(
        long quoteId,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0)
            throw new ArgumentOutOfRangeException(nameof(quoteId));
        if (file.Length <= 0 || file.Length > MaximumFileLength)
            throw new ArgumentException("The selected file must be between 1 byte and 20 MB.");

        var extension = Path.GetExtension(Path.GetFileName(file.FileName));
        if (!AllowedExtensions.Contains(extension))
            throw new ArgumentException("Upload a PDF, Word, or Excel document.");

        var contentType = extension.ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".doc" => "application/msword",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".xls" => "application/vnd.ms-excel",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            _ => throw new ArgumentException("The selected file type is not supported.")
        };

        var storageKey = Path.Combine(quoteId.ToString(), $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}");
        var path = ResolvePath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var output = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            81920,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        try
        {
            await file.CopyToAsync(output, cancellationToken);
        }
        catch (Exception copyException)
        {
            await output.DisposeAsync();
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception cleanupException)
            {
                throw new IOException(
                    "The document upload failed and its incomplete file could not be removed.",
                    new AggregateException(copyException, cleanupException));
            }
            throw;
        }
        return (storageKey, contentType);
    }

    public FileStream OpenRead(string storageKey)
        => new(
            ResolvePath(storageKey),
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

    public Task DeleteAsync(string storageKey)
    {
        var path = ResolvePath(storageKey);
        if (File.Exists(path))
            File.Delete(path);
        return Task.CompletedTask;
    }

    private string ResolvePath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) || Path.IsPathRooted(storageKey))
            throw new InvalidOperationException("The stored Surety Bond file key is invalid.");

        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, storageKey));
        var rootPrefix = _rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootPath
            : _rootPath + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The stored Surety Bond file key is outside the private storage directory.");
        return fullPath;
    }
}
