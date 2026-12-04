using AllTech.Shared.Enums;
using AllTech.Merchants.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Implementation.Services;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Exceptions;

namespace AllTech.Tests.Unit;

public class MerchantApplyTests
{
    private class FakeIdentityApiClient : IIdentityApiClient
    {
        public bool Called { get; private set; }
        public string? PassedPhone { get; private set; }

        public Task<IdentityUserResultDto> RegisterMerchantUserAsync(
            string phone,
            string? email,
            string fullName,
            string password,
            string? role = null,
            CancellationToken ct = default)
        {
            Called = true;
            PassedPhone = phone;
            return Task.FromResult(new IdentityUserResultDto(
                Guid.NewGuid(),
                phone,
                email,
                fullName,
                "Active"
            ));
        }

        public Task UpdateMerchantUserRoleAsync(Guid userId, string role, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<IdentityRoleDto>> GetRolesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<IdentityRoleDto>>([]);

        public Task AssignUserRolesAsync(Guid userId, IReadOnlyList<Guid> roleIds, CancellationToken ct = default)
            => Task.CompletedTask;
    }

        private class FakeFileStorageService : IFileStorageService
    {
        public Task<string> SaveAsync(string subDirectory, string fileName, Stream contentStream, CancellationToken cancellationToken = default)
            => Task.FromResult($"test/{fileName}");

