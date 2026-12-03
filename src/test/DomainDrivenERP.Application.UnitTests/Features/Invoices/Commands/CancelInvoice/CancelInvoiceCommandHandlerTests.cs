using DomainDrivenERP.Application.Features.Invoices.Commands.CancelInvoice;
using DomainDrivenERP.Domain.Abstractions.Persistence.Data;
using DomainDrivenERP.Domain.Abstractions.Persistence.Repositories;
using DomainDrivenERP.Domain.Entities.Invoices;
using DomainDrivenERP.Domain.Entities.Journals;
using DomainDrivenERP.Domain.Enums;
using FluentAssertions;
using MediatR;
using Moq;

namespace DomainDrivenERP.Application.UnitTests.Features.Invoices.Commands.CancelInvoice;

public class CancelInvoiceCommandHandlerTests
{
    private readonly Mock<ICustomerInvoiceRepository> _invoiceRepoMock = new();
    private readonly Mock<IJournalRepository> _journalRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ISender> _senderMock = new();

    private CancelInvoiceCommandHandler CreateHandler()
        => new(
            _invoiceRepoMock.Object,
            _journalRepoMock.Object,
            _unitOfWorkMock.Object,
            _senderMock.Object);

    private static CustomerInvoice CreatePostedInvoice(decimal? taxAmount = null)
    {
        var invoice = CustomerInvoice.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow).Value;
        var line = InvoiceLine.Create(invoice.Id, Guid.NewGuid(), 10, "PCS", 100m, "EGP").Value;
        invoice.AddLine(line);
        invoice.Submit();

        if (taxAmount.HasValue)
        {
            line.SetTaxBreakdown(new[]
            {
                LineTaxBreakdown.Create(
                    line.Id,
                    Guid.NewGuid(),
                    taxAmount.Value < 0 ? "W001" : "V009",
                    "Tax",
                    0.1m,
                    taxAmount.Value,
                    isWithholding: taxAmount.Value < 0)
            });
        }

        invoice.Post("INV-20261204-000001", "{}");
        return invoice;
    }

    [Fact]
    public async Task Handle_CancellingPostedInvoiceWithZeroTax_CreatesBalancedTwoLineReversalJournal()
    {
        var invoice = CreatePostedInvoice(taxAmount: null);
        _invoiceRepoMock
            .Setup(r => r.GetByIdAsync(invoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        Journal? createdJournal = null;
        _journalRepoMock
            .Setup(r => r.CreateJournal(It.IsAny<Journal>(), It.IsAny<CancellationToken>()))
            .Callback<Journal, CancellationToken>((j, _) => createdJournal = j)
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(
            new CancelInvoiceCommand(invoice.Id, "Customer requested cancellation"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        invoice.Status.Should().Be(InvoiceStatus.Cancelled);
        createdJournal.Should().NotBeNull();
        createdJournal!.CompanyId.Should().Be(invoice.CompanyId);
        createdJournal.SourceDocumentType.Should().Be("CustomerInvoice");
        createdJournal.SourceDocumentId.Should().Be(invoice.Id);
        createdJournal.Transactions.Should().HaveCount(2);
        createdJournal.Transactions.Sum(t => t.Debit).Should().Be(1000m);
        createdJournal.Transactions.Sum(t => t.Credit).Should().Be(1000m);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_CancellingPostedInvoiceWithPositiveTax_CreatesBalancedThreeLineReversalJournal()
    {
        var invoice = CreatePostedInvoice(taxAmount: 140m);
        _invoiceRepoMock
            .Setup(r => r.GetByIdAsync(invoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        Journal? createdJournal = null;
        _journalRepoMock
            .Setup(r => r.CreateJournal(It.IsAny<Journal>(), It.IsAny<CancellationToken>()))
            .Callback<Journal, CancellationToken>((j, _) => createdJournal = j)
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(
            new CancelInvoiceCommand(invoice.Id, "Duplicate invoice"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        createdJournal.Should().NotBeNull();
        createdJournal!.Transactions.Should().HaveCount(3);
        createdJournal.Transactions.Sum(t => t.Debit).Should().Be(1140m);
        createdJournal.Transactions.Sum(t => t.Credit).Should().Be(1140m);
    }

    [Fact]
    public async Task Handle_CancellingPostedInvoiceWithNegativeTax_CreatesBalancedThreeLineReversalJournal()
    {
        var invoice = CreatePostedInvoice(taxAmount: -50m);
        _invoiceRepoMock
            .Setup(r => r.GetByIdAsync(invoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        Journal? createdJournal = null;
        _journalRepoMock
            .Setup(r => r.CreateJournal(It.IsAny<Journal>(), It.IsAny<CancellationToken>()))
            .Callback<Journal, CancellationToken>((j, _) => createdJournal = j)
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(
            new CancelInvoiceCommand(invoice.Id, "Withholding adjustment"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        createdJournal.Should().NotBeNull();
        createdJournal!.Transactions.Should().HaveCount(3);
        createdJournal.Transactions.Sum(t => t.Debit).Should().Be(1000m);
        createdJournal.Transactions.Sum(t => t.Credit).Should().Be(1000m);
    }
}
