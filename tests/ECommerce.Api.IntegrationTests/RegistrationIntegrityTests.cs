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
    [InlineData(true, Explicit = true)]
    public async Task Cor07_RoleAssignmentFailureLeavesNoIdentityAndAllowsRegistrationAgain(bool throws)
    {
        var ct = TestContext.Current.CancellationToken;
        var registration = ApiRequests.NewRegistration();
        using var client = fixture.CreateClient();
        int? createdId = null;
        bool? committedBeforeRole = null;
        fixture.Diagnostics.Drain();
        fixture.Probes.RegistrationEmail = registration.Email;
        fixture.Probes.BeforeCustomerRole = async (registrationDb, id) =>
        {
            Assert.True(await registrationDb.Users.AnyAsync(row => row.Id == id && row.Email == registration.Email, ct));
            Assert.False(await registrationDb.UserRoles.AnyAsync(row => row.UserId == id, ct));
            if (registrationDb.Database.CurrentTransaction is null && System.Transactions.Transaction.Current is null)
            {
                // Observe external visibility without blocking on an uncommitted write after a future atomicity fix.
                await using var before = fixture.OpenVerificationContext();
                committedBeforeRole = await before.Users.AnyAsync(row => row.Id == id, ct);
            }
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
        await using var db = fixture.OpenVerificationContext();
        var residualUser = await db.Users.AnyAsync(row => row.Id == createdId, ct);
        var residualRole = await db.UserRoles.AnyAsync(row => row.UserId == createdId, ct);
        using var retry = await client.PostAsJsonAsync("/api/auth/register", registration, ct);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Role failure mode: {(throws ? "exception" : "failed IdentityResult")}. " +
            $"Externally visible before role assignment: {committedBeforeRole?.ToString() ?? "inside transaction"}. " +
            $"Committed residual user: {residualUser}. " +
            $"Committed residual role: {residualRole}. Retry HTTP {(int)retry.StatusCode}. " +
            $"Server exceptions: {string.Join("; ", fixture.Diagnostics.Drain())}");
        Assert.False(residualRole);
        Assert.False(residualUser);
        var account = await retry.ReadAsync<ECommerce.Application.DTOs.Auth.AuthResponseDto>(HttpStatusCode.OK);
        Assert.Equal(new[] { "Customer" }, account.Roles);
        Assert.Equal(1, await db.UserRoles.CountAsync(row => row.UserId == account.UserId, ct));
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