        public Task<string?> MoveAsync(string sourceStorageRef, string targetSubDirectory, string targetFileName, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>($"test/{targetFileName}");

        public Task<(Stream Stream, string ContentType)?> OpenReadAsync(string storageRef, CancellationToken cancellationToken = default)
            => Task.FromResult<(Stream Stream, string ContentType)?>(null);

        public Task<bool> DeleteAsync(string storageRef, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public bool Exists(string storageRef)
            => true;
    }

    private static MerchantDbContext CreateInMemoryDbContext()
    {
        var options = new DbContextOptionsBuilder<MerchantDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        return new MerchantDbContext(options);
    }

    [Fact]
    public async Task ApplyAsync_SucceedsWithInstantAccess()
    {
        using var db = CreateInMemoryDbContext();
        var fakeIdentity = new FakeIdentityApiClient();
        var eventHub = new MerchantRegistrationEventHub();
        var subscription = eventHub.Subscribe();
        var service = new MerchantService(
            db,
            fakeIdentity,
            new FakeFileStorageService(),
            registrationEventHub: eventHub);

        var request = new ApplyMerchantRequest(
            FullName: "Abebe Kebede",
            BusinessName: "Lucy Coffee Export PLC",
            Email: "lucy@coffee.et",
            Phone: "+251911223344",
            Tin: "0011223344",
            Password: "Str0ng-Passw0rd!",
            IsDraft: false
        );

        var result = await service.ApplyAsync(request);

        Assert.NotNull(result);
        Assert.Equal("Lucy Coffee Export PLC", result.LegalName);
        Assert.Equal(MerchantStatus.Submitted, result.Status);
        Assert.Null(result.SupportPhone);
        Assert.True(fakeIdentity.Called);
        Assert.Equal("+251911223344", fakeIdentity.PassedPhone);

        // Verify Merchant entity in DB
        var merchant = await db.Merchants.FirstOrDefaultAsync(m => m.Id == result.Id);
        Assert.NotNull(merchant);
        Assert.Equal(MerchantStatus.Submitted, merchant.Status);
        Assert.Null(merchant.SupportPhone);
        Assert.Null(merchant.ActivatedAtUtc);
        Assert.Null(merchant.OrganizationId);

        // Verify MerchantUser in DB (has active portal access to complete onboarding)
        var user = await db.MerchantUsers.FirstOrDefaultAsync(u => u.MerchantId == result.Id);
        Assert.NotNull(user);
        Assert.Equal(MerchantUserStatus.Active, user.Status);
        Assert.Null(user.OrganizationId);

        // Verify MerchantApplication in DB (marked as Submitted awaiting compliance review)
        var application = await db.MerchantApplications.FirstOrDefaultAsync(a => a.MerchantId == result.Id);
        Assert.NotNull(application);
        Assert.Equal(MerchantApplicationStatus.Submitted, application.Status);
        Assert.Null(application.DecidedAtUtc);

        Assert.True(subscription.Reader.TryRead(out var notification));
        Assert.NotNull(notification);
        Assert.Equal(result.Id, notification.Id);
        Assert.Equal(MerchantStatus.Submitted.ToString(), notification.Status);
        eventHub.Unsubscribe(subscription.Id);
    }

    [Fact]
    public async Task ApplyAsync_WithOrganization_RegistersOrganizationAndLinksMerchant()
    {
        using var db = CreateInMemoryDbContext();
        var fakeIdentity = new FakeIdentityApiClient();
        var service = new MerchantService(db, fakeIdentity, new FakeFileStorageService());

        var request = new ApplyMerchantRequest(
            FullName: "Abebe Kebede",
            BusinessName: "Lucy Coffee Export PLC",
            Email: "lucy@coffee.et",
            Phone: "+251911223344",
            Tin: "0011223344",
            Password: "Str0ng-Passw0rd!",
            RegisterOrganization: true,
            OrganizationName: "Lucy Group Enterprise",
            OrganizationLegalName: "Lucy Group Holdings PLC"
        );

        var result = await service.ApplyAsync(request);

        Assert.NotNull(result);

        // Verify Organization was created with default Country ET
        var org = await db.Organizations.FirstOrDefaultAsync(o => o.Name == "Lucy Group Enterprise");
        Assert.NotNull(org);
        Assert.Equal("Lucy Group Holdings PLC", org.LegalName);
        Assert.Equal("ET", org.Country);

        // Verify Merchant entity links to Organization and inherits Country
        var merchant = await db.Merchants.FirstOrDefaultAsync(m => m.Id == result.Id);
        Assert.NotNull(merchant);
        Assert.Equal(org.Id, merchant.OrganizationId);
        Assert.Equal("ET", merchant.Country);

        // Verify MerchantUser links to Organization
        var user = await db.MerchantUsers.FirstOrDefaultAsync(u => u.MerchantId == result.Id);
        Assert.NotNull(user);
        Assert.Equal(org.Id, user.OrganizationId);
        Assert.False(result.JoinedExistingOrganization);
        Assert.Equal("Lucy Group Enterprise", result.OrganizationName);
    }

    [Fact]
    public async Task ApplyAsync_WithExistingOrganization_ReusesOrganizationAndReportsJoinedExisting()
    {
        using var db = CreateInMemoryDbContext();
        var fakeIdentity = new FakeIdentityApiClient();
        var service = new MerchantService(db, fakeIdentity, new FakeFileStorageService());

        var req1 = new ApplyMerchantRequest(
            FullName: "Abebe Kebede",
            BusinessName: "Lucy Coffee Branch 1",
            Email: "b1@coffee.et",
            Phone: "+251911223344",
            Tin: "0011223344",
            Password: "Str0ng-Passw0rd!",
            RegisterOrganization: true,
            OrganizationName: "Lucy Group Enterprise"
        );
        var res1 = await service.ApplyAsync(req1);
        Assert.False(res1.JoinedExistingOrganization);

        var req2 = new ApplyMerchantRequest(
            FullName: "Chala Tolosa",
            BusinessName: "Lucy Coffee Branch 2",
            Email: "b2@coffee.et",
            Phone: "+251922334455",
            Tin: "0055667788",
            Password: "Str0ng-Passw0rd!",
            RegisterOrganization: true,
            OrganizationName: "Lucy Group Enterprise"
        );
        var res2 = await service.ApplyAsync(req2);

        Assert.True(res2.JoinedExistingOrganization);
        Assert.Equal(res1.OrganizationId, res2.OrganizationId);
        Assert.Equal("Lucy Group Enterprise", res2.OrganizationName);

        var orgCount = await db.Organizations.CountAsync(o => o.Name == "Lucy Group Enterprise");
        Assert.Equal(1, orgCount);
    }

    [Fact]
    public async Task ApplyAsync_WithRegisterOrganization_RequiresOrganizationName()
    {
        using var db = CreateInMemoryDbContext();
        var fakeIdentity = new FakeIdentityApiClient();
        var service = new MerchantService(db, fakeIdentity, new FakeFileStorageService());

        var request = new ApplyMerchantRequest(
            FullName: "Abebe Kebede",
            BusinessName: "Lucy Coffee Export PLC",
            Email: "lucy@coffee.et",
            Phone: "+251911223344",
            Tin: "0011223344",
            Password: "Str0ng-Passw0rd!",
            RegisterOrganization: true,
            OrganizationName: "",
            OrganizationLegalName: ""
        );

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.ApplyAsync(request));
        Assert.Equal("merchant.organization_name_required", ex.Code);
    }

