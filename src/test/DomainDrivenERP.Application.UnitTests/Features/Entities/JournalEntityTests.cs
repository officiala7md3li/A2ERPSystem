using DomainDrivenERP.Domain.Dtos;
using DomainDrivenERP.Domain.Entities.COAs;
using DomainDrivenERP.Domain.Entities.Journals;
using DomainDrivenERP.Domain.Entities.Transactions;
using DomainDrivenERP.Domain.Enums;
using DomainDrivenERP.Domain.Shared.Results;
using FluentAssertions;
using Xunit;

namespace DomainDrivenERP.Application.UnitTests.Features.Entities;

public class JournalEntityTests
{
    #region Journal.Create with TransactionDto using AccountId (Guid)

    [Fact]
    public void Journal_Create_Should_Create_Transactions_With_Guid_COAId()
    {
        // Arrange
        Guid accountId1 = Guid.NewGuid();
        Guid accountId2 = Guid.NewGuid();

        var transactions = new List<TransactionDto>
        {
            new TransactionDto
            {
                AccountId = accountId1,
                AccountName = "Cash",
                AccountHeadCode = "0101",
                Debit = 1000,
                Credit = 1000
            },
            new TransactionDto
            {
                AccountId = accountId2,
                AccountName = "Revenue",
                AccountHeadCode = "0201",
                Debit = 500,
                Credit = 500
            }
        };

        // Act
        Result<Journal> result = Journal.Create("Test Journal", false, DateTime.UtcNow, transactions);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Transactions.Should().HaveCount(2);

        var transactionList = result.Value.Transactions.ToList();
        transactionList[0].COAId.Should().Be(accountId1, "Transaction should store COAId as Guid");
        transactionList[1].COAId.Should().Be(accountId2, "Transaction should store COAId as Guid");
    }

    [Fact]
    public void Journal_Create_Transactions_COAId_Should_Be_Guid_Type()
    {
        // Arrange
        Guid accountId = Guid.NewGuid();

        var transactions = new List<TransactionDto>
        {
            new TransactionDto
            {
                AccountId = accountId,
                Debit = 500,
                Credit = 500
            }
        };

        // Act
        Result<Journal> result = Journal.Create("Test", false, DateTime.UtcNow, transactions);

        // Assert
        result.IsSuccess.Should().BeTrue();
        Transaction txn = result.Value.Transactions.First();
        txn.COAId.GetType().Should().Be(typeof(Guid), "COAId should be Guid, not string");
    }

    #endregion

    #region Journal Snapshot Roundtrip

    [Fact]
    public void Journal_Snapshot_Should_Preserve_Guid_COAIds()
    {
        // Arrange
        Guid accountId = Guid.NewGuid();
        var transactions = new List<TransactionDto>
        {
            new TransactionDto
            {
                AccountId = accountId,
                Debit = 100,
                Credit = 100
            }
        };

        Result<Journal> journalResult = Journal.Create("Snapshot Test", false, DateTime.UtcNow, transactions);
        Journal journal = journalResult.Value;

        // Act
        JournalSnapshot snapshot = journal.ToSnapshot();
        Journal restored = Journal.FromSnapshot(snapshot);

        // Assert
        restored.Transactions.Should().HaveCount(1);
        restored.Transactions.First().COAId.Should().Be(accountId, "COAId should survive snapshot roundtrip as Guid");
    }

    #endregion

    #region D7 Fixes — Single-Sided Lines and Balance Validation

    [Fact]
    public void Journal_Create_WithBalancedSingleSidedLines_Succeeds()
    {
        var transactions = new List<TransactionDto>
        {
            new() { AccountId = Guid.NewGuid(), Debit = 100m, Credit = 0m },
            new() { AccountId = Guid.NewGuid(), Debit = 0m, Credit = 100m }
        };

        Result<Journal> result = Journal.Create("Balanced Entry", false, DateTime.UtcNow, transactions);

        result.IsSuccess.Should().BeTrue();
        result.Value.Transactions.Should().HaveCount(2);
        result.Value.Transactions.Sum(t => t.Debit).Should().Be(100m);
        result.Value.Transactions.Sum(t => t.Credit).Should().Be(100m);
    }

    [Fact]
    public void Journal_Create_WithUnbalancedLines_ReturnsFailure()
    {
        var transactions = new List<TransactionDto>
        {
            new() { AccountId = Guid.NewGuid(), Debit = 101m, Credit = 0m },
            new() { AccountId = Guid.NewGuid(), Debit = 0m, Credit = 2m }
        };

        Result<Journal> result = Journal.Create("Unbalanced Entry", false, DateTime.UtcNow, transactions);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Journal.Unbalanced");
    }

    [Fact]
    public void Journal_Create_WithBothZeroLine_ReturnsFailure()
    {
        var transactions = new List<TransactionDto>
        {
            new() { AccountId = Guid.NewGuid(), Debit = 0m, Credit = 0m }
        };

        Result<Journal> result = Journal.Create("Zero Line", false, DateTime.UtcNow, transactions);

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void Journal_Create_WithNegativeAmount_ReturnsFailure()
    {
        var transactions = new List<TransactionDto>
        {
            new() { AccountId = Guid.NewGuid(), Debit = -50m, Credit = 0m },
            new() { AccountId = Guid.NewGuid(), Debit = 0m, Credit = 50m }
        };

        Result<Journal> result = Journal.Create("Negative Line", false, DateTime.UtcNow, transactions);

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void Journal_Create_AndSnapshotRoundtrip_PreserveCompanyIdAndSourceDocument()
    {
        var companyId = Guid.NewGuid();
        var sourceDocId = Guid.NewGuid();
        var transactions = new List<TransactionDto>
        {
            new() { AccountId = Guid.NewGuid(), Debit = 250m, Credit = 0m },
            new() { AccountId = Guid.NewGuid(), Debit = 0m, Credit = 250m }
        };

        Result<Journal> result = Journal.Create(
            "Invoice Journal",
            isOpening: false,
            DateTime.UtcNow,
            transactions,
            companyId: companyId,
            sourceDocumentType: "CustomerInvoice",
            sourceDocumentId: sourceDocId);

        result.IsSuccess.Should().BeTrue();
        result.Value.CompanyId.Should().Be(companyId);
        result.Value.SourceDocumentType.Should().Be("CustomerInvoice");
        result.Value.SourceDocumentId.Should().Be(sourceDocId);

        JournalSnapshot snapshot = result.Value.ToSnapshot();
        snapshot.CompanyId.Should().Be(companyId);
        snapshot.SourceDocumentType.Should().Be("CustomerInvoice");
        snapshot.SourceDocumentId.Should().Be(sourceDocId);

        Journal restored = Journal.FromSnapshot(snapshot);
        restored.CompanyId.Should().Be(companyId);
        restored.SourceDocumentType.Should().Be("CustomerInvoice");
        restored.SourceDocumentId.Should().Be(sourceDocId);
    }

    #endregion
}
