using DomainDrivenERP.Application.Abstractions.Messaging;
using DomainDrivenERP.Application.Engines.DiscountEngine;
using DomainDrivenERP.Application.Engines.DiscountEngine.Models;
using DomainDrivenERP.Application.Engines.SequenceEngine;
using DomainDrivenERP.Domain.Abstractions.Persistence.Data;
using DomainDrivenERP.Domain.Abstractions.Persistence.Repositories;
using DomainDrivenERP.Domain.Entities.Invoices;
using DomainDrivenERP.Domain.Entities.Products;
using DomainDrivenERP.Domain.Entities.TaxDefinitions;
using DomainDrivenERP.Domain.Entities.TaxGroups;
using DomainDrivenERP.Domain.Enums;
using DomainDrivenERP.Domain.Shared.Results;
using DomainDrivenERP.TaxEngine.Enums;
using DomainDrivenERP.TaxEngine.Factories;
using DomainDrivenERP.TaxEngine.Interfaces;
using DomainDrivenERP.TaxEngine.Services;
using DomainDrivenERP.TaxEngine.Strategies;

namespace DomainDrivenERP.Application.Features.Invoices.Commands.PostInvoice;

/// <summary>
/// Full Invoicing Orchestrator:
///   1. Loads invoice with all lines and fails fast if not Pending.
///   2. Preloads active tax definitions and company default tax group.
///   3. Per-line: resolves discounts via DiscountResolver, builds dynamic TaxCalculationEngine from TaxGroup/TaxDefinitions, and stamps breakdowns.
///   4. Inside a unit-of-work transaction: obtains a gapless sequence number via ISequenceEngine, posts the invoice, and persists.
/// </summary>
internal sealed class PostInvoiceCommandHandler
    : ICommandHandler<PostInvoiceCommand, PostInvoiceResult>
{
    private readonly ICustomerInvoiceRepository _invoiceRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly DiscountResolver _discountResolver;
    private readonly ISequenceEngine _sequenceEngine;
    private readonly ITaxDefinitionRepository _taxDefinitionRepository;
    private readonly ITaxGroupRepository _taxGroupRepository;
    private readonly IProductRepository _productRepository;

    public PostInvoiceCommandHandler(
        ICustomerInvoiceRepository invoiceRepository,
        IUnitOfWork unitOfWork,
        DiscountResolver discountResolver,
        ISequenceEngine sequenceEngine,
        ITaxDefinitionRepository taxDefinitionRepository,
        ITaxGroupRepository taxGroupRepository,
        IProductRepository productRepository)
    {
        _invoiceRepository = invoiceRepository;
        _unitOfWork = unitOfWork;
        _discountResolver = discountResolver;
        _sequenceEngine = sequenceEngine;
        _taxDefinitionRepository = taxDefinitionRepository;
        _taxGroupRepository = taxGroupRepository;
        _productRepository = productRepository;
    }

    public async Task<Result<PostInvoiceResult>> Handle(
        PostInvoiceCommand request,
        CancellationToken cancellationToken)
    {
        // ── 1. Load Invoice ───────────────────────────────────────────
        var invoice = await _invoiceRepository.GetByIdWithLinesAsync(request.InvoiceId, cancellationToken);
        if (invoice is null)
            return Result.Failure<PostInvoiceResult>(
                new Error("CustomerInvoice.NotFound", $"Invoice '{request.InvoiceId}' not found."));

        // Fail fast BEFORE loading tax data or consuming a sequence number — otherwise a rejected Post burns a number (gap).
        if (invoice.Status != InvoiceStatus.Pending)
            return Result.Failure<PostInvoiceResult>(
                new Error("CustomerInvoice.NotPending", "Only pending invoices can be posted."));

        // ── 2. Preload Tax Metadata ───────────────────────────────────
        var activeTaxDefinitions = await _taxDefinitionRepository.GetAllActiveAsync(cancellationToken) ?? new List<TaxDefinition>();
        var taxDefsById = new Dictionary<Guid, TaxDefinition>();
        var taxDefsByCode = new Dictionary<string, TaxDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var td in activeTaxDefinitions)
        {
            taxDefsById[td.Id] = td;
            taxDefsByCode[td.Code] = td;
        }

        var defaultCompanyTaxGroup = await _taxGroupRepository.GetDefaultByCompanyIdAsync(invoice.CompanyId, cancellationToken);
        var taxGroupCache = new Dictionary<Guid, TaxGroup?>();
        var productCache = new Dictionary<Guid, Product?>();
        var detailedTaxDefCache = new Dictionary<Guid, TaxDefinition>();

        // ── 3. Per-Line Processing ────────────────────────────────────
        foreach (var line in invoice.Lines)
        {
            // ── Discount Phase ────────────────────────────────────────
            // TODO: inject real candidates from DiscountGroup/Campaign/PriceList resolvers
            var emptyCandidates = Enumerable.Empty<DiscountCandidate>();
            var resolvedDiscount = _discountResolver.Resolve(
                emptyCandidates,
                line.SubTotal,
                invoice.StackingMode);

            var discountBreakdowns = resolvedDiscount.Allocations
                .Select(a => LineDiscountBreakdown.Create(
                    line.Id,
                    a.Candidate.Source,
                    a.Candidate.Type,
                    a.Candidate.Value,
                    a.Amount))
                .ToList();
            line.SetDiscountBreakdown(discountBreakdowns);

            // ── Tax Phase ─────────────────────────────────────────────
            var resolvedTaxSetup = await ResolveLineTaxEngineAsync(
                line,
                defaultCompanyTaxGroup,
                taxDefsById,
                taxDefsByCode,
                taxGroupCache,
                productCache,
                detailedTaxDefCache,
                cancellationToken);

            List<LineTaxBreakdown> taxBreakdowns;
            if (resolvedTaxSetup is null)
            {
                taxBreakdowns = new List<LineTaxBreakdown>();
            }
            else
            {
                var taxBase = invoice.TaxOrderSetting == TaxOrderSetting.AfterDiscount
                    ? line.NetAfterDiscount
                    : line.SubTotal;

                var taxResults = resolvedTaxSetup.Value.Engine.CalculateTaxes(taxBase);

                taxBreakdowns = taxResults
                    .Select(kvp =>
                    {
                        var meta = resolvedTaxSetup.Value.Metadata[kvp.Key];
                        return LineTaxBreakdown.Create(
                            line.Id,
                            meta.Id,
                            meta.Code,
                            meta.Name,
                            meta.Rate,
                            kvp.Value,
                            meta.IsWithholding,
                            meta.CalculationMethod,
                            taxBase);
                    })
                    .ToList();
            }

            line.SetTaxBreakdown(taxBreakdowns);

            // Tell EF explicitly that these breakdowns are new
            await _invoiceRepository.AddBreakdownsAsync(taxBreakdowns, discountBreakdowns, cancellationToken);
        }

        // ── 4-7. Atomic Sequence Generation, Posting & Persistence ────
        await _unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var sequenceNumber = await _sequenceEngine.NextAsync(
                prefix: "INV",
                companyId: invoice.CompanyId,
                date: invoice.InvoiceDate,
                ct: cancellationToken);

            var pipelineSnapshot = System.Text.Json.JsonSerializer.Serialize(new
            {
                TaxOrderSetting = invoice.TaxOrderSetting.ToString(),
                StackingMode = invoice.StackingMode.ToString(),
                PostedAt = DateTime.UtcNow
            });

            var postResult = invoice.Post(sequenceNumber, pipelineSnapshot);
            if (postResult.IsFailure)
            {
                await _unitOfWork.RollbackTransactionAsync(cancellationToken);
                return Result.Failure<PostInvoiceResult>(postResult.Error);
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await _unitOfWork.CommitTransactionAsync(cancellationToken);
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync(cancellationToken);
            throw;
        }

        return Result.Success(new PostInvoiceResult(
            invoice.Id,
            invoice.SequenceNumber!,
            invoice.GrandTotal,
            invoice.Status.ToString()));
    }

    private async Task<(TaxCalculationEngine Engine, Dictionary<TaxTypeEnum, TaxSnapshotMeta> Metadata)?> ResolveLineTaxEngineAsync(
        InvoiceLine line,
        TaxGroup? defaultCompanyTaxGroup,
        Dictionary<Guid, TaxDefinition> taxDefsById,
        Dictionary<string, TaxDefinition> taxDefsByCode,
        Dictionary<Guid, TaxGroup?> taxGroupCache,
        Dictionary<Guid, Product?> productCache,
        Dictionary<Guid, TaxDefinition> detailedTaxDefCache,
        CancellationToken cancellationToken)
    {
        Product? product = null;
        if (!line.TaxGroupId.HasValue)
        {
            product = await GetProductAsync(line.ItemId, productCache, cancellationToken);
            if (product is { IsTaxExempt: true })
                return null;
        }

        var effectiveTaxGroupId = line.TaxGroupId ?? product?.TaxGroupId ?? defaultCompanyTaxGroup?.Id;
        if (effectiveTaxGroupId.HasValue)
        {
            var taxGroup = await GetTaxGroupAsync(effectiveTaxGroupId.Value, defaultCompanyTaxGroup, taxGroupCache, cancellationToken);
            if (taxGroup is { IsActive: true } && taxGroup.Items.Count > 0)
            {
                var builder = new TaxCalculationEngineBuilder();
                var metadata = new Dictionary<TaxTypeEnum, TaxSnapshotMeta>();

                foreach (var item in taxGroup.Items)
                {
                    if (!taxDefsById.TryGetValue(item.TaxDefinitionId, out var taxDef))
                        continue;

                    if (taxDef.AppliesTo == TaxAppliesTo.InvoiceLevel)
                        continue;

                    if (!Enum.TryParse<TaxTypeEnum>(taxDef.Code, ignoreCase: true, out var taxCodeEnum))
                        continue;

                    var hydratedDef = await GetTaxDefinitionWithDependenciesAsync(taxDef, detailedTaxDefCache, cancellationToken);
                    var dependencies = hydratedDef.Dependencies
                        .Select(dep => taxDefsById.TryGetValue(dep.DependsOnTaxId, out var depDef) &&
                                       Enum.TryParse<TaxTypeEnum>(depDef.Code, ignoreCase: true, out var depEnum)
                            ? (TaxTypeEnum?)depEnum
                            : null)
                        .Where(dep => dep.HasValue)
                        .Select(dep => dep!.Value)
                        .ToList();

                    decimal effectiveRate = item.OverrideRate ?? hydratedDef.Rate;
                    ITaxCalculationStrategy strategy = hydratedDef.CalculationMethod == TaxCalculationMethod.FixedAmount
                        ? new FixedTaxStrategy(taxCodeEnum, effectiveRate, hydratedDef.IsWithholding)
                        : new RatioTaxStrategy(taxCodeEnum, effectiveRate, dependencies, hydratedDef.IsWithholding);

                    builder.WithStrategy(strategy);
                    metadata[taxCodeEnum] = new TaxSnapshotMeta(
                        hydratedDef.Id,
                        hydratedDef.Code,
                        hydratedDef.NameEn,
                        effectiveRate,
                        hydratedDef.IsWithholding,
                        hydratedDef.CalculationMethod.ToString());
                }

                if (metadata.Count > 0)
                    return (builder.Build(), metadata);
            }
        }

        // Fallback tier 1: active V009 TaxDefinition from repository
        if (!taxDefsByCode.TryGetValue("V009", out var v009Def))
        {
            var byCode = await _taxDefinitionRepository.GetByCodeAsync("V009", cancellationToken);
            if (byCode is { IsActive: true })
                v009Def = byCode;
        }

        if (v009Def is not null)
        {
            ITaxCalculationStrategy v009Strategy = v009Def.CalculationMethod == TaxCalculationMethod.FixedAmount
                ? new FixedTaxStrategy(TaxTypeEnum.V009, v009Def.Rate, v009Def.IsWithholding)
                : new RatioTaxStrategy(TaxTypeEnum.V009, v009Def.Rate, null, v009Def.IsWithholding);

            var engine = new TaxCalculationEngineBuilder()
                .WithStrategy(v009Strategy)
                .Build();
            var metadata = new Dictionary<TaxTypeEnum, TaxSnapshotMeta>
            {
                [TaxTypeEnum.V009] = new TaxSnapshotMeta(
                    v009Def.Id,
                    v009Def.Code,
                    v009Def.NameEn,
                    v009Def.Rate,
                    v009Def.IsWithholding,
                    v009Def.CalculationMethod.ToString())
            };
            return (engine, metadata);
        }

        // Fallback tier 2: hardcoded Egyptian VAT 14% when DB has no V009 row
        var fallbackEngine = new TaxCalculationEngineBuilder()
            .WithStrategy(TaxStrategyFactory.CreateRatioStrategy(TaxTypeEnum.V009, 0.14m))
            .Build();
        var fallbackMetadata = new Dictionary<TaxTypeEnum, TaxSnapshotMeta>
        {
            [TaxTypeEnum.V009] = new TaxSnapshotMeta(
                Guid.Empty,
                "V009",
                "Value Added Tax",
                0.14m,
                false,
                nameof(TaxCalculationMethod.Percentage))
        };
        return (fallbackEngine, fallbackMetadata);
    }

    private async Task<Product?> GetProductAsync(
        Guid itemId,
        Dictionary<Guid, Product?> cache,
        CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(itemId, out var cached))
            return cached;

        var product = await _productRepository.GetByIdAsync(itemId, cancellationToken);
        cache[itemId] = product;
        return product;
    }

    private async Task<TaxGroup?> GetTaxGroupAsync(
        Guid taxGroupId,
        TaxGroup? defaultCompanyTaxGroup,
        Dictionary<Guid, TaxGroup?> cache,
        CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(taxGroupId, out var cached))
            return cached;

        var taxGroup = await _taxGroupRepository.GetWithItemsAsync(taxGroupId, cancellationToken);
        if (taxGroup is null && defaultCompanyTaxGroup is not null && defaultCompanyTaxGroup.Id == taxGroupId)
            taxGroup = defaultCompanyTaxGroup;

        cache[taxGroupId] = taxGroup;
        return taxGroup;
    }

    private async Task<TaxDefinition> GetTaxDefinitionWithDependenciesAsync(
        TaxDefinition taxDef,
        Dictionary<Guid, TaxDefinition> cache,
        CancellationToken cancellationToken)
    {
        if (taxDef.Dependencies.Count > 0)
            return taxDef;

        if (cache.TryGetValue(taxDef.Id, out var cached))
            return cached;

        var detailed = await _taxDefinitionRepository.GetWithDependenciesAsync(taxDef.Id, cancellationToken);
        var resolved = detailed ?? taxDef;
        cache[taxDef.Id] = resolved;
        return resolved;
    }

    private readonly record struct TaxSnapshotMeta(
        Guid Id,
        string Code,
        string Name,
        decimal Rate,
        bool IsWithholding,
        string CalculationMethod);
}
