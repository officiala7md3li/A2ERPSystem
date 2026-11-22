using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DomainDrivenERP.Domain.Dtos;
using FluentValidation;

namespace DomainDrivenERP.Application.Features.Journals.Commands.CreateJournal;
public class TransactionDtoValidator : AbstractValidator<TransactionDto>
{
    public TransactionDtoValidator()
    {
        RuleFor(transaction => transaction.Debit)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Debit cannot be negative.");

        RuleFor(transaction => transaction.Credit)
            .GreaterThanOrEqualTo(0)
            .WithMessage("Credit cannot be negative.");

        RuleFor(transaction => transaction)
            .Must(transaction => transaction.Debit > 0 || transaction.Credit > 0)
            .WithMessage("Each transaction must have a positive debit or credit.");
    }
}
