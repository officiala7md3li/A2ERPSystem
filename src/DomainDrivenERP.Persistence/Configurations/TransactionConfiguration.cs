using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DomainDrivenERP.Domain.Entities.Transactions;
using DomainDrivenERP.Persistence.Constants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DomainDrivenERP.Persistence.Configurations;
internal sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable(TableNames.Transactions);

        builder.Ignore(c => c.Id);

        builder.HasKey(t => t.TransactionId);

        builder.Property(t => t.Debit)
            .HasColumnType("decimal(18,4)");

        builder.Property(t => t.Credit)
            .HasColumnType("decimal(18,4)");
    }
}
