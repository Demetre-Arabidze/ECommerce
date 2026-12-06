using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Auth;
using ECommerce.Application.DTOs.Users;
using ECommerce.Infrastructure.Configuration;
using ECommerce.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class AuthenticationTests(ApiFixture fixture)
{
    private static CancellationToken TestCancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RegistrationCreatesCustomerRoleMembershipAndReturnsAnAcceptedToken()
    {
        using var customer = fixture.CreateClient();
        var account = ApiRequests.NewRegistration();

        var registration = await customer.RegisterAsync(account);
        customer.UseBearer(registration.Token);
        var profile = await customer.GetAsync<UserProfileDto>("/api/users/me");

        Assert.True(registration.UserId > 0);
        Assert.Equal(account.Email, registration.Email);
        Assert.Equal(new[] { "Customer" }, registration.Roles);
        Assert.Equal(registration.UserId, profile.Id);
        Assert.Equal(account.FirstName, profile.FirstName);
        Assert.Equal(account.LastName, profile.LastName);
        Assert.Equal(account.Email, profile.Email);
        Assert.Equal(new[] { "Customer" }, profile.Roles);

        await using var scope = fixture.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(account.Email);
        Assert.NotNull(user);
        Assert.Equal(registration.UserId, user.Id);
        Assert.Equal(new[] { "Customer" }, await users.GetRolesAsync(user));
        var token = new JwtSecurityTokenHandler().ReadJwtToken(registration.Token);
        Assert.Contains(AccountSecurityVersion.ClaimType, token.Claims.Select(claim => claim.Type));
        var exposesStamp = token.Claims.Any(claim => claim.Value == user.SecurityStamp);
        Assert.False(exposesStamp, "The token must omit the raw security stamp.");
    }

    [Fact]
    public async Task LoginTokenAuthenticatesTheSeededCustomer()
    {
        var account = await fixture.SeedIdentityAsync("Customer");
        using var customer = fixture.CreateClient();

        var login = await customer.LoginAsync(account);
        customer.UseBearer(login.Token);
        var profile = await customer.GetAsync<UserProfileDto>("/api/users/me");

        Assert.Equal(login.UserId, profile.Id);
        Assert.Equal(account.Email, profile.Email);
        Assert.Equal(new[] { "Customer" }, login.Roles);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvalidCredentialsReturnTheExistingUnauthorizedError(bool knownAccount)
    {
        var account = knownAccount ? await fixture.SeedIdentityAsync("Customer") : ApiRequests.NewRegistration();
        using var client = fixture.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
        {
            Email = account.Email,
            Password = $"Wrong1-{Guid.NewGuid():N}"
        }, TestCancellation);

        await response.ExpectErrorAsync(HttpStatusCode.Unauthorized, "Invalid email or password.");
    }

    [Fact]
    public async Task AnonymousProfileRequestIsChallenged()
    {
        using var client = fixture.CreateClient();
        using var response = await client.GetAsync("/api/users/me", TestCancellation);

        await response.ExpectChallengeAsync();
    }

    [Fact]
    public async Task InvalidBearerTokenIsChallenged()
    {
        using var client = fixture.CreateClient();
        client.UseBearer("invalid-token");
        using var response = await client.GetAsync("/api/users/me", TestCancellation);

        await response.ExpectChallengeAsync();
    }

    [Fact]
    public async Task CorrectlySignedExpiredTokenIsChallenged()
    {
        var account = await fixture.SeedIdentityAsync("Customer");
        using var client = fixture.CreateClient();
        var login = await client.LoginAsync(account);
        using var scope = fixture.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<IOptions<JwtSettings>>().Value;
        var handler = new JwtSecurityTokenHandler();
        var issued = handler.ReadJwtToken(login.Token);
        var expired = new JwtSecurityToken(issued.Issuer, settings.Audience,
            claims: issued.Claims.Where(claim => claim.Type != JwtRegisteredClaimNames.Exp &&
                claim.Type != JwtRegisteredClaimNames.Iat && claim.Type != JwtRegisteredClaimNames.Nbf),
            expires: DateTime.UtcNow.AddMinutes(-5),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Convert.FromBase64String(settings.Secret)), SecurityAlgorithms.HmacSha256));
        client.UseBearer(handler.WriteToken(expired));

        using var response = await client.GetAsync("/api/users/me", TestCancellation);

        await response.ExpectChallengeAsync();
    }

    [Fact]
    public async Task DuplicateRegistrationReturnsConflictAndKeepsOneAccount()
    {
        using var client = fixture.CreateClient();
        var account = ApiRequests.NewRegistration();
        await client.RegisterAsync(account);

        using var duplicate = await client.PostAsJsonAsync("/api/auth/register", account, TestCancellation);

        await duplicate.ExpectErrorAsync(HttpStatusCode.Conflict, "An account with this email already exists.");
        await using var db = fixture.OpenVerificationContext();
        Assert.Equal(1, await db.Users.CountAsync(user => user.Email == account.Email, TestCancellation));
    }
}
