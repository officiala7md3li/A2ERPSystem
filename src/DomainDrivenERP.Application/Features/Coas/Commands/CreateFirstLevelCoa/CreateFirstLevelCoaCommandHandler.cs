using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DomainDrivenERP.Application.Abstractions.Messaging;
using DomainDrivenERP.Domain.Abstractions.Persistence.Data;
using DomainDrivenERP.Domain.Abstractions.Persistence.Repositories;
using DomainDrivenERP.Domain.Entities.COAs;
using DomainDrivenERP.Domain.Shared.Results;

namespace DomainDrivenERP.Application.Features.Coas.Commands.CreateFirstLevelCoa;
internal class CreateFirstLevelCoaCommandHandler : ICommandHandler<CreateFirstLevelCoaCommand, Accounts>
{
    private readonly ICoaRepository _coaRepository;
    private readonly IUnitOfWork _unitOfWork;

    public CreateFirstLevelCoaCommandHandler(ICoaRepository coaRepository, IUnitOfWork unitOfWork)
    {
        _coaRepository = coaRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<Accounts>> Handle(CreateFirstLevelCoaCommand request, CancellationToken cancellationToken)
    {
        bool isExist = await _coaRepository.IsCoaExist(request.HeadName, 1);
        if (isExist)
        {
            return Result.Failure<Accounts>(new Error("Accounts.CreateFirstLevelCoa", $"Coa Name '{request.HeadName}' already Exist"));
        }
        string lastHeadCodeInLevelOne = await _coaRepository.GetLastHeadCodeInLevelOne() ?? "0";
        int nextHeadCode = int.Parse(lastHeadCodeInLevelOne) + 1;
        string nextHeadCodeString = nextHeadCode.ToString();
        Result<Accounts> coaResult = Accounts.Create(request.HeadName, nextHeadCodeString, request.Type, companyId: request.CompanyId);
        if (coaResult.IsFailure)
        {
            return Result.Failure<Accounts>(coaResult.Error);
        }
        await _coaRepository.CreateCoa(coaResult.Value);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return coaResult;
    }
}
