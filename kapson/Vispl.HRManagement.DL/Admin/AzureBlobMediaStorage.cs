using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Configuration;
using Vispl.HRManagement.DL.ITF.Admin;

namespace Vispl.HRManagement.DL.Admin;

/// <summary>
/// Persists employee profile photos and HR documents in Azure Blob Storage
/// (private container, streamed through /media/{id}) so uploads survive
/// stateless Linux App Service deployments and restarts.
/// </summary>
public sealed class AzureBlobMediaStorage : IMediaStorage
{
    private readonly BlobContainerClient _container;
    private readonly string _blobPrefix;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private volatile bool _containerReady;

    public AzureBlobMediaStorage(IConfiguration configuration)
    {
        var connectionString = configuration["MediaStorage:ConnectionString"];
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = configuration.GetConnectionString("BlobStorage");
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Azure Blob media storage requires MediaStorage:ConnectionString (or ConnectionStrings:BlobStorage).");
        }

        var containerName = (configuration["MediaStorage:ContainerName"] ?? "media").Trim().ToLowerInvariant();
        _blobPrefix = (configuration["MediaStorage:BlobPrefix"] ?? "hrms").Trim().Trim('/');
        _container = new BlobServiceClient(connectionString).GetBlobContainerClient(containerName);
    }

    public async Task<string> SaveAsync(
        string tenantKey,
        string storedFileName,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        await EnsureContainerAsync(cancellationToken);

        var blobPath = ResolveBlobPath(_blobPrefix, tenantKey, storedFileName);
        var blob = _container.GetBlobClient(blobPath);

        if (content.CanSeek)
        {
            content.Position = 0;
        }

        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders
            {
                ContentType = GuessContentType(storedFileName)
            }
        };

        await blob.UploadAsync(content, options, cancellationToken);
        return blobPath;
    }

    public async Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var blobPath = NormalizeExistingPath(storagePath);
        var blob = _container.GetBlobClient(blobPath);

        try
        {
            return await blob.OpenReadAsync(new BlobOpenReadOptions(allowModifications: false), cancellationToken);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            throw new FileNotFoundException($"Media blob '{blobPath}' was not found in Azure Blob Storage.", blobPath, ex);
        }
    }

    public async Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var blobPath = NormalizeExistingPath(storagePath);
        var blob = _container.GetBlobClient(blobPath);
        await blob.DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots, cancellationToken: cancellationToken);
    }

    public static string ResolveBlobPath(string? prefix, string tenantKey, string storedFileName)
    {
        var cleanTenant = SanitizeSegment(tenantKey, nameof(tenantKey)).ToLowerInvariant();
        var cleanFile = SanitizeSegment(storedFileName, nameof(storedFileName));
        var cleanPrefix = (prefix ?? string.Empty).Trim().Trim('/');

        return string.IsNullOrWhiteSpace(cleanPrefix)
            ? $"{cleanTenant}/{cleanFile}"
            : $"{cleanPrefix}/{cleanTenant}/{cleanFile}";
    }

    private async Task EnsureContainerAsync(CancellationToken cancellationToken)
    {
        if (_containerReady)
        {
            return;
        }

        await _initLock.WaitAsync(cancellationToken);
        try
        {
            if (!_containerReady)
            {
                await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
                _containerReady = true;
            }
        }
        finally
        {
            _initLock.Release();
        }
    }

    private static string NormalizeExistingPath(string storagePath)
    {
        var normalized = (storagePath ?? string.Empty).Replace('\\', '/').Trim().TrimStart('/');
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Contains("..", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Invalid media storage path.");
        }

        return normalized;
    }

    private static string SanitizeSegment(string value, string paramName)
    {
        var trimmed = (value ?? string.Empty).Trim().Replace('\\', '/');
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Contains('/') || trimmed.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid media storage path segment.", paramName);
        }

        return trimmed;
    }

    private static string GuessContentType(string fileName) =>
        Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".svg" => "image/svg+xml",
            ".pdf" => "application/pdf",
            ".doc" => "application/msword",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => "application/octet-stream"
        };
}
