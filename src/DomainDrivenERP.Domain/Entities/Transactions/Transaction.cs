using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DomainDrivenERP.Domain.Entities.COAs;
using DomainDrivenERP.Domain.Entities.Journals;
using DomainDrivenERP.Domain.Primitives;
using DomainDrivenERP.Domain.Shared.Guards;

namespace DomainDrivenERP.Domain.Entities.Transactions;
public sealed class Transaction : BaseEntity
{
    internal Transaction()
    {

    }
    internal Transaction(Guid transactionId, Guid journalId, Guid cOAId, decimal debit, decimal credit)
        : base(transactionId)
    {
        Guard.Against.NullOrWhiteSpace(transactionId.ToString(), nameof(transactionId));
        Guard.Against.NullOrWhiteSpace(journalId.ToString(), nameof(journalId));
        Guard.Against.Null(cOAId, nameof(cOAId));
        Guard.Against.NumberNegative(debit, nameof(debit));
        Guard.Against.NumberNegative(credit, nameof(credit));
        if (debit == 0 && credit == 0)
        {
            throw new ArgumentException("Both debit and credit cannot be zero.");
        }

        TransactionId = transactionId;
        JournalId = journalId;
        COAId = cOAId;
        Debit = debit;
        Credit = credit;
    }

    public Guid TransactionId { get; private set; }
    public Guid JournalId { get; private set; }
    public Journal Journal { get; private set; }
    public Guid COAId { get; private set; }
    public Accounts COA { get; private set; }
    public decimal Debit { get; private set; }
    public decimal Credit { get; private set; }

    public TransactionSnapshot ToSnapshot()
    {
        return new TransactionSnapshot
        {
            TransactionId = TransactionId,
            JournalId = JournalId,
            COAId = COAId,
            Debit = Debit,
            Credit = Credit
        };
    }
    public static Transaction FromSnapshot(TransactionSnapshot snapshot)
    {
        return new Transaction(
            snapshot.TransactionId,
            snapshot.JournalId,
            snapshot.COAId,
            snapshot.Debit,
            snapshot.Credit
        );
    }

}
