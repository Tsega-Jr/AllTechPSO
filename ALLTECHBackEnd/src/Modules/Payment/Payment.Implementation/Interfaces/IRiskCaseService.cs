using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Interfaces;

public interface IRiskCaseService
{
    Task<PagedResult<RiskCaseDto>> GetMerchantCasesAsync(
        Guid merchantId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<RiskCaseDto> GetCaseByIdAsync(
        Guid caseId,
        Guid merchantId,
        CancellationToken cancellationToken = default);

    Task<RiskEvidenceDto> SubmitEvidenceAsync(
        Guid caseId,
        Guid merchantId,
        IFormFile file,
        CancellationToken cancellationToken = default);
}
