using DomainDrivenERP.Application.Features.Coas.Commands.CreateFirstLevelCoa;
using DomainDrivenERP.Domain.Abstractions.Persistence.Data;
using DomainDrivenERP.Domain.Abstractions.Persistence.Repositories;
using DomainDrivenERP.Domain.Entities.COAs;
using DomainDrivenERP.Domain.Enums;
using FluentAssertions;
using Moq;

namespace DomainDrivenERP.Application.UnitTests.Features.Coas.Commands.CreateFirstLevelCoa;

public class CreateFirstLevelCoaCommandHandlerTests
{
    private readonly Mock<ICoaRepository> _coaRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private CreateFirstLevelCoaCommandHandler CreateHandler()
        => new(_coaRepoMock.Object, _unitOfWorkMock.Object);

    [Fact]
    public async Task Handle_WhenCoaAlreadyExists_ReturnsFailureAndDoesNotCreateOrSave()
    {
        _coaRepoMock
            .Setup(r => r.IsCoaExist("Assets", 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var command = new CreateFirstLevelCoaCommand("Assets", ChartOfAccountsType.Assets, Guid.NewGuid());

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Accounts.CreateFirstLevelCoa");
        _coaRepoMock.Verify(r => r.CreateCoa(It.IsAny<Accounts>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenCoaDoesNotExist_SetsCompanyIdAndPersists()
    {
        var companyId = Guid.NewGuid();
        _coaRepoMock
            .Setup(r => r.IsCoaExist("Assets", 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _coaRepoMock
            .Setup(r => r.GetLastHeadCodeInLevelOne(It.IsAny<CancellationToken>()))
            .ReturnsAsync("0");

        Accounts? savedAccount = null;
        _coaRepoMock
            .Setup(r => r.CreateCoa(It.IsAny<Accounts>(), It.IsAny<CancellationToken>()))
            .Callback<Accounts, CancellationToken>((a, _) => savedAccount = a)
            .Returns(Task.CompletedTask);

        var command = new CreateFirstLevelCoaCommand("Assets", ChartOfAccountsType.Assets, companyId);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.CompanyId.Should().Be(companyId);
        result.Value.HeadCode.Should().Be("1");
        savedAccount.Should().NotBeNull();
        savedAccount!.CompanyId.Should().Be(companyId);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
