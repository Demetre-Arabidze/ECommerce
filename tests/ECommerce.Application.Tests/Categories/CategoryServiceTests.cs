using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.DTOs.Categories;
using ECommerce.Application.Exceptions;
using ECommerce.Application.Services;
using ECommerce.Application.Tests.TestHelpers;
using ECommerce.Domain.Entities;
using NSubstitute;

namespace ECommerce.Application.Tests.Categories;

public sealed class CategoryServiceTests
{
    private const int Id = 7;
    private readonly ICategoryRepository _categories = Substitute.For<ICategoryRepository>();
    private readonly IUnitOfWork _work = Substitute.For<IUnitOfWork>();
    private readonly CategoryService _service;

    public CategoryServiceTests()
    {
        _work.ExecuteCategoryMutationAsync(Arg.Any<Func<Task>>()).Returns(call => call.Arg<Func<Task>>()());
        _service = new(_categories, _work, CommerceFixtures.CreateMapper());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetAllAsync_ReturnsCategoriesAlphabeticallyWithParentIds(bool hasCategories)
    {
        Category[] categories = hasCategories
            ? [new() { Id = 2, Name = "Zulu" }, new() { Id = 3, Name = "Alpha", ParentId = 2 }]
            : [];
        _categories.GetAllAsync().Returns(categories);

        var result = await _service.GetAllAsync();

        var expected = hasCategories ? new[] { ("Alpha", (int?)2), ("Zulu", (int?)null) } : [];
        Assert.Equal(expected, result.Select(item => (item.Name, item.ParentId)));
    }

    [Fact]
    public async Task GetByIdAsync_MapsExistingCategory()
    {
        _categories.GetByIdAsync(Id).Returns(new Category
        {
            Id = Id, Name = "Audio", Description = "Home audio", ImageUrl = "https://example.test/audio", ParentId = 4
        });

        var result = await _service.GetByIdAsync(Id);

        Assert.Equal((Id, "Audio", "Home audio", "https://example.test/audio", (int?)4),
            (result.Id, result.Name, result.Description, result.ImageUrl, result.ParentId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(4)]
    public async Task CreateAsync_WithRootOrExistingParent_SavesNormalizedFields(int? parentId)
    {
        if (parentId is int parent)
        {
            _categories.ExistsAsync(parent).Returns(true);
        }
        Category? inserted = null;
        _categories.When(repository => repository.AddAsync(Arg.Any<Category>())).Do(call =>
        {
            inserted = call.Arg<Category>();
            inserted.Id = Id;
        });

        var result = await _service.CreateAsync(new CreateCategoryDto
        {
            Name = " Audio ", Description = " Home audio ", ParentId = parentId, ImageUrl = "https://example.test/audio"
        });

        var saved = Assert.IsType<Category>(inserted);
        Assert.Equal(("Audio", "Home audio", parentId, "https://example.test/audio"),
            (saved.Name, saved.Description, saved.ParentId, saved.ImageUrl));
        Assert.Equal((Id, "Audio", "Home audio", parentId, "https://example.test/audio"),
            (result.Id, result.Name, result.Description, result.ParentId, result.ImageUrl));
        await _work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateOrUpdateAsync_WithBlankName_RejectsWithoutWriting(bool update)
    {
        _categories.GetByIdAsync(Id).Returns(new Category { Id = Id, Name = "Original" });

        Func<Task> write = update
            ? () => _service.UpdateAsync(Id, new UpdateCategoryDto { Name = " " })
            : () => _service.CreateAsync(new CreateCategoryDto { Name = " " });
        await Assert.ThrowsAsync<BadRequestException>(write);

        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task CreateOrUpdateAsync_PersistsTrimmedBoundaryUrlOrNull(bool update, bool hasImage)
    {
        var url = hasImage ? "https://example.test/".PadRight(500, 'x') : null;
        var input = url is null ? null : $"  {url}  ";
        var existing = new Category { Id = Id, Name = "Original", ImageUrl = "https://example.test/original" };
        _categories.GetByIdAsync(Id).Returns(existing);

        var saved = update
            ? await _service.UpdateAsync(Id, new UpdateCategoryDto { Name = "Audio", ImageUrl = input })
            : await _service.CreateAsync(new CreateCategoryDto { Name = "Audio", ImageUrl = input });

        Assert.Equal(url, saved.ImageUrl);
        if (update)
        {
            Assert.Equal(url, existing.ImageUrl);
        }
        else
        {
            await _categories.Received(1).AddAsync(Arg.Is<Category>(row => row.ImageUrl == url));
        }
        await _work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateOrUpdateAsync_RejectsOversizedImageUrlWithoutChangingSavedData(bool update)
    {
        var url = "https://example.test/".PadRight(501, 'x');
        var input = $"  {url}  ";
        var existing = new Category
        {
            Id = Id, Name = "Original", Description = "Saved description", ImageUrl = "https://example.test/original", ParentId = 3
        };
        _categories.GetByIdAsync(Id).Returns(existing);

        var error = await Assert.ThrowsAsync<BadRequestException>(() => update
            ? _service.UpdateAsync(Id, new UpdateCategoryDto { Name = "Changed", ImageUrl = input })
            : _service.CreateAsync(new CreateCategoryDto { Name = "Changed", ImageUrl = input }));

        Assert.Equal("Category image URL cannot exceed 500 characters.", error.Message);
        Assert.Equal(("Original", "Saved description", "https://example.test/original", (int?)3),
            (existing.Name, existing.Description, existing.ImageUrl, existing.ParentId));
        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateOrUpdateAsync_WithMissingParent_RejectsWithoutWriting(bool update)
    {
        _categories.GetByIdAsync(Id).Returns(new Category { Id = Id, Name = "Original" });
        _categories.ExistsAsync(4).Returns(false);

        Func<Task> write = update
            ? () => _service.UpdateAsync(Id, new UpdateCategoryDto { Name = "Audio", ParentId = 4 })
            : () => _service.CreateAsync(new CreateCategoryDto { Name = "Audio", ParentId = 4 });
        await Assert.ThrowsAsync<NotFoundException>(write);

        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateAsync_MovesCategoryToRootOrTraversesValidAncestors(bool hasParent)
    {
        var entity = new Category { Id = Id, Name = "Old name", ParentId = 2 };
        _categories.GetByIdAsync(Id).Returns(entity);
        Ancestor(4, 5);
        Ancestor(5, null);
        int? expectedParent = hasParent ? 4 : null;

        var result = await _service.UpdateAsync(Id, new UpdateCategoryDto
        {
            Name = " Audio ", Description = " Updated ", ParentId = expectedParent, ImageUrl = "https://example.test/audio"
        });

        Assert.Equal(("Audio", "Updated", expectedParent), (entity.Name, entity.Description, entity.ParentId));
        Assert.Equal(("Audio", "Updated", expectedParent, "https://example.test/audio"),
            (result.Name, result.Description, result.ParentId, result.ImageUrl));
        if (hasParent)
        {
            await _categories.Received(1).GetParentIdAsync(5);
        }
        _categories.Received(1).Update(entity);
        await _work.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(Id, null, null)]
    [InlineData(4, Id, null)]
    [InlineData(4, 5, Id)]
    [InlineData(4, 5, 4)]
    public async Task UpdateAsync_WithSelfDescendantOrExistingAncestorCycle_RejectsWithoutMutation(int proposed, int? parentOfFour, int? parentOfFive)
    {
        var entity = new Category { Id = Id, Name = "Original", ParentId = 3 };
        _categories.GetByIdAsync(Id).Returns(entity);
        Ancestor(4, parentOfFour);
        Ancestor(5, parentOfFive);

        await Assert.ThrowsAsync<ConflictException>(() =>
            _service.UpdateAsync(Id, new UpdateCategoryDto { Name = "Changed", ParentId = proposed }));

        Assert.Equal(("Original", (int?)3), (entity.Name, entity.ParentId));
        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task ReadUpdateAndDeleteAsync_ForMissingCategory_RejectWithoutWriting()
    {
        _categories.GetByIdAsync(Id).Returns((Category?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetByIdAsync(Id));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.UpdateAsync(Id, new UpdateCategoryDto { Name = "Audio" }));
        await Assert.ThrowsAsync<NotFoundException>(() => _service.DeleteAsync(Id));

        await AssertNoWritesAsync();
    }

    [Theory]
    [InlineData(true, false, false, "Cannot delete a category that has subcategories.")]
    [InlineData(false, true, false, "Cannot delete a category that contains products.")]
    [InlineData(false, false, true, "Cannot delete a category that is referenced by discounts.")]
    public async Task DeleteAsync_WithDependencies_ConflictsBeforeWriting(
        bool children, bool products, bool discounts, string message)
    {
        _categories.GetByIdAsync(Id).Returns(new Category { Id = Id });
        _categories.HasSubcategoriesAsync(Id).Returns(children);
        _categories.HasProductsAsync(Id).Returns(products);
        _categories.HasDiscountsAsync(Id).Returns(discounts);

        var conflict = await Assert.ThrowsAsync<ConflictException>(() => _service.DeleteAsync(Id));
        Assert.Equal(message, conflict.Message);
        await AssertNoWritesAsync();
    }

    [Fact]
    public async Task DeleteAsync_WithoutChildrenOrProducts_DeletesThenSaves()
    {
        var entity = new Category { Id = Id };
        _categories.GetByIdAsync(Id).Returns(entity);
        _categories.HasSubcategoriesAsync(Id).Returns(false);
        _categories.HasProductsAsync(Id).Returns(false);

        await _service.DeleteAsync(Id);

        Received.InOrder(() =>
        {
            _categories.Delete(entity);
            _ = _work.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }

    private void Ancestor(int id, int? parent)
    {
        _categories.ExistsAsync(id).Returns(true);
        _categories.GetParentIdAsync(id).Returns(parent);
    }

    private async Task AssertNoWritesAsync()
    {
        await _categories.DidNotReceive().AddAsync(Arg.Any<Category>());
        _categories.DidNotReceive().Update(Arg.Any<Category>());
        _categories.DidNotReceive().Delete(Arg.Any<Category>());
        await _work.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
