namespace AllTech.Merchants.Infrastructure.Storage;

/// <summary>
/// Secure storage provider for KYB/KYC merchant compliance documents.
/// </summary>
public interface IFileStorageService
{
    /// <summary>
    /// Saves a file stream safely under the specified category directory.
    /// Returns a relative storage reference string.
    /// </summary>
    Task<string> SaveAsync(
        string subDirectory,
        string fileName,
        Stream contentStream,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves or renames an existing storage file to a new subdirectory and filename.
    /// Returns the new relative storage reference, or null if source was missing.
    /// </summary>
    Task<string?> MoveAsync(
        string sourceStorageRef,
        string targetSubDirectory,
        string targetFileName,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a read stream for the file given its storage reference.
    /// Returns null if the file does not exist.
    /// </summary>
    Task<(Stream Stream, string ContentType)?> OpenReadAsync(
        string storageRef,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the physical file specified by storage reference.
    /// </summary>
    Task<bool> DeleteAsync(
        string storageRef,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifies if the file exists physically.
    /// </summary>
    bool Exists(string storageRef);
}
