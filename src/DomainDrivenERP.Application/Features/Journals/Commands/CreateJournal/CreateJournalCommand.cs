using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DomainDrivenERP.Application.Abstractions.Messaging;
using DomainDrivenERP.Domain.Dtos;
using DomainDrivenERP.Domain.Entities.Journals;

namespace DomainDrivenERP.Application.Features.Journals.Commands.CreateJournal;
public class CreateJournalCommand : ICommand<Journal>
{
    public CreateJournalCommand(
        DateTime journalDate,
        string journalDescription,
        List<TransactionDto> transactions,
        Guid companyId = default,
        string? sourceDocumentType = null,
        Guid? sourceDocumentId = null)
    {
        JournalDate = journalDate;
        JournalDescription = journalDescription;
        Transactions = transactions;
        CompanyId = companyId;
        SourceDocumentType = sourceDocumentType;
        SourceDocumentId = sourceDocumentId;
    }

    public DateTime JournalDate { get; }
    public string JournalDescription { get; }
    public List<TransactionDto> Transactions { get; }
    public Guid CompanyId { get; }
    public string? SourceDocumentType { get; }
    public Guid? SourceDocumentId { get; }

}
