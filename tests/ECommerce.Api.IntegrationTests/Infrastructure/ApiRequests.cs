using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ECommerce.Application.DTOs.Auth;
using ECommerce.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Api.IntegrationTests.Infrastructure;

internal static class ApiRequests
{
    internal static RegisterRequestDto NewRegistration()
    {
        var password = $"Test1-{Guid.NewGuid():N}";
        return new RegisterRequestDto
        {
            Email = $"nexora-{Guid.NewGuid():N}@example.test",
            FirstName = "Integration",
            LastName = "Customer",
            Password = password,
            ConfirmPassword = password
        };
    }

    internal static async Task<RegisterRequestDto> SeedIdentityAsync(this ApiFixture fixture, string role)
    {
        var account = NewRegistration();
        await using var scope = fixture.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = account.Email,
            Email = account.Email,
            FirstName = account.FirstName,
            LastName = account.LastName,
            IsActive = true
        };

        RequireIdentitySuccess(await users.CreateAsync(user, account.Password), "create synthetic user");
        RequireIdentitySuccess(await users.AddToRoleAsync(user, role), "assign synthetic role");
        return account;
    }

    internal static async Task<AuthResponseDto> RegisterAsync(this HttpClient client, RegisterRequestDto account) =>
        await client.PostAsync<AuthResponseDto>("/api/auth/register", account, HttpStatusCode.OK);

    internal static async Task<AuthResponseDto> LoginAsync(this HttpClient client, RegisterRequestDto account) =>
        await client.PostAsync<AuthResponseDto>("/api/auth/login", new LoginRequestDto
        {
            Email = account.Email,
            Password = account.Password
        }, HttpStatusCode.OK);

    internal static async Task<HttpClient> SignInAsync(this ApiFixture fixture, string role)
    {
        var account = await fixture.SeedIdentityAsync(role);
        var client = fixture.CreateClient();
        try
        {
            var session = await client.LoginAsync(account);
            client.UseBearer(session.Token);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    internal static void UseBearer(this HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    internal static async Task<T> PostAsync<T>(this HttpClient client, string uri, object body, HttpStatusCode expected)
        where T : class
    {
        using var response = await client.PostAsJsonAsync(uri, body);
        return await response.ReadAsync<T>(expected);
    }

    internal static async Task<T> GetAsync<T>(this HttpClient client, string uri, HttpStatusCode expected = HttpStatusCode.OK)
        where T : class
    {
        using var response = await client.GetAsync(uri);
        return await response.ReadAsync<T>(expected);
    }

    internal static async Task<T> ReadAsync<T>(this HttpResponseMessage response, HttpStatusCode expected)
        where T : class
    {
        Assert.Equal(expected, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<T>();
        if (body is null)
        {
            throw new InvalidOperationException($"Expected a JSON response of type {typeof(T).Name}.");
        }

        return body;
    }

    internal static async Task ExpectErrorAsync(this HttpResponseMessage response, HttpStatusCode expected, string message)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(message, await response.ReadErrorMessageAsync());
    }

    internal static async Task<string?> ReadErrorMessageAsync(this HttpResponseMessage response)
    {
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        Assert.Equal(new[] { "Data", "Errors", "Message", "Success" }, body.RootElement.EnumerateObject().Select(item => item.Name).Order());
        Assert.False(body.RootElement.GetProperty("Success").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("Data").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("Errors").ValueKind);
        return body.RootElement.GetProperty("Message").GetString();
    }

    internal static async Task ExpectCheckoutConflictAsync(this HttpResponseMessage response, string code, string? message = null)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        Assert.Equal(code, body.RootElement.GetProperty("Code").GetString());
        Assert.False(body.RootElement.GetProperty("Success").GetBoolean());
        if (message is not null)
            Assert.Equal(message, body.RootElement.GetProperty("Message").GetString());
    }

    internal static async Task ExpectChallengeAsync(this HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    private static void RequireIdentitySuccess(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Could not {operation}: {string.Join(", ", result.Errors.Select(error => error.Code))}.");
        }
    }
}
