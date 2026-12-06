using System.ComponentModel.DataAnnotations;
using ECommerce.Application.DTOs.Adresses;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.DTOs.ProductReviews;
using ECommerce.Application.DTOs.Products;
using ECommerce.Domain.Enums;

namespace ECommerce.Application.Tests.Validation;

public sealed class CatalogAddressReviewDtoTests
{
    [Theory]
    [InlineData(false, "", "555-0100", "0100", nameof(CreateAddressDto.RecipientName))]
    [InlineData(true, "Recipient", "not-a-phone", "0100", nameof(UpdateAddressDto.PhoneNumber))]
    [InlineData(true, "Recipient", "555-0100", "123456789012345678901", nameof(UpdateAddressDto.PostalCode))]
    public void AddressRequests_EnforceRequiredPhoneAndLengthConstraints(bool update, string recipient, string phone, string postal, string expected)
    {
        object request = update ? new UpdateAddressDto
        {
            RecipientName = recipient, PhoneNumber = phone, PostalCode = postal, AddressLine = "Test Road", City = "Tbilisi", Country = "Georgia"
        } : new CreateAddressDto
        {
            RecipientName = recipient, PhoneNumber = phone, PostalCode = postal, AddressLine = "Test Road", City = "Tbilisi", Country = "Georgia"
        };

        Assert.Equal(new[] { expected }, InvalidFields(request));
    }

    [Theory]
    [InlineData(false, 1, "https://example.test/audio", nameof(CreateCategoryDto.Name))]
    [InlineData(true, 101, "https://example.test/audio", nameof(UpdateCategoryDto.Name))]
    [InlineData(false, 100, "not-a-url", nameof(CreateCategoryDto.ImageUrl))]
    [InlineData(true, 100, "https://example.test/audio", null)]
    public void CategoryRequests_EnforceNameBoundsAndUrlFormat(bool update, int length, string url, string? invalid)
    {
        var name = new string('C', length);
        object request = update ? new UpdateCategoryDto { Name = name, ImageUrl = url }
            : new CreateCategoryDto { Name = name, ImageUrl = url };

        Assert.Equal(invalid is null ? [] : new[] { invalid }, InvalidFields(request));
    }

    [Theory]
    [InlineData(false, 151, "", 1999, "Name")]
    [InlineData(true, 151, "", 1999, "Name")]
    [InlineData(false, 150, null, 1999, "Description")]
    [InlineData(true, 150, null, 1999, "Description")]
    [InlineData(false, 150, "", 19995, "Price")]
    [InlineData(true, 150, "", 19995, "Price")]
    [InlineData(false, 150, "  ", 19990, null)]
    [InlineData(true, 150, "  ", 19990, null)]
    public void ProductRequests_Cor04_ValidateTrimmedStorageFields(bool update, int nameLength, string? description,
        int priceInThousandths, string? invalid)
    {
        CreateProductDto request = update ? new UpdateProductDto { Status = ProductStatus.Active } : new CreateProductDto();
        request.Name = $"  {new string('P', nameLength)}  ";
        request.Description = description;
        request.CategoryId = 1;
        request.Price = priceInThousandths / 1000m;

        Assert.Equal(invalid is null ? [] : [invalid], InvalidFields(request));
    }

    [Fact]
    public void CreateProductDto_RejectsOutOfRangeFields()
    {
        var request = new CreateProductDto { Name = new string('P', 151), Description = "", CategoryId = 0, Price = 0m, MinimumStock = -1 };

        Assert.Equal(new[] { "CategoryId", "MinimumStock", "Name", "Price" }, InvalidFields(request));
    }

    [Fact]
    public void UpdateProductDto_RejectsUndefinedStatus()
    {
        var request = new UpdateProductDto { Name = "Product", Description = "", CategoryId = 1, Price = 19.99m, Status = (ProductStatus)99 };

        Assert.Equal(new[] { nameof(UpdateProductDto.Status) }, InvalidFields(request));
    }

    [Theory]
    [InlineData(500, true, true)]
    [InlineData(501, false, true)]
    [InlineData(2048, false, true)]
    [InlineData(2049, false, false)]
    public void ImageUrl_Cor04_UsesProductStorageLimitAndPreservesCategoryRules(int length, bool validProduct, bool validCategory)
    {
        const string prefix = "https://example.test/";
        var url = prefix + new string('a', length - prefix.Length);

        Assert.Equal(validProduct ? [] : ["ImageUrl"], InvalidFields(new AddProductImageDto { ImageUrl = $" {url} ", DisplayOrder = 1 }));
        Assert.Equal(validCategory ? [] : ["ImageUrl"], InvalidFields(new CreateCategoryDto { Name = "Audio", ImageUrl = url }));
        Assert.Equal(validCategory ? [] : ["ImageUrl"], InvalidFields(new UpdateCategoryDto { Name = "Audio", ImageUrl = url }));
    }

    [Fact]
    public void AddProductImageDto_RejectsMalformedUrlAndNegativeOrder()
    {
        var request = new AddProductImageDto { ImageUrl = "not-a-url", DisplayOrder = -1 };

        Assert.Equal(new[] { "DisplayOrder", "ImageUrl" }, InvalidFields(request));
    }

    [Theory]
    [InlineData(0, 1, "Name")]
    [InlineData(101, 1, "Name")]
    [InlineData(1, 0, "Value")]
    [InlineData(1, 501, "Value")]
    [InlineData(100, 500, null)]
    public void SpecificationRequests_EnforceRequiredFieldsAndLimits(int nameLength, int valueLength, string? invalid)
    {
        var name = new string('N', nameLength);
        var value = new string('V', valueLength);
        var expected = invalid is null ? [] : new[] { invalid };

        Assert.Equal(expected, InvalidFields(new AddProductSpecificationDto { Name = name, Value = value }));
        Assert.Equal(expected, InvalidFields(new UpdateProductSpecificationDto { Name = name, Value = value }));
    }

    [Theory]
    [InlineData(0, 0, 1, "Rating")]
    [InlineData(6, 0, 1, "Rating")]
    [InlineData(4, 151, 1, "Title")]
    [InlineData(4, 0, 0, "Comment")]
    [InlineData(4, 0, 2001, "Comment")]
    [InlineData(1, 150, 2000, null)]
    [InlineData(5, 150, 2000, null)]
    public void SaveProductReviewDto_ValidatesRatingsAndText(int rating, int titleLength, int commentLength, string? invalid)
    {
        var request = new SaveProductReviewDto
        {
            Rating = rating, Title = new string('T', titleLength), Comment = new string('C', commentLength)
        };

        Assert.Equal(invalid is null ? [] : new[] { invalid }, InvalidFields(request));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void UpdateReviewVisibilityDto_RequiresAnExplicitBoolean(bool? state, bool valid)
    {
        Assert.Equal(valid ? [] : new[] { nameof(UpdateReviewVisibilityDto.IsHidden) },
            InvalidFields(new UpdateReviewVisibilityDto { IsHidden = state }));
    }

    private static string[] InvalidFields(object request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results.SelectMany(error => error.MemberNames).Order(StringComparer.Ordinal).ToArray();
    }
}
