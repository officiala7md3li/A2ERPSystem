using DomainDrivenERP.Application.Features.Journals.Commands.CreateJournal;
using DomainDrivenERP.Domain.Abstractions.Persistence.Data;
using DomainDrivenERP.Domain.Abstractions.Persistence.Repositories;
using DomainDrivenERP.Domain.Dtos;
using DomainDrivenERP.Domain.Entities.Journals;
using FluentAssertions;
using Moq;

namespace DomainDrivenERP.Application.UnitTests.Features.Journals.Commands.CreateJournal;

public class CreateJournalCommandHandlerTests
{
    private readonly Mock<IJournalRepository> _journalRepoMock = new();
    private readonly Mock<ICoaRepository> _coaRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    [Fact]
    public async Task Handle_WithCompanyIdAndSourceDocument_PersistsJournalWithMetadata()
    {
        var companyId = Guid.NewGuid();
        var sourceDocumentId = Guid.NewGuid();
        var account1 = Guid.NewGuid();
        var account2 = Guid.NewGuid();

        var command = new CreateJournalCommand(
            journalDate: new DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc),
            journalDescription: "Manual Multi-Company Entry",
            transactions: new List<TransactionDto>
            {
                new() { AccountId = account1, Debit = 500m, Credit = 0m },
                new() { AccountId = account2, Debit = 0m, Credit = 500m }
            },
            companyId: companyId,
            sourceDocumentType: "CustomerInvoice",
            sourceDocumentId: sourceDocumentId);

        Journal? persistedJournal = null;
        _journalRepoMock
            .Setup(r => r.CreateJournal(It.IsAny<Journal>(), It.IsAny<CancellationToken>()))
            .Callback<Journal, CancellationToken>((j, _) => persistedJournal = j)
            .Returns(Task.CompletedTask);

        var handler = new CreateJournalCommandHandler(_journalRepoMock.Object, _coaRepoMock.Object, _unitOfWorkMock.Object);

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.CompanyId.Should().Be(companyId);
        result.Value.SourceDocumentType.Should().Be("CustomerInvoice");
        result.Value.SourceDocumentId.Should().Be(sourceDocumentId);
        persistedJournal.Should().NotBeNull();
        persistedJournal!.CompanyId.Should().Be(companyId);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