    [Theory]
    [InlineData("", "Business", "+251911223344", "Str0ng-Passw0rd!")]
    [InlineData("Contact", "", "+251911223344", "Str0ng-Passw0rd!")]
    [InlineData("Contact", "Business", "", "Str0ng-Passw0rd!")]
    [InlineData("Contact", "Business", "+251911223344", "")]
    public async Task ApplyAsync_RejectsMissingRequiredFields(string fullName, string businessName, string phone, string password)
    {
        using var db = CreateInMemoryDbContext();
        var fakeIdentity = new FakeIdentityApiClient();
        var service = new MerchantService(db, fakeIdentity, new FakeFileStorageService());

        var request = new ApplyMerchantRequest(
            FullName: fullName,
            BusinessName: businessName,
            Email: null,
            Phone: phone,
            Tin: null,
            Password: password
        );

        await Assert.ThrowsAsync<DomainException>(() => service.ApplyAsync(request));
    }

    [Fact]
    public async Task ApplyAsync_WithDuplicateTin_Throws409Conflict()
    {
        using var db = CreateInMemoryDbContext();
        var fakeIdentity = new FakeIdentityApiClient();
        var service = new MerchantService(db, fakeIdentity, new FakeFileStorageService());

        var req1 = new ApplyMerchantRequest(
            FullName: "Merchant One",
            BusinessName: "First Business PLC",
            Email: "one@test.et",
            Phone: "+251911111111",
            Tin: "1234567890",
            Password: "Str0ng-Passw0rd!"
        );
        await service.ApplyAsync(req1);

        var req2 = new ApplyMerchantRequest(
            FullName: "Merchant Two",
            BusinessName: "Second Business PLC",
            Email: "two@test.et",
            Phone: "+251922222222",
            Tin: "1234567890",
            Password: "Str0ng-Passw0rd!"
        );

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.ApplyAsync(req2));
        Assert.Equal(409, ex.StatusCode);
        Assert.Equal("merchant.tin_exists", ex.Code);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("12345678901")]
    [InlineData("123456789a")]
    public async Task ApplyAsync_WithInvalidTinFormat_Throws400BadRequest(string invalidTin)
    {
        using var db = CreateInMemoryDbContext();
        var fakeIdentity = new FakeIdentityApiClient();
        var service = new MerchantService(db, fakeIdentity, new FakeFileStorageService());

        var request = new ApplyMerchantRequest(
            FullName: "Merchant One",
            BusinessName: "First Business PLC",
            Email: "one@test.et",
            Phone: "+251911111111",
            Tin: invalidTin,
            Password: "Str0ng-Passw0rd!"
        );

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.ApplyAsync(request));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("merchant.tin_invalid", ex.Code);
    }

    [Fact]
    public async Task ApplyAsync_WithBase64EncodedCredentials_DecodesAndDoesNotLeakPersonalPhone()
    {
        using var db = CreateInMemoryDbContext();
        var fakeIdentity = new FakeIdentityApiClient();
        var service = new MerchantService(db, fakeIdentity, new FakeFileStorageService());

        // Base64 of "+251909090907" -> "KzI1MTkwOTA5MDkwNw=="
        var base64Phone = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("+251909090907"));
        // Base64 of "Str0ng-Passw0rd!" -> "U3RyMG5nLVBhc3N3MHJkIQ=="
        var base64Password = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("Str0ng-Passw0rd!"));

        var request = new ApplyMerchantRequest(
            FullName: "Abebe Kebede",
            BusinessName: "Lucy Coffee Export PLC",
            Email: "lucy@coffee.et",
            Phone: base64Phone,
            Tin: "0011223344",
            Password: base64Password,
            IsDraft: false
        );

        var result = await service.ApplyAsync(request);

        Assert.NotNull(result);
        Assert.Null(result.SupportPhone);
        Assert.True(fakeIdentity.Called);
        Assert.Equal("+251909090907", fakeIdentity.PassedPhone);

        var merchant = await db.Merchants.FirstOrDefaultAsync(m => m.Id == result.Id);
        Assert.NotNull(merchant);
        Assert.Null(merchant.SupportPhone);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsUnmaskedSupportPhoneForCheckoutAndSettings()
    {
        using var db = CreateInMemoryDbContext();
        var fakeIdentity = new FakeIdentityApiClient();
        var service = new MerchantService(db, fakeIdentity, new FakeFileStorageService());

        var request = new ApplyMerchantRequest(
            FullName: "Abebe Kebede",
            BusinessName: "Lucy Coffee Export PLC",
            Email: "lucy@coffee.et",
            Phone: "+251911223344",
            Tin: "0011223344",
            Password: "Str0ng-Passw0rd!",
            IsDraft: false
        );

        var applied = await service.ApplyAsync(request);
        var merchant = await db.Merchants.FirstAsync(m => m.Id == applied.Id);
        merchant.SupportPhone = "+251911000000";
        await db.SaveChangesAsync();

        var detail = await service.GetByIdAsync(applied.Id);
        Assert.NotNull(detail);
        Assert.Equal("+251911000000", detail.SupportPhone);
    }
}
