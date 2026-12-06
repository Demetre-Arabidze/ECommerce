using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Auth;
using ECommerce.Application.DTOs.Users;
using ECommerce.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class LoginProtectionTests(ApiFixture fixture)
{
    private const string Login = "/api/auth/login";
    private const string Invalid = "Invalid email or password.";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Customer")]
    [InlineData("StoreManager")]
    [InlineData("Admin")]
    public async Task FifthFailureLocksAccountUntilExpiryWithoutRevokingIssuedSession(string role)
    {
        var account = await fixture.SeedIdentityAsync(role);
        using var client = fixture.CreateClient();
        var issued = await client.LoginAsync(account);
        var wrongPassword = ApiRequests.NewRegistration().Password;

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await ExpectDeniedAsync(client, account.Email, wrongPassword);
            await using var db = fixture.OpenVerificationContext();
            var state = await db.Users.AsNoTracking().SingleAsync(user => user.Id == issued.UserId, Ct);
            Assert.True(state.LockoutEnabled);
            if (attempt < 5)
            {
                Assert.Equal(attempt, state.AccessFailedCount);
                Assert.Null(state.LockoutEnd);
            }
            else
            {
                Assert.Equal(0, state.AccessFailedCount);
                Assert.NotNull(state.LockoutEnd);
                Assert.InRange(state.LockoutEnd.Value, DateTimeOffset.UtcNow.AddMinutes(4), DateTimeOffset.UtcNow.AddMinutes(5));
            }
        }

        await ExpectDeniedAsync(client, account.Email, account.Password);
        client.UseBearer(issued.Token);
        Assert.Equal(issued.UserId, (await client.GetAsync<UserProfileDto>("/api/users/me")).Id);

        await using var scope = fixture.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(account.Email);
        Assert.NotNull(user);
        Assert.True((await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(-1))).Succeeded);

        var login = await client.LoginAsync(account);
        client.UseBearer(login.Token);
        Assert.Equal(issued.UserId, (await client.GetAsync<UserProfileDto>("/api/users/me")).Id);
        Assert.Equal(new[] { role }, login.Roles);
    }

    [Fact]
    public async Task SuccessfulLoginClearsPartialFailureCount()
    {
        var account = await fixture.SeedIdentityAsync("Customer");
        using var client = fixture.CreateClient();
        await ExpectDeniedAsync(client, account.Email, ApiRequests.NewRegistration().Password);
        var login = await client.LoginAsync(account);
        await using var db = fixture.OpenVerificationContext();
        var saved = await db.Users.AsNoTracking().SingleAsync(row => row.Id == login.UserId, Ct);
        Assert.Equal(0, saved.AccessFailedCount);
        Assert.Null(saved.LockoutEnd);
    }

    [Fact]
    public async Task RealEndpointPoliciesThrottleAndRecoverIndependentlyAndIgnoreForwardedFor()
    {
        const int windowSeconds = 6;
        var account = await fixture.SeedIdentityAsync("Customer");
        await using var host = fixture.CreateRateLimitHost(loginLimit: 3, registrationLimit: 1, windowSeconds);
        using var client = host.CreateApiClient();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));

        async Task<HttpResponseMessage> InvalidRequestAsync(string path, int source)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = JsonContent.Create(new { })
            };
            request.Headers.Add("X-Forwarded-For", $"192.0.2.{source}");
            request.Headers.Add("Origin", "http://localhost:4200");
            return await client.SendAsync(request, deadline.Token);
        }

        using var warmup = await client.GetAsync("/api/categories", deadline.Token);
        Assert.Equal(HttpStatusCode.OK, warmup.StatusCode);
        var issued = await client.LoginAsync(account);
        using var one = await InvalidRequestAsync(Login, 1);
        using var two = await InvalidRequestAsync(Login, 2);
        using var rate = await InvalidRequestAsync(Login, 3);
        Assert.Equal(HttpStatusCode.BadRequest, one.StatusCode);
        Assert.Equal("application/problem+json", one.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.BadRequest, two.StatusCode);
        await rate.ExpectErrorAsync(HttpStatusCode.TooManyRequests, "Too many authentication requests. Try again shortly.");
        Assert.InRange(rate.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0, 1, windowSeconds);
        Assert.Contains("Retry-After", rate.Headers.GetValues("Access-Control-Expose-Headers"));

        using var register = await InvalidRequestAsync("/api/auth/register", 4);
        using var registerRate = await InvalidRequestAsync("/api/auth/register", 5);
        Assert.Equal(HttpStatusCode.BadRequest, register.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, registerRate.StatusCode);
        using var categories = await client.GetAsync("/api/categories", deadline.Token);
        Assert.Equal(HttpStatusCode.OK, categories.StatusCode);
        client.UseBearer(issued.Token);
        using var profile = await client.GetAsync("/api/users/me", deadline.Token);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        var wait = rate.Headers.RetryAfter!.Delta!.Value;
        await Task.Delay(wait, deadline.Token);
        using var recovered = await InvalidRequestAsync(Login, 6);
        Assert.Equal(HttpStatusCode.BadRequest, recovered.StatusCode);
    }

    private static async Task ExpectDeniedAsync(HttpClient client, string email, string password)
    {
        using var response = await client.PostAsJsonAsync(Login, new LoginRequestDto { Email = email, Password = password }, Ct);
        await response.ExpectErrorAsync(HttpStatusCode.Unauthorized, Invalid);
    }
}
