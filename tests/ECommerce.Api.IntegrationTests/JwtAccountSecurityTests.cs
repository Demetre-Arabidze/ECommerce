using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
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
public sealed class JwtAccountSecurityTests(ApiFixture fixture)
{
    private const string Profile = "/api/users/me";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LegacyOrWronglySignedTokenIsRejected(bool wrongSignature)
    {
        var account = await fixture.SeedIdentityAsync("Customer");
        using var client = fixture.CreateClient();
        var login = await client.LoginAsync(account);
        client.UseBearer(login.Token);
        Assert.Equal(login.UserId, (await client.GetAsync<UserProfileDto>(Profile)).Id);

        await using var scope = fixture.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<IOptions<JwtSettings>>().Value;
        var handler = new JwtSecurityTokenHandler();
        var issued = handler.ReadJwtToken(login.Token);
        var claims = issued.Claims.Where(claim => claim.Type is not ("iss" or "aud" or "exp" or "nbf" or "iat")
            && (wrongSignature || claim.Type != AccountSecurityVersion.ClaimType));
        var key = wrongSignature ? RandomNumberGenerator.GetBytes(32) : Convert.FromBase64String(settings.Secret);
        var alternate = new JwtSecurityToken(issued.Issuer, settings.Audience, claims,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256));

        client.UseBearer(handler.WriteToken(alternate));
        using var response = await client.GetAsync(Profile, Ct);
        await response.ExpectChallengeAsync();
    }

    [Fact]
    public async Task OnlySuccessfulPasswordChangeRevokesExistingTokensAndNewCredentialsWork()
    {
        var account = await fixture.SeedIdentityAsync("Customer");
        using var client = fixture.CreateClient();
        using var unrelated = await fixture.SignInAsync("Customer");
        var first = await client.LoginAsync(account);
        var second = await client.LoginAsync(account);
        client.UseBearer(first.Token);
        var newPassword = ApiRequests.NewRegistration().Password;

        using var failed = await ChangePasswordAsync(client, ApiRequests.NewRegistration().Password, newPassword);
        await failed.ExpectErrorAsync(HttpStatusCode.BadRequest, "Current password is incorrect.");
        Assert.Equal(first.UserId, (await client.GetAsync<UserProfileDto>(Profile)).Id);

        using var changed = await ChangePasswordAsync(client, account.Password, newPassword);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        foreach (var token in new[] { first.Token, second.Token })
        {
            client.UseBearer(token);
            using var revoked = await client.GetAsync(Profile, Ct);
            await revoked.ExpectChallengeAsync();
        }

        using var loginWithOldPassword = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequestDto { Email = account.Email, Password = account.Password }, Ct);
        await loginWithOldPassword.ExpectErrorAsync(HttpStatusCode.Unauthorized, "Invalid email or password.");
        account.Password = newPassword;
        var renewed = await client.LoginAsync(account);
        client.UseBearer(renewed.Token);
        Assert.Equal(first.UserId, (await client.GetAsync<UserProfileDto>(Profile)).Id);
        Assert.NotEqual(first.UserId, (await unrelated.GetAsync<UserProfileDto>(Profile)).Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisabledOrDeletedAccountCannotKeepUsingItsToken(bool delete)
    {
        var account = await fixture.SeedIdentityAsync("Customer");
        using var client = fixture.CreateClient();
        var login = await client.LoginAsync(account);
        client.UseBearer(login.Token);

        await using var scope = fixture.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(account.Email);
        Assert.NotNull(user);
        user.IsActive = false;
        var result = delete ? await users.DeleteAsync(user) : await users.UpdateAsync(user);
        Assert.True(result.Succeeded);

        using var revoked = await client.GetAsync(Profile, Ct);
        await revoked.ExpectChallengeAsync();
        using var denied = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequestDto { Email = account.Email, Password = account.Password }, Ct);
        await denied.ExpectErrorAsync(HttpStatusCode.Unauthorized, "Invalid email or password.");
    }

    [Fact]
    public async Task RoleRemovalAdditionAndRestorationRequireFreshSignIn()
    {
        const string dashboard = "/api/dashboard/summary";
        var account = await fixture.SeedIdentityAsync("Customer");
        using var client = fixture.CreateClient();
        await using var scope = fixture.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(account.Email);
        Assert.NotNull(user);

        var customer = await client.LoginAsync(account);
        client.UseBearer(customer.Token);
        using var forbidden = await client.GetAsync(dashboard, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.True((await users.AddToRoleAsync(user, "StoreManager")).Succeeded);
        using var staleCustomer = await client.GetAsync(dashboard, Ct);
        await staleCustomer.ExpectChallengeAsync();

        var staff = await client.LoginAsync(account);
        client.UseBearer(staff.Token);
        using var allowed = await client.GetAsync(dashboard, Ct);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.True((await users.RemoveFromRoleAsync(user, "StoreManager")).Succeeded);
        using var staleStaff = await client.GetAsync(dashboard, Ct);
        await staleStaff.ExpectChallengeAsync();

        Assert.True((await users.AddToRoleAsync(user, "StoreManager")).Succeeded);
        using var restoredRoleOldToken = await client.GetAsync(dashboard, Ct);
        await restoredRoleOldToken.ExpectChallengeAsync();
        client.UseBearer((await client.LoginAsync(account)).Token);
        using var restoredRoleNewToken = await client.GetAsync(dashboard, Ct);
        Assert.Equal(HttpStatusCode.OK, restoredRoleNewToken.StatusCode);
    }

    [Fact]
    public async Task MembershipChangedWithoutAnIdentityStampUpdateStillRejectsOldToken()
    {
        var account = await fixture.SeedIdentityAsync("StoreManager");
        using var client = fixture.CreateClient();
        var login = await client.LoginAsync(account);
        client.UseBearer(login.Token);

        await using var db = fixture.OpenVerificationContext();
        var membership = await db.UserRoles.SingleAsync(row => row.UserId == login.UserId, Ct);
        db.UserRoles.Remove(membership);
        await db.SaveChangesAsync(Ct);

        using var revoked = await client.GetAsync("/api/dashboard/summary", Ct);
        await revoked.ExpectChallengeAsync();
    }

    private static Task<HttpResponseMessage> ChangePasswordAsync(HttpClient client, string current, string next) =>
        client.PutAsJsonAsync(Profile + "/password", new ChangePasswordDto
        {
            CurrentPassword = current,
            NewPassword = next,
            ConfirmNewPassword = next
        }, Ct);
}
