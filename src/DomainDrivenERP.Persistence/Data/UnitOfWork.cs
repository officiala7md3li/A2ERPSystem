using DomainDrivenERP.Domain.Abstractions.Persistence.Data;
using DomainDrivenERP.Domain.Primitives;
using DomainDrivenERP.Persistence.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace DomainDrivenERP.Persistence.Data;

// Acting like a Transaction Boundary
public class UnitOfWork : IUnitOfWork, IDisposable, IAsyncDisposable
{
    private readonly ILogger<UnitOfWork> _logger;
    private readonly IDictionary<Type, dynamic> _repositories;
    private readonly ApplicationDbContext _context;
    private IDbContextTransaction? _currentTransaction;
    public UnitOfWork(ApplicationDbContext context, ILogger<UnitOfWork> logger)
    {
        _context = context;
        _logger = logger;
        _repositories = new Dictionary<Type, dynamic>();
    }
    public IBaseRepositoryAsync<T> Repository<T>()
        where T : BaseEntity
    {
        Type entityType = typeof(T);
        if (_repositories.ContainsKey(entityType))
        {
            return _repositories[entityType];
        }

        Type repositoryType = typeof(BaseRepositoryAsync<>);
        object repository = Activator.CreateInstance(repositoryType.MakeGenericType(typeof(T)), _context) ?? throw new NullReferenceException("Repository object is null");

        _repositories.Add(entityType, repository);
        return (IBaseRepositoryAsync<T>)repository;
    }

    // UnitOfWork Pattern & Move Outbox Interceptor and Auditable Interceptor inside UnitOfWork
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {

        // Move The Logic From Interceptors To UnitOfWork SaveChangesAsync
        ConvertDomainEventsToOutboxMessages();
        UpdateAuditableEntities();
        await _context.SaveChangesAsync(cancellationToken);

    }

    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (_currentTransaction is not null)
        {
            return;
        }

        _currentTransaction = await _context.Database.BeginTransactionAsync(cancellationToken);
    }

    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (_currentTransaction is null)
        {
            return;
        }

        try
        {
            await _currentTransaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await RollbackTransactionAsync(cancellationToken);
            throw;
        }
        finally
        {
            await DisposeCurrentTransactionAsync();
        }
    }

    public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (_currentTransaction is null)
        {
            return;
        }

        try
        {
            await _currentTransaction.RollbackAsync(cancellationToken);
        }
        finally
        {
            await DisposeCurrentTransactionAsync();
        }
    }

    private async Task DisposeCurrentTransactionAsync()
    {
        if (_currentTransaction is not null)
        {
            await _currentTransaction.DisposeAsync();
            _currentTransaction = null;
        }
    }

    public void Dispose()
    {
        _currentTransaction?.Dispose();
        _currentTransaction = null;
    }

    public async ValueTask DisposeAsync()
    {
        await DisposeCurrentTransactionAsync();
    }

    private void ConvertDomainEventsToOutboxMessages()
    {
        var outboxMessages = _context.ChangeTracker
         .Entries<AggregateRoot>()
         .Select(x => x.Entity)
         .SelectMany(aggregateRoot =>
         {
             IReadOnlyCollection<IDomainEvent> domainEvents = aggregateRoot.GetDomainEvents();

             aggregateRoot.ClearDomainEvents();

             return domainEvents;
         })
         .Select(domainEvent => new OutboxMessage
         {
             Id = Guid.NewGuid(),
             OccurredOnUtc = DateTime.UtcNow,
             Type = domainEvent.GetType().Name,
             Content = JsonConvert.SerializeObject(
                 domainEvent,
                 new JsonSerializerSettings
                 {
                     TypeNameHandling = TypeNameHandling.All
                 })
         })
         .ToList();

        _context.Set<OutboxMessage>().AddRange(outboxMessages);
    }
    private void UpdateAuditableEntities()
    {
        IEnumerable<EntityEntry<IAuditableEntity>> entries =
         _context
             .ChangeTracker
             .Entries<IAuditableEntity>();

        foreach (EntityEntry<IAuditableEntity> entityEntry in entries)
        {
            if (entityEntry.State == EntityState.Added)
            {
                entityEntry.Property(a => a.CreatedOnUtc).CurrentValue = DateTime.UtcNow;
            }

            if (entityEntry.State == EntityState.Modified)
            {
                entityEntry.Property(a => a.ModifiedOnUtc).CurrentValue = DateTime.UtcNow;
            }
        }
    }
}
