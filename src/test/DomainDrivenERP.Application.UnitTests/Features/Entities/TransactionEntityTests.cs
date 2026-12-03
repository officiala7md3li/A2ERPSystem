using DomainDrivenERP.Domain.Dtos;
using DomainDrivenERP.Domain.Entities.COAs;
using DomainDrivenERP.Domain.Entities.Transactions;
using DomainDrivenERP.Domain.Enums;
using DomainDrivenERP.Domain.Shared.Results;
using FluentAssertions;
using Xunit;

namespace DomainDrivenERP.Application.UnitTests.Features.Entities;

public class TransactionEntityTests
{
    #region Transaction COAId is Guid

    [Fact]
    public void Transaction_COAId_Should_Be_Guid()
    {
        // Arrange
        Guid transactionId = Guid.NewGuid();
        Guid journalId = Guid.NewGuid();
        Guid coaId = Guid.NewGuid();

        // Act
        var snapshot = new TransactionSnapshot
        {
            TransactionId = transactionId,
            JournalId = journalId,
            COAId = coaId,
            Debit = 100.0m,
            Credit = 50.0m
        };

        Transaction transaction = Transaction.FromSnapshot(snapshot);

        // Assert
        transaction.COAId.Should().Be(coaId, "COAId should be a Guid referencing the Account's Id");
        transaction.COAId.GetType().Should().Be(typeof(Guid));
        transaction.TransactionId.Should().Be(transactionId);
        transaction.JournalId.Should().Be(journalId);
    }

    [Fact]
    public void Transaction_Snapshot_Should_Roundtrip_Guid_COAId()
    {
        // Arrange
        Guid coaId = Guid.NewGuid();
        var snapshot = new TransactionSnapshot
        {
            TransactionId = Guid.NewGuid(),
            JournalId = Guid.NewGuid(),
            COAId = coaId,
            Debit = 500.0m,
            Credit = 250.0m
        };

        // Act
        Transaction transaction = Transaction.FromSnapshot(snapshot);
        TransactionSnapshot roundTrip = transaction.ToSnapshot();

        // Assert
        roundTrip.COAId.Should().Be(coaId, "COAId should survive roundtrip as Guid");
        roundTrip.TransactionId.Should().Be(snapshot.TransactionId);
        roundTrip.JournalId.Should().Be(snapshot.JournalId);
        roundTrip.Debit.Should().Be(500.0m);
        roundTrip.Credit.Should().Be(250.0m);
    }

    #endregion

    #region TransactionSnapshot COAId type

    [Fact]
    public void TransactionSnapshot_COAId_Should_Be_Guid_Type()
    {
        // Arrange & Act
        var snapshot = new TransactionSnapshot();

        // Assert — verify the property type is Guid, not string
        snapshot.GetType().GetProperty("COAId")!.PropertyType.Should().Be(typeof(Guid));
    }

    #endregion

    #region D7 Fixes — BaseEntity Id, Decimal Precision, Single-Sided Zero Lines

    [Fact]
    public void Transaction_BaseEntityId_EqualsTransactionId_AndDistinctTransactionsAreNotEqual()
    {
        var t1 = Transaction.FromSnapshot(new TransactionSnapshot
        {
            TransactionId = Guid.NewGuid(),
            JournalId = Guid.NewGuid(),
            COAId = Guid.NewGuid(),
            Debit = 100m,
            Credit = 0m
        });
        var t2 = Transaction.FromSnapshot(new TransactionSnapshot
        {
            TransactionId = Guid.NewGuid(),
            JournalId = t1.JournalId,
            COAId = Guid.NewGuid(),
            Debit = 0m,
            Credit = 100m
        });

        t1.Id.Should().Be(t1.TransactionId);
        t1.Id.Should().NotBe(Guid.Empty);
        t2.Id.Should().Be(t2.TransactionId);
        (t1 == t2).Should().BeFalse();
        t1.Equals(t2).Should().BeFalse();
    }

    [Fact]
    public void Transaction_AndDtos_UseDecimalForDebitAndCredit()
    {
        typeof(Transaction).GetProperty(nameof(Transaction.Debit))!.PropertyType.Should().Be(typeof(decimal));
        typeof(Transaction).GetProperty(nameof(Transaction.Credit))!.PropertyType.Should().Be(typeof(decimal));
        typeof(TransactionSnapshot).GetProperty(nameof(TransactionSnapshot.Debit))!.PropertyType.Should().Be(typeof(decimal));
        typeof(TransactionSnapshot).GetProperty(nameof(TransactionSnapshot.Credit))!.PropertyType.Should().Be(typeof(decimal));
        typeof(TransactionDto).GetProperty(nameof(TransactionDto.Debit))!.PropertyType.Should().Be(typeof(decimal));
        typeof(TransactionDto).GetProperty(nameof(TransactionDto.Credit))!.PropertyType.Should().Be(typeof(decimal));
        typeof(JournalTransactionsDto).GetProperty(nameof(JournalTransactionsDto.Debit))!.PropertyType.Should().Be(typeof(decimal));
        typeof(JournalTransactionsDto).GetProperty(nameof(JournalTransactionsDto.Credit))!.PropertyType.Should().Be(typeof(decimal));
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(0, 100)]
    public void Transaction_SingleSidedZeroLine_IsAllowed(decimal debit, decimal credit)
    {
        var transaction = Transaction.FromSnapshot(new TransactionSnapshot
        {
            TransactionId = Guid.NewGuid(),
            JournalId = Guid.NewGuid(),
            COAId = Guid.NewGuid(),
            Debit = debit,
            Credit = credit
        });

        transaction.Debit.Should().Be(debit);
        transaction.Credit.Should().Be(credit);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-10, 0)]
    [InlineData(0, -10)]
    public void Transaction_BothZeroOrNegativeAmounts_ThrowArgumentException(decimal debit, decimal credit)
    {
        var act = () => Transaction.FromSnapshot(new TransactionSnapshot
        {
            TransactionId = Guid.NewGuid(),
            JournalId = Guid.NewGuid(),
            COAId = Guid.NewGuid(),
            Debit = debit,
            Credit = credit
        });

        act.Should().Throw<ArgumentException>();
    }

    #endregion
}
