using AllTech.Shared.Http;
using AllTech.Identity.Implementation.DTOs;

namespace AllTech.Identity.Implementation.Interfaces;

public interface ITokenService
{
    /// <param name="mfaAuthenticated">Adds amr=mfa: this session passed a second factor.</param>
    /// <param name="mfaSetupRequired">Marks the token so permission-guarded endpoints refuse it until the user enrols.</param>
    string CreateAccessToken(
        Actor actor,
        string fullName,
        string userType,
        IReadOnlyList<string> roles,
        IReadOnlyList<string> permissions,
        bool mfaAuthenticated = false,
        bool mfaSetupRequired = false);
}