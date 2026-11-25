using DomainDrivenERP.Domain.Abstractions.Persistence.Repositories;
using DomainDrivenERP.Domain.Entities.TaxGroups;
using DomainDrivenERP.Persistence.Data;
using Microsoft.EntityFrameworkCore;

namespace DomainDrivenERP.Persistence.Repositories.TaxGroups;

internal class TaxGroupRepository : ITaxGroupRepository
{
    private readonly ApplicationDbContext _context;

    public TaxGroupRepository(ApplicationDbContext context) => _context = context;

    public async Task<TaxGroup?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => await _context.TaxGroups.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public async Task<TaxGroup?> GetWithItemsAsync(Guid id, CancellationToken cancellationToken = default)
        => await _context.TaxGroups
            .Include(g => g.Items)
            .FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public async Task<TaxGroup?> GetDefaultByCompanyIdAsync(Guid companyId, CancellationToken cancellationToken = default)
        => await _context.TaxGroups
            .Include(g => g.Items)
            .FirstOrDefaultAsync(g => g.CompanyId == companyId && g.IsDefault && g.IsActive, cancellationToken);

    public async Task<List<TaxGroup>> GetByCompanyIdAsync(Guid companyId, CancellationToken cancellationToken = default)
        => await _context.TaxGroups
            .Include(g => g.Items)
            .Where(g => g.CompanyId == companyId)
            .OrderBy(g => g.NameEn)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(TaxGroup taxGroup)
        => await _context.TaxGroups.AddAsync(taxGroup);

    public Task Update(TaxGroup taxGroup)
    {
        _context.TaxGroups.Update(taxGroup);
        return Task.CompletedTask;
    }
}
