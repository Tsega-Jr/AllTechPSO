using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AllTech.Merchants.Infrastructure.Storage;

public class LocalFileStorageService : IFileStorageService
{
    private readonly string _basePath;
    private readonly ILogger<LocalFileStorageService> _logger;

    public LocalFileStorageService(IConfiguration configuration, ILogger<LocalFileStorageService> logger)
    {
        _logger = logger;
        var configPath = configuration["FileStorage:DocumentPath"];

        if (string.IsNullOrWhiteSpace(configPath))
        {
            _basePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "App_Data", "merchant-documents"));
        }
        else if (Path.IsPathRooted(configPath))
        {
            _basePath = Path.GetFullPath(configPath);
        }
        else
        {
            _basePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configPath));
        }

        if (!Directory.Exists(_basePath))
        {
            Directory.CreateDirectory(_basePath);
        }
    }

    public async Task<string> SaveAsync(
        string subDirectory,
        string fileName,
        Stream contentStream,
        CancellationToken cancellationToken = default)
    {
        var sanitizedSub = SanitizePathPart(subDirectory);
        var sanitizedFile = SanitizeFileName(fileName);

        var targetDir = Path.Combine(_basePath, sanitizedSub);
        if (!Directory.Exists(targetDir))
        {
            Directory.CreateDirectory(targetDir);
        }

        var relativeRef = Path.Combine(sanitizedSub, sanitizedFile).Replace('\\', '/');
        var fullPath = GetSecureFullPath(relativeRef);

        await using var targetStream = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await contentStream.CopyToAsync(targetStream, cancellationToken);

        _logger.LogInformation("Saved merchant document to storage: {StorageRef}", relativeRef);
        return relativeRef;
    }

    public Task<string?> MoveAsync(
        string sourceStorageRef,
        string targetSubDirectory,
        string targetFileName,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var sourcePath = ResolveExistingFullPath(sourceStorageRef);
            if (sourcePath == null || !File.Exists(sourcePath))
            {
                return Task.FromResult<string?>(null);
            }

            var sanitizedSub = SanitizePathPart(targetSubDirectory);
            var sanitizedFile = SanitizeFileName(targetFileName);

            var targetDir = Path.Combine(_basePath, sanitizedSub);
            if (!Directory.Exists(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            var newRelativeRef = Path.Combine(sanitizedSub, sanitizedFile).Replace('\\', '/');
            var targetPath = GetSecureFullPath(newRelativeRef);

            if (!string.Equals(sourcePath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }

                File.Move(sourcePath, targetPath);
                _logger.LogInformation("Moved document from {OldStorageRef} to {NewStorageRef}", sourceStorageRef, newRelativeRef);

                // Clean up source directory if empty and not base directory
                var sourceDir = Path.GetDirectoryName(sourcePath);
                if (!string.IsNullOrWhiteSpace(sourceDir) &&
                    !string.Equals(sourceDir, _basePath, StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(sourceDir) &&
                    !Directory.EnumerateFileSystemEntries(sourceDir).Any())
                {
                    try
                    {
                        Directory.Delete(sourceDir);
                        _logger.LogInformation("Removed empty source folder: {SourceDir}", sourceDir);
                    }
                    catch { }
                }
            }

            return Task.FromResult<string?>(newRelativeRef);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to move storage file from {Source} to {TargetSub}/{TargetFile}",
                sourceStorageRef, targetSubDirectory, targetFileName);
            return Task.FromResult<string?>(null);
        }
    }

    public Task<(Stream Stream, string ContentType)?> OpenReadAsync(
        string storageRef,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveExistingFullPath(storageRef);
        if (fullPath == null)
        {
            return Task.FromResult<(Stream Stream, string ContentType)?>(null);
        }

        var contentType = ResolveContentType(fullPath);
        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult<(Stream Stream, string ContentType)?>((stream, contentType));
    }

    public Task<bool> DeleteAsync(
        string storageRef,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveExistingFullPath(storageRef);
        if (fullPath != null && File.Exists(fullPath))
        {
            try
            {
                File.Delete(fullPath);
                _logger.LogInformation("Deleted merchant document from storage: {StorageRef}", storageRef);

                // Clean up parent directory if empty and not base directory
                var parentDir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrWhiteSpace(parentDir) &&
                    !string.Equals(parentDir, _basePath, StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(parentDir) &&
                    !Directory.EnumerateFileSystemEntries(parentDir).Any())
                {
                    try
                    {
                        Directory.Delete(parentDir);
                        _logger.LogInformation("Removed empty storage folder: {Dir}", parentDir);
                    }
                    catch { }
                }

                return Task.FromResult(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to delete storage file: {StorageRef}", storageRef);
                return Task.FromResult(false);
            }
        }

        return Task.FromResult(false);
    }

    public bool Exists(string storageRef)
    {
        return ResolveExistingFullPath(storageRef) != null;
    }

    private string? ResolveExistingFullPath(string storageRef)
    {
        try
        {
            var primaryPath = GetSecureFullPath(storageRef);
            if (File.Exists(primaryPath))
            {
                return primaryPath;
            }

            // Fallback: Check previous App_Data directory in case the document was saved prior to changing DocumentPath
            var fallbackBase = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "App_Data", "merchant-documents"));
            var normalized = storageRef.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            var fallbackPath = Path.GetFullPath(Path.Combine(fallbackBase, normalized));
            if (fallbackPath.StartsWith(fallbackBase, StringComparison.OrdinalIgnoreCase) && File.Exists(fallbackPath))
            {
                return fallbackPath;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to resolve file path for storage reference: {StorageRef}", storageRef);
        }

        return null;
    }

    private string GetSecureFullPath(string relativeRef)
    {
        var normalized = relativeRef.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(_basePath, normalized));

        if (!fullPath.StartsWith(_basePath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Invalid path traversal detected in file storage reference.");
        }

        return fullPath;
    }

    private static string SanitizePathPart(string part)
    {
        var invalids = Path.GetInvalidFileNameChars().Concat(Path.GetInvalidPathChars()).Distinct().ToArray();
        var clean = string.Concat(part.Split(invalids, StringSplitOptions.RemoveEmptyEntries)).Trim().TrimEnd('.');
        return string.IsNullOrWhiteSpace(clean) ? "general" : clean.Replace("..", string.Empty).Trim();
    }

    private static string SanitizeFileName(string fileName)
    {
        var baseName = Path.GetFileName(fileName);
        var invalids = Path.GetInvalidFileNameChars();
        var clean = string.Concat(baseName.Split(invalids, StringSplitOptions.RemoveEmptyEntries)).Trim();
        return string.IsNullOrWhiteSpace(clean) ? $"doc_{DateTime.UtcNow.Ticks}.dat" : clean.Replace("..", string.Empty).Trim();
    }

    private static string ResolveContentType(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext switch
        {
            ".pdf" => "application/pdf",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
    }
}
