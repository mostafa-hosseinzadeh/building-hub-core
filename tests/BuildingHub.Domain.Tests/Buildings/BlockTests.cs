using BuildingHub.Domain.Buildings;
using BuildingHub.Domain.Common;
using BuildingHub.Domain.Ledger;

namespace BuildingHub.Domain.Tests.Buildings;

/// <summary>Blocks and the label they put on records (R-0028 FR-1, FR-4, FR-5, FR-7).</summary>
public sealed class BlockTests
{
    [Fact]
    public void The_first_block_has_no_name_until_it_is_given_one()
    {
        var block = Block.CreateFirst();
        Assert.Null(block.Name);

        Assert.Empty(block.Rename(" ۱ "));

        Assert.Equal("1", block.Name);
    }

    [Theory]
    [InlineData(" ", "validation.required")]
    [InlineData("A name that is too long", "validation.too_long")]
    public void A_wrong_name_changes_nothing(string name, string code)
    {
        var block = Block.Create("A", 0).Value;

        var error = Assert.Single(block.Rename(name, "firstName"));

        Assert.Equal((code, "firstName", "A"), (error.Code, error.Field, block.Name));
        Assert.False(Block.Create(name, 1).IsSuccess);
    }

    [Fact]
    public void Letter_case_does_not_make_another_name() =>
        Assert.True(Block.Create("a", 0).Value.HasSameName(Block.Create("A", 1).Value));

    [Fact]
    public void A_moved_apartment_keeps_its_details_and_history()
    {
        var apartment = Apartment.Create(1, "5", 2, "Corner", new ApartmentAttributes(80, 1, 0, 1m), new DateOnly(2025, 3, 21)).Value;

        Assert.NotEmpty(apartment.MoveTo(2, " "));
        Assert.Equal((1L, "5"), (apartment.BlockId, apartment.Number));
        Assert.Empty(apartment.MoveTo(2, "۷"));

        Assert.Equal((2L, "7", 2, "Corner", 4), (apartment.BlockId, apartment.Number, apartment.Floor, apartment.Note, apartment.AttributeValues.Count));
    }

    [Fact]
    public void A_journal_line_carries_its_block_or_none()
    {
        var amount = Money.FromRials(100);

        Assert.Equal(3, JournalLineDraft.Debit("5200", FundCode.ResidentOperating, amount, blockId: 3).BlockId);
        Assert.Null(JournalLineDraft.Credit("1100", FundCode.ResidentOperating, amount).BlockId);
    }
}
