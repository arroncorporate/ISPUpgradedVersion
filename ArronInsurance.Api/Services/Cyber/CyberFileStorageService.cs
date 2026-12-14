using Microsoft.AspNetCore.Hosting;

namespace ArronInsurance.Api.Services.Cyber;

public sealed class CyberFileStorageService
{
    private const long MaximumFileLength = 20 * 1024 * 1024;
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".xlsx", ".xls", ".csv", ".pdf" };

    private readonly string _rootPath;

    public CyberFileStorageService(IWebHostEnvironment environment, IConfiguration configuration)
    {
        var configuredPath = configuration["Cyber:RevenueStoragePath"];
        _rootPath = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "Cyber", "RevenueSchedules")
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
            throw new ArgumentException("The revenue schedule must be between 1 byte and 20 MB.");

        var extension = Path.GetExtension(Path.GetFileName(file.FileName));
        if (!AllowedExtensions.Contains(extension))
            throw new ArgumentException("Upload an Excel, CSV, or PDF revenue schedule.");

        var contentType = extension.ToLowerInvariant() switch
        {
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".xls" => "application/vnd.ms-excel",
            ".csv" => "text/csv",
            ".pdf" => "application/pdf",
            _ => throw new ArgumentException("The revenue schedule file type is not supported.")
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
                    "The revenue schedule upload failed and its incomplete file could not be removed.",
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
            throw new InvalidOperationException("The stored Cyber revenue file key is invalid.");

        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, storageKey));
        var rootPrefix = _rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootPath
            : _rootPath + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The stored Cyber revenue file key is outside private storage.");
        return fullPath;
    }
}
