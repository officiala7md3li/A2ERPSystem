using DomainDrivenERP.Application.Features.Journals.Commands.CreateJournal;
using DomainDrivenERP.Domain.Dtos;
using FluentAssertions;

namespace DomainDrivenERP.Application.UnitTests.Features.Journals.Commands.CreateJournal;

public class TransactionDtoValidatorTests
{
    private readonly TransactionDtoValidator _validator = new();

    [Theory]
    [InlineData(100, 0)]
    [InlineData(0, 100)]
    [InlineData(50, 25)]
    public void Validate_SingleSidedOrPositiveDebitAndCredit_Passes(decimal debit, decimal credit)
    {
        var dto = new TransactionDto
        {
            AccountId = Guid.NewGuid(),
            Debit = debit,
            Credit = credit
        };

        var result = _validator.Validate(dto);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(-10, -5)]
    public void Validate_BothZeroOrNegativeAmounts_Fails(decimal debit, decimal credit)
    {
        var dto = new TransactionDto
        {
            AccountId = Guid.NewGuid(),
            Debit = debit,
            Credit = credit
        };

        var result = _validator.Validate(dto);

        result.IsValid.Should().BeFalse();
    }
}
