using DomainDrivenERP.Domain.Entities.Invoices;
using DomainDrivenERP.Domain.Entities.Invoices.DomainEvents;
using DomainDrivenERP.Domain.Enums;
using FluentAssertions;

namespace DomainDrivenERP.Application.UnitTests.Features.Entities;

public class VendorInvoiceEntityTests
{
    private static VendorInvoice CreateDraftVendorInvoice()
    {
        return VendorInvoice.Create(
            vendorId: Guid.NewGuid(),
            companyId: Guid.NewGuid(),
            currencyId: Guid.NewGuid(),
            invoiceDate: DateTime.UtcNow,
            vendorInvoiceNumber: "VND-EXT-001").Value;
    }

    [Fact]
    public void VendorInvoice_Create_WithValidData_Succeeds()
    {
        var result = VendorInvoice.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow, "VND-001");

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be(InvoiceStatus.Draft);
        result.Value.GrandTotal.Should().Be(0m);
    }

    [Fact]
    public void VendorInvoice_Post_WhenNotPending_Fails()
    {
        var invoice = CreateDraftVendorInvoice();

        var result = invoice.Post("VND-20261204-000001", "{}");

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("VendorInvoice.NotPending");
    }

    [Fact]
    public void VendorInvoice_Post_RecalculatesTotalsAfterLineBreakdowns_AndEventCarriesGrandTotal()
    {
        var invoice = CreateDraftVendorInvoice();
        var line = InvoiceLine.Create(invoice.Id, Guid.NewGuid(), 10, "PCS", 100m, "EGP").Value;
        invoice.AddLine(line);
        invoice.Submit();

        line.SetDiscountBreakdown(new[]
        {
            LineDiscountBreakdown.Create(line.Id, DiscountSource.PriceList, DiscountType.FixedAmount, 100m, 100m)
        });
        line.SetTaxBreakdown(new[]
        {
            LineTaxBreakdown.Create(line.Id, Guid.NewGuid(), "V009", "VAT 14%", 0.14m, 126m, isWithholding: false),
            LineTaxBreakdown.Create(line.Id, Guid.NewGuid(), "W001", "WHT 1%", 0.01m, -9m, isWithholding: true)
        });

        // Header totals remain stale from AddLine until Post() runs
        invoice.GrandTotal.Should().Be(1000m);

        var result = invoice.Post("VND-20261204-000001", "{}");

        result.IsSuccess.Should().BeTrue();
        invoice.Status.Should().Be(InvoiceStatus.Posted);
        invoice.SubTotal.Should().Be(1000m);
        invoice.TotalLineDiscount.Should().Be(100m);
        invoice.TotalTax.Should().Be(117m);
        invoice.GrandTotal.Should().Be(1017m);

        var postedEvent = invoice.GetDomainEvents()
            .OfType<VendorInvoicePostedDomainEvent>()
            .Should().ContainSingle().Subject;
        postedEvent.GrandTotal.Should().Be(1017m);
    }
}
