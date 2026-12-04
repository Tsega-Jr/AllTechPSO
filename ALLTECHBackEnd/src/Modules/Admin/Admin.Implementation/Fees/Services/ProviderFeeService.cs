using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Implementation.Fees.DTOs;
using AllTech.Admin.Implementation.Services;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models.Fees;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Admin.Implementation.Fees.Services;

public interface IProviderFeeService
{
    Task<IReadOnlyList<ProviderFeeScheduleDto>> ListAsync(string? providerCode, string? status, CancellationToken ct);
    Task<ProviderFeeScheduleDto> GetAsync(Guid id, CancellationToken ct);
    Task<ProviderFeeScheduleDto> CreateAsync(CreateProviderFeeScheduleRequest request, Actor actor, CancellationToken ct);
    Task<ProviderFeeScheduleDto> CreateNewVersionAsync(Guid id, Actor actor, CancellationToken ct);
    Task<ProviderFeeRuleDto> AddRuleAsync(Guid id, UpsertProviderFeeRuleRequest request, Actor actor, CancellationToken ct);
    Task<ProviderFeeRuleDto> UpdateRuleAsync(Guid id, Guid ruleId, UpsertProviderFeeRuleRequest request, Actor actor, CancellationToken ct);
    Task DeleteRuleAsync(Guid id, Guid ruleId, Actor actor, CancellationToken ct);
    Task<ApprovalDto> SubmitAsync(Guid id, SubmitFeeVersionRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct);
}

