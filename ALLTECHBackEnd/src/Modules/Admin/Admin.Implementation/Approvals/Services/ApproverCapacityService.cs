using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.HttpClients;

namespace AllTech.Admin.Implementation.Approvals.Services;

public interface IApproverCapacityService
{
    /// <summary>
    /// Checks a proposed policy against Identity's live directory: both codes must exist, and
    /// requesters must be able to collect enough eligible approvers. Reads Identity with the
    /// caller's token (needs permissions.view, roles.view and users.view).
    /// </summary>
    Task<ApproverCapacityDto> CheckAsync(
        string proposerPermission,
        string approverPermission,
        int requiredApprovals,
        bool forbiddenSameRole,
        long? amountThresholdMinor,
        string? authorizationHeader,
        CancellationToken ct);
}

public sealed class ApproverCapacityService(IIdentityAccessClient identity) : IApproverCapacityService
{
    private const string ForbiddenMessage =
        "Checking who can approve needs the permissions.view, roles.view and users.view permissions.";
    private const string UnverifiedMessage =
        "Identity could not be reached, so the number of possible approvers could not be checked. Try again shortly.";

    public async Task<ApproverCapacityDto> CheckAsync(
        string proposerPermission,
        string approverPermission,
        int requiredApprovals,
        bool forbiddenSameRole,
        long? amountThresholdMinor,
        string? authorizationHeader,
        CancellationToken ct)
    {
        var proposerCode = proposerPermission?.Trim() ?? "";
        var approverCode = approverPermission?.Trim() ?? "";
        var required = Math.Max(1, requiredApprovals);

        if (string.IsNullOrWhiteSpace(authorizationHeader))
            return Result(ApproverCapacityDto.Forbidden, required, ForbiddenMessage);

        // 1. Both codes must exist in Identity's catalog.
        var permissions = await identity.GetPermissionsAsync(authorizationHeader, ct);
        if (!permissions.IsOk) return FromFailure(permissions.Status, required);

        var byCode = permissions.Data!
            .GroupBy(p => p.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        var unknown = new[] { ("Who can request", proposerCode), ("Who can approve", approverCode) }
            .Where(x => !byCode.ContainsKey(x.Item2))
            .Select(x => $"{x.Item1}: '{x.Item2}' is not in Identity's permission catalog, so nobody can hold it.")
            .ToList();
        if (unknown.Count > 0)
            return new ApproverCapacityDto(ApproverCapacityDto.UnknownPermission, 0, 0, 0, required, unknown);

        // 2. Roles that grant each permission.
        var roles = await identity.GetRolesAsync(authorizationHeader, ct);
        if (!roles.IsOk) return FromFailure(roles.Status, required);

        var roleNames = roles.Data!.ToDictionary(r => r.Id, r => r.Name);
        var proposerRoleIds = RolesGranting(roles.Data!, byCode[proposerCode]);
        var approverRoleIds = RolesGranting(roles.Data!, byCode[approverCode]);

        // 3. Active users in those roles (each with all of their role IDs).
        var usersByRole = new Dictionary<Guid, IReadOnlyList<IdentityUser>>();
        foreach (var roleId in proposerRoleIds.Union(approverRoleIds))
        {
            var users = await identity.GetActiveUsersInRoleAsync(roleId, authorizationHeader, ct);
            if (!users.IsOk) return FromFailure(users.Status, required);
            usersByRole[roleId] = users.Data!;
        }

        var approvers = DistinctUsers(approverRoleIds, usersByRole);
        var requesters = DistinctUsers(proposerRoleIds, usersByRole);

        // 4. Eligible approvers per requester: never the requester, and with no shared role when required.
        int EligibleFor(IdentityUser requester) => approvers.Count(a =>
            a.Id != requester.Id &&
            (!forbiddenSameRole || !a.RoleIds.Intersect(requester.RoleIds).Any()));

        var eligible = requesters.Select(r => (User: r, Count: EligibleFor(r))).ToList();
        // With no requesters, measure against an outsider who shares no role with anyone.
        var minEligible = eligible.Count > 0 ? eligible.Min(e => e.Count) : approvers.Count;
        var maxEligible = eligible.Count > 0 ? eligible.Max(e => e.Count) : approvers.Count;

        var messages = new List<string>();
        var verdict = ApproverCapacityDto.Ok;
        var differentRole = forbiddenSameRole ? " with a different role from the requester" : "";

        if (requesters.Count == 0)
        {
            verdict = ApproverCapacityDto.Warning;
            messages.Add($"No active staff member holds '{proposerCode}', so nobody can request this action yet.");
        }

        // 5a. Base requirement.
        if (required > 0)
        {
            if (maxEligible < required)
            {
                verdict = ApproverCapacityDto.Blocked;
                messages.Insert(0, approvers.Count == 0
                    ? $"No active staff member holds '{approverCode}', so no request could ever be approved."
                    : $"{required} approval{Plural(required)} needed, but at most {maxEligible} active staff member{Plural(maxEligible)} " +
                      $"holding '{approverCode}'{differentRole} could approve any request.");
            }
            else
            {
                foreach (var line in ShortGroups(eligible, required, roleNames))
                {
                    verdict = ApproverCapacityDto.Warning;
                    messages.Add(line);
                }
            }
        }

        // 5b. Above the amount threshold one more person is needed (same rule as ApprovalService.CreateAsync).
        if (amountThresholdMinor is not null && verdict != ApproverCapacityDto.Blocked)
        {
            var above = required == 0 ? 1 : Math.Max(required, 2);
            if (above > required && minEligible < above)
            {
                verdict = ApproverCapacityDto.Warning;
                var stuck = eligible.Count(e => e.Count < above);
                messages.Add(eligible.Count == 0 || stuck == eligible.Count
                    ? $"Above the amount threshold {above} approvals are needed, but no requester has more than {maxEligible} eligible approver{Plural(maxEligible)}. Requests above the threshold would expire unapproved."
                    : $"Above the amount threshold {above} approvals are needed; {stuck} requester{Plural(stuck)} would not have enough eligible approvers.");
            }
        }

        return new ApproverCapacityDto(verdict, requesters.Count, approvers.Count, minEligible, required, messages);
    }

    private static HashSet<Guid> RolesGranting(IEnumerable<IdentityRole> roles, Guid permissionId) =>
        roles.Where(r => r.PermissionIds.Contains(permissionId)).Select(r => r.Id).ToHashSet();

    private static List<IdentityUser> DistinctUsers(
        IEnumerable<Guid> roleIds, IReadOnlyDictionary<Guid, IReadOnlyList<IdentityUser>> usersByRole) =>
        roleIds.SelectMany(id => usersByRole.GetValueOrDefault(id) ?? [])
            .GroupBy(u => u.Id)
            .Select(g => g.First())
            .ToList();

    /// <summary>One line per role combination whose members fall short of the requirement.</summary>
    private static IEnumerable<string> ShortGroups(
        IEnumerable<(IdentityUser User, int Count)> eligible, int required, IReadOnlyDictionary<Guid, string> roleNames) =>
        eligible.Where(e => e.Count < required)
            .GroupBy(e => string.Join(" + ", e.User.RoleIds
                .Select(id => roleNames.GetValueOrDefault(id) ?? "Unknown role")
                .Distinct()
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)))
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var people = g.Count();
                var best = g.Max(e => e.Count);
                return $"Requesters holding {(g.Key.Length > 0 ? g.Key : "no role")} ({people} {(people == 1 ? "person" : "people")}) " +
                       $"would have only {best} eligible approver{Plural(best)}; {required} needed.";
            });

    private static ApproverCapacityDto FromFailure(IdentityAccessStatus status, int required) =>
        status == IdentityAccessStatus.Denied
            ? Result(ApproverCapacityDto.Forbidden, required, ForbiddenMessage)
            : Result(ApproverCapacityDto.Unverified, required, UnverifiedMessage);

    private static ApproverCapacityDto Result(string verdict, int required, string message) =>
        new(verdict, 0, 0, 0, required, [message]);

    private static string Plural(int n) => n == 1 ? "" : "s";
}
