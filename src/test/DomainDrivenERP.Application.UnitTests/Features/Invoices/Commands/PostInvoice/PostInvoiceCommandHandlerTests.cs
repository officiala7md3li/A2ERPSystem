using DomainDrivenERP.Application.Engines.DiscountEngine;
using DomainDrivenERP.Application.Engines.SequenceEngine;
using DomainDrivenERP.Application.Features.Invoices.Commands.PostInvoice;
using DomainDrivenERP.Domain.Abstractions.Persistence.Data;
using DomainDrivenERP.Domain.Abstractions.Persistence.Repositories;
using DomainDrivenERP.Domain.Entities.Invoices;
using DomainDrivenERP.Domain.Entities.Products;
using DomainDrivenERP.Domain.Entities.TaxDefinitions;
using DomainDrivenERP.Domain.Entities.TaxGroups;
using DomainDrivenERP.Domain.Enums;
using FluentAssertions;
using Moq;

namespace DomainDrivenERP.Application.UnitTests.Features.Invoices.Commands.PostInvoice;

public class PostInvoiceCommandHandlerTests
{
    private readonly Mock<ICustomerInvoiceRepository> _invoiceRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ISequenceStore> _sequenceStoreMock = new();
    private readonly Mock<ITaxDefinitionRepository> _taxDefRepoMock = new();
    private readonly Mock<ITaxGroupRepository> _taxGroupRepoMock = new();
    private readonly Mock<IProductRepository> _productRepoMock = new();
    private readonly DiscountResolver _discountResolver = new();

    public PostInvoiceCommandHandlerTests()
    {
        _taxDefRepoMock
            .Setup(r => r.GetAllActiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TaxDefinition>());
    }

    private PostInvoiceCommandHandler CreateHandler()
    {
        var sequenceEngine = new SequenceEngine(_sequenceStoreMock.Object);
        return new PostInvoiceCommandHandler(
            _invoiceRepoMock.Object,
            _unitOfWorkMock.Object,
            _discountResolver,
            sequenceEngine,
            _taxDefRepoMock.Object,
            _taxGroupRepoMock.Object,
            _productRepoMock.Object);
    }

