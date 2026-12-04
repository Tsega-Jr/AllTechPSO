using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Shared.Options;

namespace AllTech.Identity.Api.Authorization;

public class TokenService(JwtOptions options) : ITokenService
{
    public const string PermissionClaimType = "permission";
    public const string UserTypeClaimType = "user_type";

    // Shares the singleton handler; outbound tokens keep raw short claim names
    // ('sub', 'email', 'permission') which BaseApiController and the permission
    // filter rely on.
    private static readonly JwtSecurityTokenHandler TokenHandler = CreateHandler();

    private static JwtSecurityTokenHandler CreateHandler()
    {
        JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
        JwtSecurityTokenHandler.DefaultMapInboundClaims = false;
        return new JwtSecurityTokenHandler();
    }

    public string CreateAccessToken(
        Actor actor,
        string fullName,
        string userType,
        IReadOnlyList<string> roles,
        IReadOnlyList<string> permissions,
        bool mfaAuthenticated = false,
        bool mfaSetupRequired = false)
    {
        if (string.IsNullOrWhiteSpace(options.TokenSecret) || options.TokenSecret.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:TokenSecret must be configured and at least 32 characters long.");
        }

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Sub, actor.UserId.ToString()),
            new(JwtRegisteredClaimNames.Email, actor.Email),
            new(JwtRegisteredClaimNames.Name, fullName),
            new(UserTypeClaimType, userType)
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        foreach (var permission in permissions)
        {
            claims.Add(new Claim(PermissionClaimType, permission));
        }

        if (mfaAuthenticated)
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Amr, "mfa"));
        }

        if (mfaSetupRequired)
        {
            claims.Add(new Claim(PermissionClaimHelper.MfaSetupRequiredClaim, "true"));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.TokenSecret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: DateTime.UtcNow.AddMinutes(options.ExpiryMinutes),
            signingCredentials: credentials);

        return TokenHandler.WriteToken(token);
    }
}