using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DomainDrivenERP.Domain.Entities.COAs;
using DomainDrivenERP.Persistence.Constants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DomainDrivenERP.Persistence.Configurations;
internal sealed class COAConfiguration : IEntityTypeConfiguration<Accounts>
{
    public void Configure(EntityTypeBuilder<Accounts> builder)
    {
        builder.ToTable(TableNames.Accounts);

        builder.HasKey(c => c.Id);

        builder.Property(c => c.CompanyId)
            .IsRequired();

        builder.HasIndex(c => c.CompanyId);

        builder.HasIndex(c => new { c.CompanyId, c.HeadCode })
            .IsUnique();

        builder.Property(c => c.HeadCode)
            .IsRequired();

        builder.Property(c => c.HeadName)
            .IsRequired();

        builder.HasMany(c => c.ChildAccounts)
            .WithOne(c => c.ParentAccount)
            .HasForeignKey(c => c.ParentAccountId)
            .IsRequired(false);

        builder.HasMany(c => c.Transactions)
            .WithOne(t => t.COA)
            .HasForeignKey(t => t.COAId)
            .IsRequired(false);
    }
}