    private static CustomerInvoice CreateInvoiceWithLine(
        bool submit = false,
        bool post = false,
        bool cancel = false,
        Guid? taxGroupId = null,
        Guid? itemId = null)
    {
        var invoice = CustomerInvoice.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc)).Value;
        var line = InvoiceLine.Create(
            invoice.Id,
            itemId ?? Guid.NewGuid(),
            10,
            "PCS",
            100m,
            "EGP",
            taxGroupId: taxGroupId).Value;
        invoice.AddLine(line);

        if (submit)
            invoice.Submit();
        if (post)
            invoice.Post("INV-20261204-000001", "{}");
        if (cancel)
            invoice.Cancel();

        return invoice;
    }

    // ─────────────────────────────────────────────────────────────
    // D12 — Fail fast before loading taxes, opening Tx, or burning sequence
    // ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_WhenInvoiceIsDraft_FailsWithNotPending_AndDoesNotConsumeSequenceNumber()
    {
        var draftInvoice = CreateInvoiceWithLine(submit: false);
        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(draftInvoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(draftInvoice);

        var result = await CreateHandler().Handle(new PostInvoiceCommand(draftInvoice.Id), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("CustomerInvoice.NotPending");
        _sequenceStoreMock.Verify(
            s => s.IncrementWithLockAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _sequenceStoreMock.Verify(
            s => s.IncrementAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<long>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _taxDefRepoMock.Verify(r => r.GetAllActiveAsync(It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        _invoiceRepoMock.Verify(
            r => r.AddBreakdownsAsync(It.IsAny<IEnumerable<LineTaxBreakdown>>(), It.IsAny<IEnumerable<LineDiscountBreakdown>>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(true, false)]  // Posted
    [InlineData(false, true)]  // Cancelled
    public async Task Handle_WhenInvoiceIsPostedOrCancelled_FailsWithNotPending_AndDoesNotConsumeSequenceNumber(
        bool isPosted,
        bool isCancelled)
    {
        var invoice = CreateInvoiceWithLine(submit: isPosted, post: isPosted, cancel: isCancelled);
        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(invoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);

        var result = await CreateHandler().Handle(new PostInvoiceCommand(invoice.Id), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("CustomerInvoice.NotPending");
        _sequenceStoreMock.Verify(
            s => s.IncrementWithLockAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenInvoiceNotFound_FailsWithNotFound_AndDoesNotConsumeSequenceNumber()
    {
        var missingId = Guid.NewGuid();
        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(missingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((CustomerInvoice?)null);

        var result = await CreateHandler().Handle(new PostInvoiceCommand(missingId), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("CustomerInvoice.NotFound");
        _sequenceStoreMock.Verify(
            s => s.IncrementWithLockAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // ─────────────────────────────────────────────────────────────
    // D5 — Real TaxGroup / TaxDefinition snapshot metadata
    // ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_WithLineTaxGroup_UsesRealTaxDefinitionsCompoundDependenciesAndOverrideRate()
    {
        var tbl01 = TaxDefinition.Create("Tbl01", "Table Tax", "ضريبة الجدول", TaxCalculationMethod.Percentage, 0.05m).Value;
        var v009 = TaxDefinition.Create("V009", "Value Added Tax", "ضريبة القيمة المضافة", TaxCalculationMethod.Percentage, 0.14m).Value;
        v009.AddDependency(tbl01.Id);

        var invoice = CreateInvoiceWithLine(submit: false);
        var taxGroup = TaxGroup.Create(invoice.CompanyId, "Standard + Custom Table", "قياسي").Value;
        taxGroup.AddTax(tbl01.Id, overrideRate: 0.08m); // override 5% -> 8%
        taxGroup.AddTax(v009.Id);

        // Recreate line with explicit TaxGroupId
        var invoiceWithGroup = CreateInvoiceWithLine(submit: true, taxGroupId: taxGroup.Id);
        // Align companyId for clarity
        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(invoiceWithGroup.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoiceWithGroup);
        _taxDefRepoMock
            .Setup(r => r.GetAllActiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TaxDefinition> { tbl01, v009 });
        _taxGroupRepoMock
            .Setup(r => r.GetWithItemsAsync(taxGroup.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(taxGroup);
        _sequenceStoreMock
            .Setup(s => s.IncrementWithLockAsync("INV", invoiceWithGroup.CompanyId, invoiceWithGroup.InvoiceDate.Date, It.IsAny<CancellationToken>()))
            .ReturnsAsync(7L);

        List<LineTaxBreakdown> capturedTaxes = new();
        _invoiceRepoMock
            .Setup(r => r.AddBreakdownsAsync(
                It.IsAny<IEnumerable<LineTaxBreakdown>>(),
                It.IsAny<IEnumerable<LineDiscountBreakdown>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<LineTaxBreakdown>, IEnumerable<LineDiscountBreakdown>, CancellationToken>((t, _, _) => capturedTaxes = t.ToList())
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(new PostInvoiceCommand(invoiceWithGroup.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        // Tbl01 = 1000 * 0.08 = 80; V009 = (1000 + 80) * 0.14 = 151.20; TotalTax = 231.20
        capturedTaxes.Should().HaveCount(2);

        var tblBreakdown = capturedTaxes.Single(t => t.TaxCode == "Tbl01");
        tblBreakdown.TaxDefinitionId.Should().Be(tbl01.Id);
        tblBreakdown.TaxName.Should().Be("Table Tax");
        tblBreakdown.Rate.Should().Be(0.08m);
        tblBreakdown.TaxAmount.Should().Be(80m);
        tblBreakdown.IsWithholding.Should().BeFalse();
        tblBreakdown.CalculationMethod.Should().Be("Percentage");
        tblBreakdown.BaseAmount.Should().Be(1000m);

        var vatBreakdown = capturedTaxes.Single(t => t.TaxCode == "V009");
        vatBreakdown.TaxDefinitionId.Should().Be(v009.Id);
        vatBreakdown.TaxName.Should().Be("Value Added Tax");
        vatBreakdown.Rate.Should().Be(0.14m);
        vatBreakdown.TaxAmount.Should().Be(151.20m);
        vatBreakdown.IsWithholding.Should().BeFalse();
        vatBreakdown.CalculationMethod.Should().Be("Percentage");
        vatBreakdown.BaseAmount.Should().Be(1000m);

        invoiceWithGroup.TotalTax.Should().Be(231.20m);
        invoiceWithGroup.GrandTotal.Should().Be(1231.20m);
    }

    [Fact]
    public async Task Handle_WithFixedAmountTaxDefinition_RecordsFixedAmountCalculationMethodAndBaseAmount()
    {
        var st02 = TaxDefinition.Create("ST02", "Stamp Duty", "دمغة", TaxCalculationMethod.FixedAmount, 25m).Value;
        var invoice = CreateInvoiceWithLine(submit: false);
        var taxGroup = TaxGroup.Create(invoice.CompanyId, "Fixed Stamp", "دمغة ثابتة").Value;
        taxGroup.AddTax(st02.Id);

        var invoiceWithGroup = CreateInvoiceWithLine(submit: true, taxGroupId: taxGroup.Id);
        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(invoiceWithGroup.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoiceWithGroup);
        _taxDefRepoMock
            .Setup(r => r.GetAllActiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TaxDefinition> { st02 });
        _taxGroupRepoMock
            .Setup(r => r.GetWithItemsAsync(taxGroup.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(taxGroup);
        _sequenceStoreMock
            .Setup(s => s.IncrementWithLockAsync("INV", invoiceWithGroup.CompanyId, invoiceWithGroup.InvoiceDate.Date, It.IsAny<CancellationToken>()))
            .ReturnsAsync(8L);

        List<LineTaxBreakdown> capturedTaxes = new();
        _invoiceRepoMock
            .Setup(r => r.AddBreakdownsAsync(
                It.IsAny<IEnumerable<LineTaxBreakdown>>(),
                It.IsAny<IEnumerable<LineDiscountBreakdown>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<LineTaxBreakdown>, IEnumerable<LineDiscountBreakdown>, CancellationToken>((t, _, _) => capturedTaxes = t.ToList())
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(new PostInvoiceCommand(invoiceWithGroup.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var stamp = capturedTaxes.Should().ContainSingle().Subject;
        stamp.TaxDefinitionId.Should().Be(st02.Id);
        stamp.TaxCode.Should().Be("ST02");
        stamp.CalculationMethod.Should().Be("FixedAmount");
        stamp.BaseAmount.Should().Be(1000m);
        stamp.TaxAmount.Should().Be(25m);
        invoiceWithGroup.GrandTotal.Should().Be(1025m);
    }

    [Fact]
    public async Task Handle_WithCompanyDefaultTaxGroupContainingWithholding_StoresRealMetadataAndSignedTax()
    {
        var v009 = TaxDefinition.Create("V009", "Value Added Tax", "ضريبة القيمة المضافة", TaxCalculationMethod.Percentage, 0.14m).Value;
        var w001 = TaxDefinition.Create("W001", "Withholding Tax 5%", "خصم ضريبي", TaxCalculationMethod.Percentage, 0.05m, isWithholding: true).Value;

        var invoice = CreateInvoiceWithLine(submit: true);
        var defaultGroup = TaxGroup.Create(invoice.CompanyId, "Default Withholding Group", "افتراضي", isDefault: true).Value;
        defaultGroup.AddTax(v009.Id);
        defaultGroup.AddTax(w001.Id);

        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(invoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);
        _taxDefRepoMock
            .Setup(r => r.GetAllActiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TaxDefinition> { v009, w001 });
        _taxGroupRepoMock
            .Setup(r => r.GetDefaultByCompanyIdAsync(invoice.CompanyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(defaultGroup);
        _taxGroupRepoMock
            .Setup(r => r.GetWithItemsAsync(defaultGroup.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(defaultGroup);
        _sequenceStoreMock
            .Setup(s => s.IncrementWithLockAsync("INV", invoice.CompanyId, invoice.InvoiceDate.Date, It.IsAny<CancellationToken>()))
            .ReturnsAsync(2L);

        List<LineTaxBreakdown> capturedTaxes = new();
        _invoiceRepoMock
            .Setup(r => r.AddBreakdownsAsync(
                It.IsAny<IEnumerable<LineTaxBreakdown>>(),
                It.IsAny<IEnumerable<LineDiscountBreakdown>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<LineTaxBreakdown>, IEnumerable<LineDiscountBreakdown>, CancellationToken>((t, _, _) => capturedTaxes = t.ToList())
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(new PostInvoiceCommand(invoice.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var wht = capturedTaxes.Single(t => t.TaxCode == "W001");
        wht.TaxDefinitionId.Should().Be(w001.Id);
        wht.TaxName.Should().Be("Withholding Tax 5%");
        wht.Rate.Should().Be(0.05m);
        wht.IsWithholding.Should().BeTrue();
        wht.TaxAmount.Should().Be(-50m);

        // +140 - 50 = 90
        invoice.TotalTax.Should().Be(90m);
        invoice.GrandTotal.Should().Be(1090m);
    }

    [Fact]
    public async Task Handle_WhenProductIsTaxExemptAndNoLineTaxGroup_AppliesZeroTaxes()
    {
        var itemId = Guid.NewGuid();
        var uomId = Guid.NewGuid();
        var product = Product.Create("Exempt Book", 100m, "EGP", 10, "SKU00001", "BK-1", "Exempt", Guid.NewGuid(), uomId).Value;
        product.SetTaxGroup(null, TaxGroupSource.Exempt);

        var invoice = CreateInvoiceWithLine(submit: true, itemId: itemId);
        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(invoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);
        _productRepoMock
            .Setup(r => r.GetByIdAsync(itemId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);
        _sequenceStoreMock
            .Setup(s => s.IncrementWithLockAsync("INV", invoice.CompanyId, invoice.InvoiceDate.Date, It.IsAny<CancellationToken>()))
            .ReturnsAsync(3L);

        List<LineTaxBreakdown> capturedTaxes = new();
        _invoiceRepoMock
            .Setup(r => r.AddBreakdownsAsync(
                It.IsAny<IEnumerable<LineTaxBreakdown>>(),
                It.IsAny<IEnumerable<LineDiscountBreakdown>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<LineTaxBreakdown>, IEnumerable<LineDiscountBreakdown>, CancellationToken>((t, _, _) => capturedTaxes = t.ToList())
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(new PostInvoiceCommand(invoice.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        capturedTaxes.Should().BeEmpty();
        invoice.TotalTax.Should().Be(0m);
        invoice.GrandTotal.Should().Be(1000m);
    }

    [Fact]
    public async Task Handle_WhenNoTaxGroupConfiguredButActiveV009Exists_UsesV009DefinitionMetadata()
    {
        var v009 = TaxDefinition.Create("V009", "Egyptian VAT 14%", "ضريبة القيمة المضافة", TaxCalculationMethod.Percentage, 0.14m).Value;
        var pendingInvoice = CreateInvoiceWithLine(submit: true);
        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(pendingInvoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pendingInvoice);
        _taxDefRepoMock
            .Setup(r => r.GetAllActiveAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<TaxDefinition> { v009 });
        _sequenceStoreMock
            .Setup(s => s.IncrementWithLockAsync("INV", pendingInvoice.CompanyId, pendingInvoice.InvoiceDate.Date, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1L);

        List<LineTaxBreakdown> capturedTaxes = new();
        _invoiceRepoMock
            .Setup(r => r.AddBreakdownsAsync(
                It.IsAny<IEnumerable<LineTaxBreakdown>>(),
                It.IsAny<IEnumerable<LineDiscountBreakdown>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<LineTaxBreakdown>, IEnumerable<LineDiscountBreakdown>, CancellationToken>((t, _, _) => capturedTaxes = t.ToList())
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(new PostInvoiceCommand(pendingInvoice.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var tax = capturedTaxes.Should().ContainSingle().Subject;
        tax.TaxDefinitionId.Should().Be(v009.Id);
        tax.TaxCode.Should().Be("V009");
        tax.TaxName.Should().Be("Egyptian VAT 14%");
        tax.Rate.Should().Be(0.14m);
        tax.TaxAmount.Should().Be(140m);
        pendingInvoice.GrandTotal.Should().Be(1140m);
    }

    // ─────────────────────────────────────────────────────────────
    // D8 — Transaction boundary around sequence, post, and save
    // ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_WhenInvoiceIsPending_ExecutesSequenceAndSaveInsideTransactionBoundary()
    {
        var pendingInvoice = CreateInvoiceWithLine(submit: true);
        var callOrder = new List<string>();

        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(pendingInvoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pendingInvoice);
        _unitOfWorkMock
            .Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .Callback(() => callOrder.Add("BeginTransaction"))
            .Returns(Task.CompletedTask);
        _sequenceStoreMock
            .Setup(s => s.IncrementWithLockAsync("INV", pendingInvoice.CompanyId, pendingInvoice.InvoiceDate.Date, It.IsAny<CancellationToken>()))
            .Callback(() => callOrder.Add("NextSequence"))
            .ReturnsAsync(1L);
        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => callOrder.Add("SaveChanges"))
            .Returns(Task.CompletedTask);
        _unitOfWorkMock
            .Setup(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()))
            .Callback(() => callOrder.Add("CommitTransaction"))
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(new PostInvoiceCommand(pendingInvoice.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.SequenceNumber.Should().Be("INV-20261204-000001");
        result.Value.GrandTotal.Should().Be(1140m);
        result.Value.Status.Should().Be(InvoiceStatus.Posted.ToString());

        callOrder.Should().ContainInOrder("BeginTransaction", "NextSequence", "SaveChanges", "CommitTransaction");
        _unitOfWorkMock.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenSaveChangesThrows_RollsBackTransactionAndDoesNotCommit()
    {
        var pendingInvoice = CreateInvoiceWithLine(submit: true);
        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(pendingInvoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pendingInvoice);
        _sequenceStoreMock
            .Setup(s => s.IncrementWithLockAsync("INV", pendingInvoice.CompanyId, pendingInvoice.InvoiceDate.Date, It.IsAny<CancellationToken>()))
            .ReturnsAsync(5L);
        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Simulated DB failure"));

        var act = () => CreateHandler().Handle(new PostInvoiceCommand(pendingInvoice.Id), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenSequenceStoreThrows_RollsBackTransactionAndDoesNotSaveOrCommit()
    {
        var pendingInvoice = CreateInvoiceWithLine(submit: true);
        _invoiceRepoMock
            .Setup(r => r.GetByIdWithLinesAsync(pendingInvoice.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pendingInvoice);
        _sequenceStoreMock
            .Setup(s => s.IncrementWithLockAsync("INV", pendingInvoice.CompanyId, pendingInvoice.InvoiceDate.Date, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("Sequence store unavailable"));

        var act = () => CreateHandler().Handle(new PostInvoiceCommand(pendingInvoice.Id), CancellationToken.None);

        await act.Should().ThrowAsync<TimeoutException>();
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
