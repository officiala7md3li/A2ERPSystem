using System.Reflection;
using DomainDrivenERP.Domain.Entities.COAs;
using DomainDrivenERP.Domain.Entities.Invoices;
using DomainDrivenERP.Domain.Entities.Journals;
using DomainDrivenERP.Domain.Entities.Products;
using DomainDrivenERP.Domain.Entities.Transactions;
using DomainDrivenERP.Domain.Entities.UnitOfMeasures;
using DomainDrivenERP.Persistence.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace DomainDrivenERP.Application.UnitTests.Persistence;

public class EfModelAndMigrationTests
{
    private sealed class SqlServerModelInspectionDbContext : DbContext
    {
        public SqlServerModelInspectionDbContext(DbContextOptions<SqlServerModelInspectionDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            foreach (var prop in typeof(ApplicationDbContext).GetProperties()
                .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>)))
            {
                modelBuilder.Entity(prop.PropertyType.GetGenericArguments()[0]);
            }

            modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
        }
    }

    private static SqlServerModelInspectionDbContext CreateInspectionContext()
    {
        var options = new DbContextOptionsBuilder<SqlServerModelInspectionDbContext>()
            .UseSqlServer("Server=.;Database=DummySchemaCheck;Trusted_Connection=True;")
            .Options;

        return new SqlServerModelInspectionDbContext(options);
    }

    [Fact]
    public void Snapshot_And_LatestMigrationTargetModel_HaveZeroSchemaDifferences_FromApplicationDbContext()
    {
        using var context = CreateInspectionContext();

        var modelRuntimeInitializer = context.GetService<IModelRuntimeInitializer>();
        var differ = context.GetService<IMigrationsModelDiffer>();
        var validationLogger = context.GetService<IDiagnosticsLogger<DbLoggerCategory.Model.Validation>>();
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;

        var persistenceAssembly = typeof(ApplicationDbContext).Assembly;

        var snapshotType = persistenceAssembly.GetTypes()
            .Single(t => typeof(ModelSnapshot).IsAssignableFrom(t) &&
                         t.GetCustomAttribute<DbContextAttribute>()?.ContextType == typeof(ApplicationDbContext));
        var snapshot = (ModelSnapshot)Activator.CreateInstance(snapshotType)!;

        var snapshotModel = modelRuntimeInitializer.Initialize(
            snapshot.Model,
            designTime: true,
            validationLogger);

        var snapshotDiffs = differ.GetDifferences(
            snapshotModel.GetRelationalModel(),
            designTimeModel.GetRelationalModel());

        // CategoryConfiguration uses DateTime.UtcNow in HasData (and Designer.cs may differ in pre-existing Languages seed encoding)
        snapshotDiffs.Where(op => op is not UpdateDataOperation).Should().BeEmpty();
        snapshotDiffs.OfType<UpdateDataOperation>()
            .Should().OnlyContain(op => op.Table == "Categories" || op.Table == "Languages");

        var migrationTypes = persistenceAssembly.GetTypes()
            .Where(t => typeof(Migration).IsAssignableFrom(t) &&
                        !t.IsAbstract &&
                        t.GetCustomAttribute<DbContextAttribute>()?.ContextType == typeof(ApplicationDbContext))
            .Select(t => (Type: t, Id: t.GetCustomAttribute<MigrationAttribute>()!.Id))
            .OrderBy(x => x.Id, StringComparer.Ordinal)
            .ToList();

        migrationTypes.Should().NotBeEmpty();
        migrationTypes.Last().Id.Should().Contain("Phase4_AccountingCompanyId_ProductUomFk_DecimalTransactions");

        var latestMigration = (Migration)Activator.CreateInstance(migrationTypes.Last().Type)!;
        var latestMigrationModel = modelRuntimeInitializer.Initialize(
            latestMigration.TargetModel,
            designTime: true,
            validationLogger);

        var migrationDiffs = differ.GetDifferences(
            latestMigrationModel.GetRelationalModel(),
            designTimeModel.GetRelationalModel());

        migrationDiffs.Where(op => op is not UpdateDataOperation).Should().BeEmpty();
        migrationDiffs.OfType<UpdateDataOperation>()
            .Should().OnlyContain(op => op.Table == "Categories" || op.Table == "Languages");
    }

    [Fact]
    public void ApplicationDbContext_Model_HasExpectedPhase4SchemaConfigurations()
    {
        using var context = CreateInspectionContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        // 1. Accounts: CompanyId + composite unique index (CompanyId, HeadCode), no global HeadCode unique index
        var accountsType = model.FindEntityType(typeof(Accounts))!;
        accountsType.FindProperty(nameof(Accounts.CompanyId)).Should().NotBeNull();
        accountsType.GetIndexes().Should().Contain(i =>
            i.IsUnique &&
            i.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(Accounts.CompanyId), nameof(Accounts.HeadCode) }));
        accountsType.GetIndexes().Should().NotContain(i =>
            i.IsUnique &&
            i.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(Accounts.HeadCode) }));

        // 2. Journal: CompanyId, SourceDocumentType(100), SourceDocumentId + indexes
        var journalType = model.FindEntityType(typeof(Journal))!;
        journalType.FindProperty(nameof(Journal.CompanyId)).Should().NotBeNull();
        journalType.FindProperty(nameof(Journal.SourceDocumentType))!.GetMaxLength().Should().Be(100);
        journalType.FindProperty(nameof(Journal.SourceDocumentId)).Should().NotBeNull();
        journalType.GetIndexes().Should().Contain(i =>
            i.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(Journal.CompanyId) }));
        journalType.GetIndexes().Should().Contain(i =>
            i.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(Journal.SourceDocumentType), nameof(Journal.SourceDocumentId) }));

        // 3. Transaction: Debit & Credit configured as decimal(18,4)
        var transactionType = model.FindEntityType(typeof(Transaction))!;
        transactionType.FindProperty(nameof(Transaction.Debit))!.GetColumnType().Should().Be("decimal(18,4)");
        transactionType.FindProperty(nameof(Transaction.Credit))!.GetColumnType().Should().Be("decimal(18,4)");

        // 4. Product: FK to UnitOfMeasure with Restrict
        var productType = model.FindEntityType(typeof(Product))!;
        productType.GetForeignKeys().Should().Contain(fk =>
            fk.PrincipalEntityType.ClrType == typeof(UnitOfMeasure) &&
            fk.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(Product.UnitOfMeasureId) }) &&
            fk.DeleteBehavior == DeleteBehavior.Restrict);

        // 5. LineTaxBreakdown: CalculationMethod & BaseAmount
        var taxBreakdownType = model.FindEntityType(typeof(LineTaxBreakdown))!;
        var calcMethodProp = taxBreakdownType.FindProperty(nameof(LineTaxBreakdown.CalculationMethod))!;
        calcMethodProp.GetMaxLength().Should().Be(20);
        calcMethodProp.GetDefaultValue().Should().Be("Percentage");

        var baseAmountProp = taxBreakdownType.FindProperty(nameof(LineTaxBreakdown.BaseAmount))!;
        baseAmountProp.GetColumnType().Should().Be("decimal(18,4)");
        baseAmountProp.GetDefaultValue().Should().Be(0m);
    }
}
