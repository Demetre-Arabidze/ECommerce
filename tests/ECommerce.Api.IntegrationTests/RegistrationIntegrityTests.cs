using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class RegistrationIntegrityTests(ApiFixture fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cor07_RoleAssignmentFailureLeavesNoIdentityAndAllowsRegistrationAgain(bool throws)
    {
        var ct = TestContext.Current.CancellationToken;
        var registration = ApiRequests.NewRegistration();
        var unrelated = await fixture.SeedIdentityAsync("Customer");
        using var client = fixture.CreateClient();
        int? createdId = null;
        int? externallyVisible = null;
        fixture.Diagnostics.Drain();
        fixture.Probes.RegistrationEmail = registration.Email;
        fixture.Probes.BeforeCustomerRole = async (registrationDb, id) =>
        {
            Assert.True(await registrationDb.Users.AnyAsync(row => row.Id == id && row.Email == registration.Email, ct));
            Assert.False(await registrationDb.UserRoles.AnyAsync(row => row.UserId == id, ct));
            Assert.NotNull(registrationDb.Database.CurrentTransaction);
            await using var before = fixture.OpenVerificationContext();
            before.Database.SetCommandTimeout(TimeSpan.FromSeconds(5));
            // A separate committed reader skips locked rows and can distinguish rollback
            // of the original insert from deletion of a previously committed account.
            externallyVisible = await before.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM [AspNetUsers] WITH (READPAST, READCOMMITTEDLOCK) WHERE [Id] = {id}
                """).SingleAsync(ct);
            createdId = id;
            if (throws)
            {
                throw new InvalidOperationException("Synthetic exception assigning Customer role.");
            }
        };

        try
        {
            using var failed = await client.PostAsJsonAsync("/api/auth/register", registration, ct);
            await failed.ExpectErrorAsync(HttpStatusCode.InternalServerError, "An unexpected error occurred.");
        }
        finally
        {
            fixture.Probes.BeforeCustomerRole = null;
            fixture.Probes.RegistrationEmail = null;
        }

        Assert.NotNull(createdId);
        Assert.Equal(0, externallyVisible);
        await using var db = fixture.OpenVerificationContext();
        var residualUser = await db.Users.AnyAsync(row => row.Id == createdId, ct);
        var residualRole = await db.UserRoles.AnyAsync(row => row.UserId == createdId, ct);
        using var retry = await client.PostAsJsonAsync("/api/auth/register", registration, ct);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Role failure mode: {(throws ? "exception" : "failed IdentityResult")}. " +
            $"Committed account rows visible before role assignment: {externallyVisible}. " +
            $"Committed residual user: {residualUser}. " +
            $"Committed residual role: {residualRole}. Retry HTTP {(int)retry.StatusCode}. " +
            $"Server exceptions: {string.Join("; ", fixture.Diagnostics.Drain())}");
        Assert.False(residualRole);
        Assert.False(residualUser);
        var account = await retry.ReadAsync<ECommerce.Application.DTOs.Auth.AuthResponseDto>(HttpStatusCode.OK);
        Assert.Equal(new[] { "Customer" }, account.Roles);
        Assert.Equal(1, await db.UserRoles.CountAsync(row => row.UserId == account.UserId, ct));
        Assert.True(await db.Users.AnyAsync(row => row.Email == unrelated.Email && row.IsActive, ct));
    }

    [Fact]
    public async Task ConcurrentDuplicateRegistrationCreatesOneCustomerAndReturnsConflict()
    {
        var ct = TestContext.Current.CancellationToken;
        var account = ApiRequests.NewRegistration();
        var variant = ApiRequests.NewRegistration();
        variant.Email = account.Email.ToUpperInvariant();
        using var first = fixture.CreateClient();
        using var second = fixture.CreateClient();

        var outcome = await fixture.AtRegistrationLockAsync(
            token => first.PostAsJsonAsync("/api/auth/register", account, token),
            token => second.PostAsJsonAsync("/api/auth/register", variant, token));
        outcome.ExpectOneAccepted(HttpStatusCode.OK, HttpStatusCode.Conflict);

        await using var db = fixture.OpenVerificationContext();
        var user = await db.Users.SingleAsync(row => row.NormalizedEmail == variant.Email, ct);
        var role = await (from membership in db.UserRoles
                          join candidate in db.Roles on membership.RoleId equals candidate.Id
                          where membership.UserId == user.Id
                          select candidate.Name).SingleAsync(ct);
        Assert.Equal("Customer", role);
    }

    [Fact]
    public async Task SyntheticLoginSucceedsForSequentialAndBoundedConcurrentRequests()
    {
        const int sequential = 6;
        const int parallel = 4;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        var registration = await fixture.SeedIdentityAsync("Customer");
        var login = new ECommerce.Application.DTOs.Auth.LoginRequestDto
        {
            Email = registration.Email,
            Password = registration.Password
        };
        fixture.Diagnostics.Drain();

        async Task<HttpStatusCode> AttemptAsync()
        {
            using var client = fixture.CreateClient();
            using var response = await client.PostAsJsonAsync("/api/auth/login", login, deadline.Token);
            return response.StatusCode;
        }

        var statuses = new List<HttpStatusCode>(sequential + parallel);
        for (var i = 0; i < sequential; i++)
        {
            statuses.Add(await AttemptAsync());
        }
        statuses.AddRange(await Task.WhenAll(Enumerable.Range(0, parallel).Select(_ => AttemptAsync())));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{sequential} sequential + {parallel} concurrent login statuses: {string.Join(", ", statuses.Select(status => (int)status))}. " +
            $"Server exceptions: {string.Join("; ", fixture.Diagnostics.Drain())}");
        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.OK, status));
    }
}
