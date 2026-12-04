using DomainDrivenERP.Domain.Entities.Invoices;
using DomainDrivenERP.Domain.Enums;
using FluentAssertions;

namespace DomainDrivenERP.Application.UnitTests.Features.Entities;

public class CreditNoteEntityTests
{
    private static CreditNote CreateDraftNote()
    {
        var result = CreditNote.Create(
            customerId: Guid.NewGuid(),
            companyId: Guid.NewGuid(),
            currencyId: Guid.NewGuid(),
            originalInvoiceId: Guid.NewGuid(),
            noteDate: DateTime.UtcNow,
            reason: "Return of goods");
        return result.Value;
    }

    [Fact]
    public void CreditNote_Create_WithValidData_Succeeds()
    {
        var result = CreditNote.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), DateTime.UtcNow, "Damaged goods");

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be(InvoiceStatus.Draft);
    }

    [Fact]
    public void CreditNote_Create_WithEmptyCustomerId_Fails()
    {
        var result = CreditNote.Create(
            Guid.Empty, Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), DateTime.UtcNow, "reason");

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void CreditNote_Submit_WithLines_ChangeStatusToPending()
    {
        var note = CreateDraftNote();
        var line = InvoiceLine.Create(note.Id, Guid.NewGuid(), 1, "PCS", 100m, "EGP").Value;
        note.AddLine(line);

        var result = note.Submit();

        result.IsSuccess.Should().BeTrue();
        note.Status.Should().Be(InvoiceStatus.Pending);
    }

    [Fact]
    public void CreditNote_Post_WhenPending_AssignsSequenceAndPostedStatus()
    {
        var note = CreateDraftNote();
        note.AddLine(InvoiceLine.Create(note.Id, Guid.NewGuid(), 1, "PCS", 100m, "EGP").Value);
        note.Submit();

        var result = note.Post("CRN-20260324-000001", "{}");

        result.IsSuccess.Should().BeTrue();
        note.Status.Should().Be(InvoiceStatus.Posted);
        note.SequenceNumber.Should().Be("CRN-20260324-000001");
    }

    [Fact]
    public void CreditNote_Cancel_WhenPending_Succeeds()
    {
        var note = CreateDraftNote();
        note.AddLine(InvoiceLine.Create(note.Id, Guid.NewGuid(), 1, "PCS", 100m, "EGP").Value);
        note.Submit(); // → Pending

        var result = note.Cancel();

        result.IsSuccess.Should().BeTrue();
        note.Status.Should().Be(InvoiceStatus.Cancelled);
    }

    [Fact]
    public void CreditNote_Cancel_WhenPosted_Fails()
    {
        var note = CreateDraftNote();
        note.AddLine(InvoiceLine.Create(note.Id, Guid.NewGuid(), 1, "PCS", 100m, "EGP").Value);
        note.Submit();
        note.Post("CRN-001", "{}");

        var result = note.Cancel();

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("CreditNote.CannotCancel");
    }

    [Fact]
    public void CreditNote_Post_RecalculatesTotalsAfterLineBreakdowns_AndEventCarriesGrandTotal()
    {
        var note = CreateDraftNote();
        var line = InvoiceLine.Create(note.Id, Guid.NewGuid(), 10, "PCS", 100m, "EGP").Value;
        note.AddLine(line);
        note.Submit();

        line.SetDiscountBreakdown(new[]
        {
            LineDiscountBreakdown.Create(line.Id, DiscountSource.PriceList, DiscountType.FixedAmount, 50m, 50m)
        });
        line.SetTaxBreakdown(new[]
        {
            LineTaxBreakdown.Create(line.Id, Guid.NewGuid(), "V009", "VAT 14%", 0.14m, 133m, isWithholding: false)
        });

        var result = note.Post("CRN-20261204-000001", "{}");

        result.IsSuccess.Should().BeTrue();
        note.TotalAmount.Should().Be(950m);
        note.TotalTax.Should().Be(133m);
        note.GrandTotal.Should().Be(1083m);

        var postedEvent = note.GetDomainEvents()
            .OfType<DomainDrivenERP.Domain.Entities.Invoices.DomainEvents.CreditNotePostedDomainEvent>()
            .Should().ContainSingle().Subject;
        postedEvent.GrandTotal.Should().Be(1083m);
    }

}