public class ProviderFeeService(
    AdminDbContext db,
    IApprovalService approvals,
    IAdminAuditWriter audit) : IProviderFeeService
{
    public const string ActivateAction = "provider_fee.schedule.activate";

    public async Task<IReadOnlyList<ProviderFeeScheduleDto>> ListAsync(string? providerCode, string? status, CancellationToken ct)
    {
        var q = db.ProviderFeeSchedules.AsNoTracking().Include(s => s.Rules).AsQueryable();
        if (!string.IsNullOrWhiteSpace(providerCode)) q = q.Where(s => s.ProviderCode == providerCode);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(s => s.Status == status);
        var rows = await q.OrderBy(s => s.ProviderCode).ThenByDescending(s => s.VersionNumber).ToListAsync(ct);
        return rows.Select(FeeMapper.ToDto).ToList();
    }

    public async Task<ProviderFeeScheduleDto> GetAsync(Guid id, CancellationToken ct) =>
        FeeMapper.ToDto(await LoadAsync(id, tracking: false, ct));

    public async Task<ProviderFeeScheduleDto> CreateAsync(CreateProviderFeeScheduleRequest request, Actor actor, CancellationToken ct)
    {
        var code = request.ProviderCode.Trim().ToLowerInvariant();
        if (await db.ProviderFeeSchedules.AnyAsync(s => s.ProviderCode == code &&
                (s.Status == FeeStatuses.Draft || s.Status == FeeStatuses.PendingApproval), ct))
            throw new DomainException(409, "provider_fee.draft_exists",
                "This provider already has a draft or pending schedule. Finish it first.");

        var next = (await db.ProviderFeeSchedules.Where(s => s.ProviderCode == code)
            .MaxAsync(s => (int?)s.VersionNumber, ct) ?? 0) + 1;

        var schedule = new ProviderFeeSchedule
        {
            ProviderCode  = code,
            Name          = request.Name.Trim(),
            Currency      = request.Currency.Trim().ToUpperInvariant(),
            VersionNumber = next,
            Status        = FeeStatuses.Draft,
            Notes         = request.Notes?.Trim(),
            CreatedBy     = actor.UserId
        };
        db.ProviderFeeSchedules.Add(schedule);
        audit.Record("provider_fee.schedule.create", actor.UserId, actor.Email, "ProviderFeeSchedule", schedule.Id.ToString(),
            after: new { schedule.ProviderCode, schedule.VersionNumber, schedule.Currency });
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(schedule);
    }

    public async Task<ProviderFeeScheduleDto> CreateNewVersionAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var source = await LoadAsync(id, tracking: false, ct);
        if (await db.ProviderFeeSchedules.AnyAsync(s => s.ProviderCode == source.ProviderCode &&
                (s.Status == FeeStatuses.Draft || s.Status == FeeStatuses.PendingApproval), ct))
            throw new DomainException(409, "provider_fee.draft_exists",
                "This provider already has a draft or pending schedule. Finish it first.");

        var next = await db.ProviderFeeSchedules.Where(s => s.ProviderCode == source.ProviderCode)
            .MaxAsync(s => s.VersionNumber, ct) + 1;

        var copy = new ProviderFeeSchedule
        {
            ProviderCode      = source.ProviderCode,
            Name              = source.Name,
            Currency          = source.Currency,
            VersionNumber     = next,
            BasedOnScheduleId = source.Id,
            Status            = FeeStatuses.Draft,
            Notes             = source.Notes,
            CreatedBy         = actor.UserId
        };
        foreach (var r in source.Rules)
        {
            copy.Rules.Add(new ProviderFeeRule
            {
                PaymentMethod = r.PaymentMethod, TransactionType = r.TransactionType, CalculationType = r.CalculationType,
                PercentageBps = r.PercentageBps, FixedAmountMinor = r.FixedAmountMinor,
                MinFeeMinor = r.MinFeeMinor, MaxFeeMinor = r.MaxFeeMinor
            });
        }

        db.ProviderFeeSchedules.Add(copy);
        audit.Record("provider_fee.schedule.create", actor.UserId, actor.Email, "ProviderFeeSchedule", copy.Id.ToString(),
            after: new { copy.ProviderCode, copy.VersionNumber, basedOn = source.VersionNumber });
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(copy);
    }

    public async Task<ProviderFeeRuleDto> AddRuleAsync(Guid id, UpsertProviderFeeRuleRequest request, Actor actor, CancellationToken ct)
    {
        var schedule = await LoadAsync(id, tracking: true, ct);
        EnsureDraft(schedule);
        var rule = new ProviderFeeRule { ScheduleId = schedule.Id };
        FeeMapper.Apply(rule, request);
        FeeRuleValidator.Validate(rule);
        EnsureUnique(schedule, rule);

        db.ProviderFeeRules.Add(rule);
        Touch(schedule);
        audit.Record("provider_fee.rule.create", actor.UserId, actor.Email, "ProviderFeeRule", rule.Id.ToString(),
            after: FeeMapper.ToDto(rule));
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(rule);
    }

    public async Task<ProviderFeeRuleDto> UpdateRuleAsync(Guid id, Guid ruleId, UpsertProviderFeeRuleRequest request, Actor actor, CancellationToken ct)
    {
        var schedule = await LoadAsync(id, tracking: true, ct);
        EnsureDraft(schedule);
        var rule = schedule.Rules.FirstOrDefault(r => r.Id == ruleId)
            ?? throw new DomainException(404, "provider_fee_rule.not_found", "Rule not found in this schedule.");

        var before = FeeMapper.ToDto(rule);
        FeeMapper.Apply(rule, request);
        FeeRuleValidator.Validate(rule);
        EnsureUnique(schedule, rule);

        rule.UpdatedAtUtc = DateTime.UtcNow;
        Touch(schedule);
        audit.Record("provider_fee.rule.update", actor.UserId, actor.Email, "ProviderFeeRule", rule.Id.ToString(),
            before: before, after: FeeMapper.ToDto(rule));
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(rule);
    }

    public async Task DeleteRuleAsync(Guid id, Guid ruleId, Actor actor, CancellationToken ct)
    {
        var schedule = await LoadAsync(id, tracking: true, ct);
        EnsureDraft(schedule);
        var rule = schedule.Rules.FirstOrDefault(r => r.Id == ruleId)
            ?? throw new DomainException(404, "provider_fee_rule.not_found", "Rule not found in this schedule.");

        schedule.Rules.Remove(rule);
        db.ProviderFeeRules.Remove(rule);
        Touch(schedule);
        audit.Record("provider_fee.rule.delete", actor.UserId, actor.Email, "ProviderFeeRule", rule.Id.ToString(),
            before: FeeMapper.ToDto(rule));
        await db.SaveChangesAsync(ct);
    }

    public async Task<ApprovalDto> SubmitAsync(
        Guid id, SubmitFeeVersionRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct)
    {
        var schedule = await LoadAsync(id, tracking: true, ct);
        EnsureDraft(schedule);
        if (schedule.RowVersion != request.RowVersion)
            throw new DomainException(409, "provider_fee.conflict", "The schedule was changed by someone else. Reload and try again.");
        if (schedule.Rules.Count == 0)
            throw new DomainException(400, "provider_fee.no_rules", "Add at least one cost rule before submitting.");
        foreach (var r in schedule.Rules) FeeRuleValidator.Validate(r);

        var current = await db.ProviderFeeSchedules.AsNoTracking().Include(s => s.Rules)
            .Where(s => s.ProviderCode == schedule.ProviderCode && s.Status == FeeStatuses.Active)
            .FirstOrDefaultAsync(ct);

        var now = DateTime.UtcNow;
        schedule.EffectiveFromUtc = request.EffectiveFromUtc ?? schedule.EffectiveFromUtc;
        schedule.Status           = FeeStatuses.PendingApproval;
        schedule.SubmittedBy      = actor.UserId;
        schedule.SubmittedAtUtc   = now;
        Touch(schedule);

        var proposal = JsonSerializer.Serialize(new
        {
            schedule.ProviderCode, schedule.Name, schedule.Currency, schedule.VersionNumber,
            schedule.EffectiveFromUtc, rules = schedule.Rules.Select(FeeMapper.ToDto)
        }, FeeMapper.Json);
        var currentJson = current is null ? "{}" : JsonSerializer.Serialize(new
        {
            current.ProviderCode, current.Name, current.Currency, current.VersionNumber,
            current.EffectiveFromUtc, rules = current.Rules.Select(FeeMapper.ToDto)
        }, FeeMapper.Json);

        var approval = await approvals.StageAsync(new CreateApprovalRequest(
            ActivateAction, "admin", "ProviderFeeSchedule", schedule.Id, proposal, currentJson,
            request.Reason.Trim(), RiskLevel: "medium", Currency: schedule.Currency), actor, caller, ipAddress, ct);

        schedule.ApprovalRequestId = approval.Id;
        audit.Record("provider_fee.schedule.submit", actor.UserId, actor.Email, "ProviderFeeSchedule", schedule.Id.ToString(),
            request.Reason, approvalId: approval.Id, ipAddress: ipAddress);
        await db.SaveChangesAsync(ct);
        return approvals.ToDto(approval);
    }

    private async Task<ProviderFeeSchedule> LoadAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var q = db.ProviderFeeSchedules.Include(s => s.Rules).AsQueryable();
        if (!tracking) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException(404, "provider_fee.not_found", "Provider fee schedule not found.");
    }

    private static void EnsureDraft(ProviderFeeSchedule s)
    {
        if (s.Status != FeeStatuses.Draft)
            throw new DomainException(409, "provider_fee.immutable",
                $"Schedule v{s.VersionNumber} is {s.Status.Replace('_', ' ')} and cannot be changed. Create a new version instead.");
    }

    private static void EnsureUnique(ProviderFeeSchedule s, ProviderFeeRule rule)
    {
        var clash = s.Rules.Any(r => r.Id != rule.Id && r.TransactionType == rule.TransactionType &&
                                     (r.PaymentMethod ?? "*") == (rule.PaymentMethod ?? "*"));
        if (clash)
            throw new DomainException(409, "provider_fee_rule.conflict",
                "This schedule already has a cost rule for the same transaction type and payment method.");
    }

    private static void Touch(ProviderFeeSchedule s)
    {
        s.UpdatedAtUtc = DateTime.UtcNow;
        s.RowVersion++;
    }
}
