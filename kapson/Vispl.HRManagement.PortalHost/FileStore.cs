using System.Globalization;
using Vispl.HRManagement.BM.ITF.Shared;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.PortalApi;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.PortalHost;

/// <summary>
/// Uploaded photos and documents. The script keeps only a file's address (Documents.FileURL, Employee.ProfilePhoto) and has
/// no table of files, so a file's number is taken from its random name and needs no row of its own.
/// </summary>
public sealed class FileStore : IMediaStorage, IMediaAssetRepository
{
    private const int IdDigits = 15; // 60 bits, so it always fits a positive long.
    private readonly string _root;

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf", [".png"] = "image/png", [".jpg"] = "image/jpeg", [".webp"] = "image/webp", [".gif"] = "image/gif",
        [".doc"] = "application/msword", [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
    };

    public FileStore(IConfiguration configuration, IWebHostEnvironment environment)
    {
        _root = Path.GetFullPath(configuration["MediaStorage:RootPath"] ?? ".data/media", environment.ContentRootPath);
        Directory.CreateDirectory(_root);
    }

    public async Task<string> SaveAsync(string tenantKey, string storedFileName, Stream content, CancellationToken cancellationToken = default)
    {
        await using var file = new FileStream(Resolve(storedFileName), FileMode.CreateNew, FileAccess.Write);
        await content.CopyToAsync(file, cancellationToken);
        return storedFileName;
    }

    public Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default) =>
        Task.FromResult<Stream>(File.OpenRead(Resolve(storagePath)));

    public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        File.Delete(Resolve(storagePath));
        return Task.CompletedTask;
    }

    public Task<long> AddAsync(MediaAssetRecord asset, CancellationToken cancellationToken = default) =>
        Task.FromResult(long.Parse(asset.StoredFileName[..IdDigits], NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    public Task<MediaAssetRecord?> GetByIdAsync(long id, CancellationToken cancellationToken = default) => Task.FromResult(Find(id));

    public Task<IReadOnlyList<MediaAssetRecord>> GetAllAsync(string tenantKey, CancellationToken cancellationToken = default) => throw new NotConnectedException();

    public MediaAssetRecord? Find(long id)
    {
        var file = id <= 0 ? null : new DirectoryInfo(_root).EnumerateFiles(id.ToString($"x{IdDigits}", CultureInfo.InvariantCulture) + "*").FirstOrDefault();
        return file is null ? null : new MediaAssetRecord
        {
            Id = id, TenantKey = "", OriginalFileName = file.Name, StoredFileName = file.Name, StoragePath = file.Name,
            ContentType = ContentTypes.GetValueOrDefault(file.Extension, "application/octet-stream"), Length = file.Length, CreatedUtc = file.CreationTimeUtc
        };
    }

    public static long? IdFromUrl(string? url) =>
        url is not null && url.StartsWith("/media/", StringComparison.Ordinal) && long.TryParse(url["/media/".Length..], out var id) ? id : null;

    private string Resolve(string name) => Path.GetFileName(name) == name && name.Length > 0
        ? Path.Combine(_root, name)
        : throw new InvalidOperationException("Invalid file name.");
}

/// <summary>
/// The script's Aadhaar and bank columns are length- and digit-checked, so an encrypted value cannot be stored in them.
/// Values pass through unchanged; screens still only ever receive the last four digits.
/// </summary>
public sealed class PlainValueProtector : ISensitiveValueProtector
{
    public string Protect(string purpose, string value) => value;

    public string Unprotect(string purpose, string protectedValue) => protectedValue;
}

/// <summary>Salary structures are connected with the salary screens; until then no grade has one.</summary>
public sealed class NoGradeSalaries
{
    public Task<IReadOnlyList<GradeSalaryRecord>> GetAllAsync(string tenantKey, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GradeSalaryRecord>>([]);
}

/// <summary>The script has no table of company bank accounts, so there are none to choose from.</summary>
public sealed class NoCompanyAccounts
{
    public Task<IReadOnlyList<CompanyBankAccountRecord>> GetCompanyAccountsAsync(string tenantKey, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CompanyBankAccountRecord>>([]);
}
