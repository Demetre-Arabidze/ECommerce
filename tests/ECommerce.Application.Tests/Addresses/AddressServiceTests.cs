using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.DTOs.Adresses;
using ECommerce.Application.Exceptions;
using ECommerce.Application.Services;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using NSubstitute;

namespace ECommerce.Application.Tests.Addresses;

public sealed class AddressServiceTests
{
    private const int Owner = 11;
    private const int OtherCustomer = 22;
    private const int AddressId = 4;
    private readonly IAddressRepository _addresses = Substitute.For<IAddressRepository>();
    private readonly IUnitOfWork _work = Substitute.For<IUnitOfWork>();
    private readonly AddressService _service;

    public AddressServiceTests()
    {
        _work.ExecuteAddressMutationAsync(Arg.Any<int>(), Arg.Any<Func<Task>>()).Returns(call => call.Arg<Func<Task>>()());
        _service = new(_addresses, _work, CommerceFixtures.CreateMapper());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetAllAsync_UsesOwnerScopeAndMapsSavedAddresses(bool hasAddresses)
    {
        Address[] saved = hasAddresses ? [Saved(4, true), Saved(5)] : [];
        _addresses.GetByUserIdAsync(Owner).Returns(saved);

        var result = (await _service.GetAllAsync(Owner)).ToArray();

        Assert.Equal(saved.Select(address => (address.Id, address.IsDefault)), result.Select(address => (address.Id, address.IsDefault)));
        if (hasAddresses)
        {
            AssertMapped(saved[0], result[0]);
            AssertMapped(saved[1], result[1]);
        }
        await _addresses.Received(1).GetByUserIdAsync(Owner);
    }

    [Fact]
    public async Task GetByIdAsync_ForOwnedAddress_MapsShippingDetails()
    {
        var address = Saved(AddressId, true);
        _addresses.GetByUserAndIdAsync(Owner, AddressId).Returns(address);

        AssertMapped(address, await _service.GetByIdAsync(Owner, AddressId));
        await _addresses.Received(1).GetByUserAndIdAsync(Owner, AddressId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetOrUpdateAsync_WhenNotOwned_ThrowsWithoutWriting(bool update)
    {
        var other = Saved(AddressId, true);
        other.UserId = OtherCustomer;
        _addresses.GetByUserAndIdAsync(OtherCustomer, AddressId).Returns(other);
        _addresses.GetByUserAndIdAsync(Owner, AddressId).Returns((Address?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => update
            ? _service.UpdateAsync(Owner, AddressId, Edit())
            : _service.GetByIdAsync(Owner, AddressId));

        Assert.Equal("Old recipient", other.RecipientName);
        await _addresses.Received(1).GetByUserAndIdAsync(Owner, AddressId);
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetOrUpdateAsync_WhenMissing_ThrowsNotFound(bool update)
    {
        _addresses.GetByUserAndIdAsync(Owner, AddressId).Returns((Address?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => update
            ? _service.UpdateAsync(Owner, AddressId, Edit())
            : _service.GetByIdAsync(Owner, AddressId));
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task CreateAsync_SelectsDefaultAndPersistsNormalizedShippingDetails(bool hasDefault, bool requested, bool expected)
    {
        var previous = Saved(AddressId, true);
        _addresses.GetByUserIdAsync(Owner).Returns(hasDefault ? new[] { previous } : []);
        Address? inserted = null;
        _addresses.When(repository => repository.AddAsync(Arg.Any<Address>())).Do(call =>
        {
            inserted = call.Arg<Address>();
            inserted.Id = 9;
        });
        var request = NewAddress(requested);

        var result = await _service.CreateAsync(Owner, request);

        var saved = Assert.IsType<Address>(inserted);
        Assert.Equal(Owner, saved.UserId);
        Assert.Equal(expected, saved.IsDefault);
        Assert.Equal(("Recipient", "555-0100", "12 Test Road", "Tbilisi", "0100", "Georgia"),
            (saved.RecipientName, saved.PhoneNumber, saved.AddressLine, saved.City, saved.PostalCode, saved.Country));
        AssertMapped(saved, result);
        if (hasDefault)
        {
            Assert.Equal(!requested, previous.IsDefault);
        }
        await _work.Received(1).ExecuteAddressMutationAsync(Owner, Arg.Any<Func<Task>>());
        await _work.Received(expected ? 2 : 1).SaveChangesAsync(Arg.Any<CancellationToken>());
        if (hasDefault && requested)
        {
            Received.InOrder(() =>
            {
                _ = _work.SaveChangesAsync(Arg.Any<CancellationToken>());
                _ = _addresses.AddAsync(saved);
                _ = _work.SaveChangesAsync(Arg.Any<CancellationToken>());
            });
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateAsync_EditsShippingFieldsAndPreservesDefaultFlag(bool isDefault)
    {
        var address = Saved(AddressId, isDefault);
        _addresses.GetByUserAndIdAsync(Owner, AddressId).Returns(address);

        var result = await _service.UpdateAsync(Owner, AddressId, Edit());

        Assert.Equal(("Recipient", "555-0100", "12 Test Road", "Tbilisi", "0100", "Georgia"),
            (address.RecipientName, address.PhoneNumber, address.AddressLine, address.City, address.PostalCode, address.Country));
        Assert.Equal((isDefault, Owner), (address.IsDefault, address.UserId));
        AssertMapped(address, result);
        await _work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateOrUpdateAsync_InvalidAddressIsRejectedBeforeRepositoryUse()
    {
        var create = NewAddress(false);
        create.RecipientName = " ";
        var edit = Edit();
        edit.PhoneNumber = "not-a-phone";

        await Assert.ThrowsAsync<BadRequestException>(() => _service.CreateAsync(Owner, create));
        await Assert.ThrowsAsync<BadRequestException>(() => _service.UpdateAsync(Owner, AddressId, edit));

        Assert.Empty(_addresses.ReceivedCalls());
        Assert.Empty(_work.ReceivedCalls());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SetDefaultAsync_OnlySavesWhenDefaultChanges(bool alreadyDefault)
    {
        var target = Saved(AddressId, alreadyDefault);
        var other = Saved(5, !alreadyDefault);
        _addresses.GetByUserIdAsync(Owner).Returns(new[] { target, other });
        var states = new List<(bool Previous, bool New)>();
        _work.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            states.Add((other.IsDefault, target.IsDefault));
            return 1;
        });

        await _service.SetDefaultAsync(Owner, AddressId);

        Assert.True(target.IsDefault);
        Assert.False(other.IsDefault);
        Assert.Equal(alreadyDefault ? [] : new[] { (false, false), (false, true) }, states);
        await _work.Received(1).ExecuteAddressMutationAsync(Owner, Arg.Any<Func<Task>>());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SetDefaultOrDeleteAsync_RejectsMissingOrForeignAddress(bool delete, bool belongsToOther)
    {
        var owned = Saved(5, true);
        _addresses.GetByUserIdAsync(Owner).Returns(new[] { owned });
        if (belongsToOther)
        {
            var foreign = Saved(AddressId);
            foreign.UserId = OtherCustomer;
            _addresses.GetByUserIdAsync(OtherCustomer).Returns(new[] { foreign });
        }

        await Assert.ThrowsAsync<NotFoundException>(() => delete
            ? _service.DeleteAsync(Owner, AddressId)
            : _service.SetDefaultAsync(Owner, AddressId));

        Assert.True(owned.IsDefault);
        await _addresses.Received(1).GetByUserIdAsync(Owner);
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task DeleteAsync_RemovesNonDefaultOrLastAddressWithOneSave(bool isDefault, bool onlyAddress)
    {
        var target = Saved(AddressId, isDefault);
        var other = Saved(5, true);
        _addresses.GetByUserIdAsync(Owner).Returns(onlyAddress ? new[] { target } : [target, other]);

        await _service.DeleteAsync(Owner, AddressId);

        _addresses.Received(1).Delete(target);
        Assert.True(other.IsDefault);
        await _work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAsync_DefaultUsesNewestCreationThenHighestIdForReplacement()
    {
        var deleted = Saved(AddressId, true, day: 4);
        var olderHigherId = Saved(12, day: 1);
        var newestLowerId = Saved(7, day: 3);
        var replacement = Saved(8, day: 3);
        _addresses.GetByUserIdAsync(Owner).Returns(new[] { replacement, olderHigherId, deleted, newestLowerId });
        var replacementAtSave = new List<bool>();
        _work.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            replacementAtSave.Add(replacement.IsDefault);
            return 1;
        });

        await _service.DeleteAsync(Owner, AddressId);

        _addresses.Received(1).Delete(deleted);
        Assert.Equal(new[] { false, true }, replacementAtSave);
        Assert.False(olderHigherId.IsDefault);
        Assert.False(newestLowerId.IsDefault);
        await _work.Received(1).ExecuteAddressMutationAsync(Owner, Arg.Any<Func<Task>>());
    }

    private async Task AssertNoWritesAsync()
    {
        _addresses.DidNotReceive().Delete(Arg.Any<Address>());
        await _work.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static Address Saved(int id, bool isDefault = false, int day = 1) => new()
    {
        Id = id, UserId = Owner, IsDefault = isDefault, CreatedAt = new DateTime(2030, 1, day, 0, 0, 0, DateTimeKind.Utc),
        RecipientName = "Old recipient", PhoneNumber = "555-0199", AddressLine = "Old address",
        City = "Old city", PostalCode = "0200", Country = "Georgia"
    };

    private static CreateAddressDto NewAddress(bool isDefault) => new()
    {
        RecipientName = " Recipient ", PhoneNumber = " 555-0100 ", AddressLine = " 12 Test Road ",
        City = " Tbilisi ", PostalCode = " 0100 ", Country = " Georgia ", IsDefault = isDefault
    };

    private static UpdateAddressDto Edit() => new()
    {
        RecipientName = " Recipient ", PhoneNumber = " 555-0100 ", AddressLine = " 12 Test Road ",
        City = " Tbilisi ", PostalCode = " 0100 ", Country = " Georgia "
    };

    private static void AssertMapped(Address entity, AddressDto dto) => Assert.Equal(
        (entity.Id, entity.RecipientName, entity.PhoneNumber, entity.AddressLine, entity.City, entity.PostalCode, entity.Country, entity.IsDefault, entity.CreatedAt),
        (dto.Id, dto.RecipientName, dto.PhoneNumber, dto.AddressLine, dto.City, dto.PostalCode, dto.Country, dto.IsDefault, dto.CreatedAt));
}
