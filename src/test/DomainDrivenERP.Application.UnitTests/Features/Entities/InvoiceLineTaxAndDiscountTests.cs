using DomainDrivenERP.Application.Engines.DiscountEngine;
using DomainDrivenERP.Application.Engines.DiscountEngine.Models;
using DomainDrivenERP.Domain.Entities.Invoices;
using DomainDrivenERP.Domain.Entities.Invoices.DomainEvents;
using DomainDrivenERP.Domain.Enums;
using DomainDrivenERP.TaxEngine.Enums;
using DomainDrivenERP.TaxEngine.Factories;
using DomainDrivenERP.TaxEngine.MetaData;
using DomainDrivenERP.TaxEngine.Services;
using FluentAssertions;

namespace DomainDrivenERP.Application.UnitTests.Features.Entities;

public class InvoiceLineTaxAndDiscountTests
{
    [Fact]
    public void InvoiceLine_SetTaxBreakdown_WithSignedAmounts_SumsDirectlyWithoutDoubleNegation()
    {
        var line = InvoiceLine.Create(Guid.NewGuid(), Guid.NewGuid(), 10, "PCS", 100m, "EGP").Value;

        var breakdowns = new[]
        {
            LineTaxBreakdown.Create(line.Id, Guid.NewGuid(), "V009", "VAT 14%", 0.14m, 140m, isWithholding: false),
            LineTaxBreakdown.Create(line.Id, Guid.NewGuid(), "W001", "Withholding 1%", 0.01m, -10m, isWithholding: true)
        };

        line.SetTaxBreakdown(breakdowns);

        line.TotalTaxAmount.Should().Be(130m);
        line.NetAfterTax.Should().Be(1130m);
    }

    [Fact]
    public void TaxEngine_To_LineTaxBreakdown_To_InvoiceLine_To_CustomerInvoicePost_Integration()
    {
        var invoice = CustomerInvoice.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow).Value;
        var line = InvoiceLine.Create(invoice.Id, Guid.NewGuid(), 10, "PCS", 100m, "EGP").Value;
        invoice.AddLine(line);
        invoice.Submit();

        var taxEngine = new TaxCalculationEngineBuilder()
            .WithStrategy(TaxStrategyFactory.CreateRatioStrategy(TaxTypeEnum.V009, 0.14m))
            .WithStrategy(TaxStrategyFactory.CreateRatioStrategy(TaxTypeEnum.W001, 0.01m))
            .Build();

        IReadOnlyDictionary<TaxTypeEnum, decimal> taxResults = taxEngine.CalculateTaxes(line.NetAfterDiscount);
        taxResults[TaxTypeEnum.V009].Should().Be(140m);
        taxResults[TaxTypeEnum.W001].Should().Be(-10m);

        var breakdowns = taxResults
            .Select(kvp => LineTaxBreakdown.Create(
                line.Id,
                Guid.NewGuid(),
                kvp.Key.ToString(),
                kvp.Key.ToString(),
                0m,
                kvp.Value,
                kvp.Key.IsWCode()))
            .ToList();

        line.SetTaxBreakdown(breakdowns);
        line.TotalTaxAmount.Should().Be(130m);

        var postResult = invoice.Post("INV-20261204-000001", "{}");

        postResult.IsSuccess.Should().BeTrue();
        invoice.SubTotal.Should().Be(1000m);
        invoice.TotalTax.Should().Be(130m);
        invoice.GrandTotal.Should().Be(1130m);

        var postedEvent = invoice.GetDomainEvents()
            .OfType<CustomerInvoicePostedDomainEvent>()
            .Should().ContainSingle().Subject;
        postedEvent.GrandTotal.Should().Be(1130m);
    }

    [Fact]
    public void DiscountResolver_AllocationsMappedToLineDiscountBreakdowns_DoNotDuplicateTotalDiscount()
    {
        var resolver = new DiscountResolver();
        var line = InvoiceLine.Create(Guid.NewGuid(), Guid.NewGuid(), 10, "PCS", 100m, "EGP").Value;
        var candidates = new[]
        {
            new DiscountCandidate(DiscountSource.PriceList, DiscountType.Percentage, 10m, IsCombinable: true),
            new DiscountCandidate(DiscountSource.Category, DiscountType.Percentage, 5m, IsCombinable: true)
        };

        // 10% of 1000 = 100, then 5% of 900 = 45 => total = 145
        ResolvedLineDiscount resolved = resolver.Resolve(candidates, line.SubTotal, StackingMode.FullStacking);

        var discountBreakdowns = resolved.Allocations
            .Select(a => LineDiscountBreakdown.Create(
                line.Id,
                a.Candidate.Source,
                a.Candidate.Type,
                a.Candidate.Value,
                a.Amount))
            .ToList();

        line.SetDiscountBreakdown(discountBreakdowns);

        resolved.DiscountAmount.Should().Be(145m);
        line.DiscountBreakdowns.Should().HaveCount(2);
        line.DiscountBreakdowns.Select(d => d.DiscountAmount).Should().BeEquivalentTo(new[] { 100m, 45m });
        line.TotalDiscountAmount.Should().Be(145m);
    }
}
