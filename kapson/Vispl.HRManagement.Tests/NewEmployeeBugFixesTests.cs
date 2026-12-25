using Vispl.HRManagement.BM.Admin;
using Vispl.HRManagement.DL.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.VO.Admin;
using Xunit;

namespace Vispl.HRManagement.Tests;

public sealed class NewEmployeeBugFixesTests
{
    [Fact]
    public void ValidateEmploymentDates_flags_only_future_DOB_and_not_valid_DOJ()
    {
        var today = new DateOnly(2026, 12, 21);
        var futureDob = new DateOnly(2027, 10, 14);

        var issue = EmployeeWorkspaceService.ValidateEmploymentDates(futureDob, today, today);

        Assert.NotNull(issue);
        Assert.Equal("Date of Birth", issue.Value.Field);
        Assert.Equal("DOB_FUTURE", issue.Value.Code);
    }

    [Fact]
    public void ValidateEmploymentDates_flags_only_underage_DOB_and_not_valid_DOJ()
    {
        var today = new DateOnly(2026, 12, 21);
        var underageDob = new DateOnly(2015, 5, 10);

        var issue = EmployeeWorkspaceService.ValidateEmploymentDates(underageDob, today, today);

        Assert.NotNull(issue);
        Assert.Equal("Date of Birth", issue.Value.Field);
        Assert.Equal("DOB_UNDERAGE", issue.Value.Code);
    }

    [Fact]
    public void ValidateEmploymentDates_flags_DOJ_when_DOB_is_valid_but_DOJ_is_before_18()
    {
        var today = new DateOnly(2026, 12, 21);
        var validDob = new DateOnly(2000, 6, 15);
        var tooEarlyDoj = new DateOnly(2015, 1, 1);

        var issue = EmployeeWorkspaceService.ValidateEmploymentDates(validDob, tooEarlyDoj, today);

        Assert.NotNull(issue);
        Assert.Equal("Date of Joining", issue.Value.Field);
        Assert.Equal("DOJ_BEFORE_18", issue.Value.Code);
    }

    [Fact]
    public void ValidateEmploymentDates_passes_when_DOB_and_DOJ_are_valid()
    {
        var today = new DateOnly(2026, 12, 21);
        var validDob = new DateOnly(1998, 5, 19);

        var issue = EmployeeWorkspaceService.ValidateEmploymentDates(validDob, today, today);

        Assert.Null(issue);
    }

    [Theory]
    [InlineData("hrms", "Kapson", "abc123.png", "hrms/kapson/abc123.png")]
    [InlineData("/hrms/", "KAPSON", "photo.jpg", "hrms/kapson/photo.jpg")]
    [InlineData("", "kapson", "pic.webp", "kapson/pic.webp")]
    public void AzureBlobMediaStorage_ResolveBlobPath_builds_clean_posix_paths(
        string prefix, string tenant, string fileName, string expected)
    {
        Assert.Equal(expected, AzureBlobMediaStorage.ResolveBlobPath(prefix, tenant, fileName));
    }

    [Theory]
    [InlineData("../kapson", "a.png")]
    [InlineData("kapson", "../secret.png")]
    [InlineData("kapson/sub", "a.png")]
    public void AzureBlobMediaStorage_ResolveBlobPath_rejects_traversal(string tenant, string fileName)
    {
        Assert.Throws<ArgumentException>(() => AzureBlobMediaStorage.ResolveBlobPath("hrms", tenant, fileName));
    }

    [Fact]
    public async Task MediaLibraryService_OpenReadAsync_returns_null_when_blob_is_missing()
    {
        var svc = new MediaLibraryService(new SingleAssetRepo(), new MissingBlobStorage());

        var result = await svc.OpenReadAsync(42);

        Assert.Null(result);
    }

    private sealed class SingleAssetRepo : IMediaAssetRepository
    {
        public Task<IReadOnlyList<MediaAssetRecord>> GetAllAsync(string tenantKey, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MediaAssetRecord>>([]);

        public Task<MediaAssetRecord?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult<MediaAssetRecord?>(new MediaAssetRecord
            {
                Id = id,
                TenantKey = "kapson",
                OriginalFileName = "avatar.png",
                StoredFileName = "avatar.png",
                StoragePath = "hrms/kapson/avatar.png",
                ContentType = "image/png",
                Length = 128
            });

        public Task<long> AddAsync(MediaAssetRecord record, CancellationToken cancellationToken = default) =>
            Task.FromResult(1L);
    }

    private sealed class MissingBlobStorage : IMediaStorage
    {
        public Task<string> SaveAsync(string tenantKey, string storedFileName, Stream content, CancellationToken cancellationToken = default) =>
            Task.FromResult($"{tenantKey}/{storedFileName}");

        public Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default) =>
            throw new FileNotFoundException("Blob missing", storagePath);

        public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
