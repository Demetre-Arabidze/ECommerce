using System.ComponentModel.DataAnnotations;
using ECommerce.Application.DTOs.Discounts;
using ECommerce.Application.Tests.TestHelpers;

namespace ECommerce.Application.Tests.Discounts;

public sealed class DiscountDtoValidationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void SaveDiscountDto_RequiresANonBlankName(string? name)
    {
        var request = DiscountRequests.Valid();
        request.Name = name!;

        Assert.Equal(nameof(SaveDiscountDto.Name), Assert.Single(GetInvalidFields(request)));
    }

    [Theory]
    [InlineData(150, 500, null)]
    [InlineData(151, 500, nameof(SaveDiscountDto.Name))]
    [InlineData(150, 501, nameof(SaveDiscountDto.Description))]
    public void SaveDiscountDto_ValidatesTextLengthLimits(int nameLength, int descriptionLength, string? invalidField)
    {
        var request = DiscountRequests.Valid();
        request.Name = new string('N', nameLength);
        request.Description = new string('D', descriptionLength);

        Assert.Equal(invalidField, GetInvalidFields(request).SingleOrDefault());
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, -1)]
    public void SaveDiscountDto_RejectsNonPositiveTargetIds(bool isProductTarget, int id)
    {
        var request = DiscountRequests.Valid();
        request.ProductId = isProductTarget ? id : null;
        request.CategoryId = isProductTarget ? null : id;

        var invalidField = isProductTarget ? nameof(SaveDiscountDto.ProductId) : nameof(SaveDiscountDto.CategoryId);
        Assert.Equal(invalidField, Assert.Single(GetInvalidFields(request)));
    }

    [Theory]
    [InlineData(nameof(SaveDiscountDto.StartDate))]
    [InlineData(nameof(SaveDiscountDto.EndDate))]
    public void SaveDiscountDto_RequiresEachScheduleEndpoint(string field)
    {
        var request = DiscountRequests.Valid();
        request.StartDate = field == nameof(SaveDiscountDto.StartDate) ? null : request.StartDate;
        request.EndDate = field == nameof(SaveDiscountDto.EndDate) ? null : request.EndDate;

        Assert.Equal(field, Assert.Single(GetInvalidFields(request)));
    }

    private static IEnumerable<string> GetInvalidFields(SaveDiscountDto request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results.SelectMany(result => result.MemberNames);
    }
}
