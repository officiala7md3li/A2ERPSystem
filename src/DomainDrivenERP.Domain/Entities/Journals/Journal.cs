using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DomainDrivenERP.Domain.Dtos;
using DomainDrivenERP.Domain.Entities.Journals.DomainEvents;
using DomainDrivenERP.Domain.Entities.Transactions;
using DomainDrivenERP.Domain.Enums;
using DomainDrivenERP.Domain.Primitives;
using DomainDrivenERP.Domain.Shared.Guards;
using DomainDrivenERP.Domain.Shared.Results;

namespace DomainDrivenERP.Domain.Entities.Journals;
public sealed class Journal : AggregateRoot
{
    private readonly List<Transaction> _transactions = new();

    public Journal(Guid id, string? description, bool isOpening, DateTime journalDate, JournalStatus status, Guid companyId = default, string? sourceDocumentType = null, Guid? sourceDocumentId = null)
        : base(id)
    {
        Guard.Against.NullOrEmpty(id.ToString(), nameof(id));
        Guard.Against.NullOrEmpty(journalDate.ToString(), nameof(journalDate));
        Guard.Against.Null(status, nameof(status));

        Id = id;
        Description = description;
        IsOpening = isOpening;
        JournalDate = journalDate;
        Status = status;
        CompanyId = companyId;
        SourceDocumentType = sourceDocumentType;
        SourceDocumentId = sourceDocumentId;
    }
    public static Result<Journal> Create(string? description, bool isOpening, DateTime journalDate, List<TransactionDto> transactions, Guid companyId = default, string? sourceDocumentType = null, Guid? sourceDocumentId = null)
    {
        Guard.Against.NullOrEmpty(journalDate.ToString(), nameof(journalDate));

        if (transactions is null)
        {
            return Result.Failure<Journal>(new Error("Journal.Create", "Transactions list cannot be null."));
        }
        var journal = new Journal(Guid.NewGuid(), description, isOpening, journalDate, JournalStatus.Pending, companyId, sourceDocumentType, sourceDocumentId);
        Result addResult = journal.AddTransactions(transactions);
        if (addResult.IsFailure)
        {
            return Result.Failure<Journal>(addResult.Error);
        }

        journal.RaiseDomainEvent(new JournalCreatedDomainEvent(journal.Id, description, journalDate));
        return journal;
    }
    public Result UpdateJournalStatus(JournalStatus newStatus)
    {
        Guard.Against.Null(newStatus, nameof(newStatus));
        if (newStatus == Status)
        {
            return Result.Failure<Journal>(new Error("Journal.UpdateStatus", "New status is the same as the current status."));
        }

        Status = newStatus;
        return Result.Success();
    }
    public void AddTransactions(params Transaction[] transactions)
    {
        Guard.Against.Null(transactions, nameof(transactions));
        if (transactions == null || transactions.Length == 0)
        {
            throw new ArgumentException("At least one transaction must be provided.", nameof(transactions));
        }

        foreach (Transactions.Transaction transaction in transactions)
        {
            if (transaction.JournalId != Id)
            {
                throw new ArgumentException("The provided transaction does not belong to this journal.");
            }
            _transactions.Add(transaction);
        }
    }
    public Result AddTransactions(List<TransactionDto> transactions)
    {
        if (transactions is null || transactions.Count == 0)
        {
            return Result.Failure(new Error("Journal.AddTransactions", "At least one transaction must be provided."));
        }

        foreach (TransactionDto dto in transactions)
        {
            if (dto is null)
            {
                return Result.Failure(new Error("Journal.AddTransactions", "Transaction item cannot be null."));
            }

            if (dto.Debit < 0 || dto.Credit < 0)
            {
                return Result.Failure(new Error("Journal.AddTransactions", "Debit and credit amounts cannot be negative."));
            }

            if (dto.Debit == 0 && dto.Credit == 0)
            {
                return Result.Failure(new Error("Journal.AddTransactions", "Each transaction must have a positive debit or credit."));
            }
        }

        if (transactions.Sum(t => t.Debit) != transactions.Sum(t => t.Credit))
        {
            return Result.Failure(new Error("Journal.Unbalanced", "Total debit must equal total credit."));
        }

        foreach (TransactionDto dto in transactions)
        {
            var transaction = new Transaction(
                transactionId: Guid.NewGuid(),
                journalId: Id,
                cOAId: dto.AccountId,
                debit: dto.Debit,
                credit: dto.Credit);
            _transactions.Add(transaction);
        }
        return Result.Success();
    }

    public Result UpdateTransactions(List<Transaction> updatedTransactions)
    {
        Guard.Against.Null(updatedTransactions, nameof(updatedTransactions));
        if (updatedTransactions is null)
        {
            return Result.Failure<Journal>(new Error("Journal.UpdateTransactions", "Updated transactions list cannot be null."));
        }

        _transactions.Clear();
        _transactions.AddRange(updatedTransactions);
        return Result.Success();
    }

    public Result RemoveTransaction(Transaction transactionToRemove)
    {
        Guard.Against.Null(transactionToRemove, nameof(transactionToRemove));
        if (!_transactions.Contains(transactionToRemove))
        {
            return Result.Failure<Journal>(new Error("Journal.RemoveTransaction", "Transaction to remove does not exist."));
        }

        _transactions.Remove(transactionToRemove);
        return Result.Success();
    }

    public Guid Id { get; private set; }
    public string? Description { get; private set; }
    public bool IsOpening { get; private set; }
    public DateTime JournalDate { get; private set; }
    public JournalStatus Status { get; private set; }
    public Guid CompanyId { get; private set; }
    public string? SourceDocumentType { get; private set; }
    public Guid? SourceDocumentId { get; private set; }
    public IReadOnlyCollection<Transactions.Transaction> Transactions => _transactions;

    public JournalSnapshot ToSnapshot()
    {
        var snapshot = new JournalSnapshot
        {
            Id = Id,
            Description = Description,
            IsOpening = IsOpening,
            JournalDate = JournalDate,
            Status = Status,
            CompanyId = CompanyId,
            SourceDocumentType = SourceDocumentType,
            SourceDocumentId = SourceDocumentId
        };
        foreach (Transaction transaction in _transactions)
        {
            snapshot.Transactions.Add(transaction.ToSnapshot());
        }
        return snapshot;
    }
    public static Journal FromSnapshot(JournalSnapshot snapshot)
    {
        var journal = new Journal(
            snapshot.Id,
            snapshot.Description,
            snapshot.IsOpening,
            snapshot.JournalDate,
            snapshot.Status,
            snapshot.CompanyId,
            snapshot.SourceDocumentType,
            snapshot.SourceDocumentId);

        foreach (TransactionSnapshot transactionSnapshot in snapshot.Transactions)
        {
            var transaction = Transaction.FromSnapshot(transactionSnapshot);
            journal.AddTransactions(transaction);
        }

        return journal;
    }

}
