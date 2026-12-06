using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.IntegrationTests.Infrastructure;
using ECommerce.Application.DTOs.Adresses;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class AddressIntegrityTests(ApiFixture fixture)
{
    [Fact]
    public async Task FirstAddressBecomesDefaultSwitchClearsItAndDeletionPromotesNewestRemainingAddress()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await fixture.RegisterCustomerAsync();
        using var client = session.OpenClient();
        var first = await AddAddressAsync(client, "First address");
        var second = await AddAddressAsync(client, "Second address");
        var third = await AddAddressAsync(client, "Third address");
        Assert.True(first.IsDefault);
        Assert.False(second.IsDefault);
        Assert.False(third.IsDefault);

        using var changed = await client.PutAsync($"/api/addresses/{second.Id}/default", null, ct);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        await AssertOnlyDefaultAsync(session.Id, second.Id, count: 3, ct);

        using var deleted = await client.DeleteAsync($"/api/addresses/{second.Id}", ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await AssertOnlyDefaultAsync(session.Id, third.Id, count: 2, ct);
    }

    [Fact]
    public async Task SqlServerFilteredIndexRejectsSecondDefaultButAllowsMultipleNonDefaultAddresses()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await fixture.RegisterCustomerAsync();
        using var client = session.OpenClient();
        var first = await AddAddressAsync(client, "Index default");
        var second = await AddAddressAsync(client, "Index nondefault");
        await AddAddressAsync(client, "Index other nondefault");

        await using var db = fixture.OpenVerificationContext();
        var error = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE [Addresses] SET [IsDefault] = 1 WHERE [Id] = {second.Id}", ct));
        Assert.Contains(error.Number, new[] { 2601, 2627 });
        await AssertOnlyDefaultAsync(session.Id, first.Id, count: 3, ct);
    }

    [Fact]
    public async Task Cor03_OverlappingFirstAddressCreationCommitsOneDefaultWithoutServerErrors()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await fixture.RegisterCustomerAsync();
        using var first = session.OpenClient();
        using var second = session.OpenClient();
        var outcome = await fixture.AtShoppingLockAsync(
            token => first.PostAsJsonAsync("/api/addresses", TestData.AddressRequest(line: "Concurrent first A"), token),
            token => second.PostAsJsonAsync("/api/addresses", TestData.AddressRequest(line: "Concurrent first B"), token));

        await using var db = fixture.OpenVerificationContext();
        var addresses = await db.Addresses.AsNoTracking().Where(row => row.UserId == session.Id).ToListAsync(ct);
        Assert.Single(addresses, row => row.IsDefault);
        Assert.Equal(2, addresses.Count);
        Assert.All(outcome.Codes, status => Assert.Equal(HttpStatusCode.Created, status));
    }

    [Fact]
    public async Task Cor03_OverlappingDefaultSelectionKeepsOneDefaultWithoutServerErrors()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await fixture.RegisterCustomerAsync();
        using var first = session.OpenClient();
        using var second = session.OpenClient();
        await AddAddressAsync(first, "Original default");
        var left = await AddAddressAsync(first, "Left target");
        var right = await AddAddressAsync(first, "Right target");

        var outcome = await fixture.AtShoppingLockAsync(
            token => first.PutAsync($"/api/addresses/{left.Id}/default", null, token),
            token => second.PutAsync($"/api/addresses/{right.Id}/default", null, token));

        await using var db = fixture.OpenVerificationContext();
        var addresses = await db.Addresses.AsNoTracking().Where(row => row.UserId == session.Id).ToListAsync(ct);
        Assert.Equal(3, addresses.Count);
        var selected = Assert.Single(addresses, row => row.IsDefault);
        Assert.Contains(selected.Id, new[] { left.Id, right.Id });
        Assert.Equal(HttpStatusCode.NoContent, selected.Id == left.Id ? outcome.First : outcome.Second);
        Assert.All(outcome.Codes, status => Assert.Equal(HttpStatusCode.NoContent, status));
    }

    [Fact]
    public async Task DeletingDefaultWhileCreatingAnotherDefaultPreservesBothChanges()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await fixture.RegisterCustomerAsync();
        using var first = session.OpenClient();
        using var second = session.OpenClient();
        var original = await AddAddressAsync(first, "Original default");
        var retained = await AddAddressAsync(first, "Retained address");
        const string replacement = "New default";

        var outcome = await fixture.AtShoppingLockAsync(
            token => first.DeleteAsync($"/api/addresses/{original.Id}", token),
            token => second.PostAsJsonAsync("/api/addresses", TestData.AddressRequest(isDefault: true, line: replacement), token));

        Assert.Equal(HttpStatusCode.NoContent, outcome.First);
        Assert.Equal(HttpStatusCode.Created, outcome.Second);
        await using var db = fixture.OpenVerificationContext();
        var addresses = await db.Addresses.AsNoTracking().Where(row => row.UserId == session.Id).ToListAsync(ct);
        Assert.Equal(2, addresses.Count);
        Assert.Contains(addresses, row => row.Id == retained.Id);
        Assert.DoesNotContain(addresses, row => row.Id == original.Id);
        Assert.Equal(replacement, Assert.Single(addresses, row => row.IsDefault).AddressLine);
    }

    private static Task<AddressDto> AddAddressAsync(HttpClient client, string line) =>
        client.PostAsync<AddressDto>("/api/addresses", TestData.AddressRequest(line: line), HttpStatusCode.Created);

    private async Task AssertOnlyDefaultAsync(int ownerId, int addressId, int count, CancellationToken ct)
    {
        await using var db = fixture.OpenVerificationContext();
        var addresses = await db.Addresses.AsNoTracking().Where(row => row.UserId == ownerId).ToListAsync(ct);
        Assert.Equal(count, addresses.Count);
        Assert.Equal(addressId, Assert.Single(addresses, row => row.IsDefault).Id);
    }
}
