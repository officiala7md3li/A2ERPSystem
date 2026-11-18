using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DomainDrivenERP.Domain.Dtos;
public class TransactionDto
{
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? AccountName { get; set; }
    public string? AccountHeadCode { get; set; }
    public Guid AccountId { get; set; }
}
