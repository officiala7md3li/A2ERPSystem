using DomainDrivenERP.Application;
using DomainDrivenERP.Domain.Abstractions.Persistence.Data;
using DomainDrivenERP.Domain.Abstractions.Persistence.Repositories;
using DomainDrivenERP.Persistence;
using DomainDrivenERP.Persistence.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;

namespace DomainDrivenERP.Application.UnitTests.Persistence;

public class PersistenceDependenciesTests
{
    private sealed class InMemoryTestConfiguration : IConfigurationSection
    {
        private readonly Dictionary<string, string?> _values;
        private readonly string _prefix;

        public InMemoryTestConfiguration(Dictionary<string, string?> values, string prefix = "")
        {
            _values = values;
            _prefix = prefix;
        }

        public string? this[string key]
        {
            get => _values.TryGetValue(Combine(key), out var val) ? val : null;
            set => _values[Combine(key)] = value;
        }

        public string Key => _prefix.Contains(':') ? _prefix.Split(':')[^1] : _prefix;
        public string Path => _prefix;
        public string? Value
        {
            get => _values.TryGetValue(_prefix, out var val) ? val : null;
            set => _values[_prefix] = value;
        }

        public IEnumerable<IConfigurationSection> GetChildren() => Array.Empty<IConfigurationSection>();
        public IChangeToken GetReloadToken() => new CancellationChangeToken(CancellationToken.None);
        public IConfigurationSection GetSection(string key) => new InMemoryTestConfiguration(_values, Combine(key));

        private string Combine(string key) => string.IsNullOrEmpty(_prefix) ? key : $"{_prefix}:{key}";
    }

    private static ServiceCollection CreateConfiguredServices()
    {
        IConfiguration configuration = new InMemoryTestConfiguration(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SqlServer"] = "Server=(localdb)\\mssqllocaldb;Database=A2ErpDiTest;Trusted_Connection=True;",
            ["Caching:EnableCaching"] = "false"
        });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationDependencies();
        services.AddPersistenceDependencies(configuration);
        return services;
    }

    // ─────────────────────────────────────────────────────────────
    // D9 — No duplicate repository registrations in DI
    // ─────────────────────────────────────────────────────────────

    [Fact]
    public void AddPersistenceDependencies_RegistersSingleSpecificationImplementationPerRepository()
    {
        ServiceCollection services = CreateConfiguredServices();

        services.Where(d => d.ServiceType == typeof(ICustomerRespository))
            .Should().ContainSingle()
            .Which.ImplementationType!.Name.Should().Be("CustomerSpecificationRepository");

        services.Where(d => d.ServiceType == typeof(IInvoiceRepository))
            .Should().ContainSingle()
            .Which.ImplementationType!.Name.Should().Be("InvoicesSpecificationRepository");

        services.Where(d => d.ServiceType == typeof(ICoaRepository))
            .Should().ContainSingle()
            .Which.ImplementationType!.Name.Should().Be("CoaSpecificationRepository");

        services.Where(d => d.ServiceType == typeof(IJournalRepository))
            .Should().ContainSingle()
            .Which.ImplementationType!.Name.Should().Be("JournalSpecificationRepository");

        services.Where(d => d.ServiceType == typeof(ITransactionRepository))
            .Should().ContainSingle()
            .Which.ImplementationType!.Name.Should().Be("TransactionSpecificationRepository");

        services.Where(d => d.ServiceType == typeof(ITaxGroupRepository))
            .Should().ContainSingle()
            .Which.ImplementationType!.Name.Should().Be("TaxGroupRepository");

        services.Where(d => d.ServiceType == typeof(IUnitOfWork))
            .Should().ContainSingle()
            .Which.ImplementationType.Should().Be(typeof(UnitOfWork));
    }

    // ─────────────────────────────────────────────────────────────
    // D10 — DbContextOptions resolves cleanly with no null interceptors
    // ─────────────────────────────────────────────────────────────

    [Fact]
    public void AddPersistenceDependencies_DbContextOptions_ResolvesWithNoNullInterceptors()
    {
        ServiceCollection services = CreateConfiguredServices();
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        var dbContextOptions = scope.ServiceProvider.GetRequiredService<DbContextOptions<ApplicationDbContext>>();
        var coreOptions = dbContextOptions.FindExtension<CoreOptionsExtension>();

        coreOptions.Should().NotBeNull();
        if (coreOptions!.Interceptors is not null)
        {
            coreOptions.Interceptors.Should().NotContainNulls();
        }
    }

    // ─────────────────────────────────────────────────────────────
    // D8 — UnitOfWork transaction boundary safety when no Tx is active
    // ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task UnitOfWork_CommitAndRollbackWithoutActiveTransaction_DoNotThrow()
    {
        await using var uow = new UnitOfWork(null!, NullLogger<UnitOfWork>.Instance);

        await uow.CommitTransactionAsync();
        await uow.RollbackTransactionAsync();
    }
}
