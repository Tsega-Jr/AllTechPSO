namespace AllTech.Identity.Infrastructure.Models;

/// <summary>
/// An access token that was ended by sign-out. Other APIs ask Identity whether a token's jti is
/// here. Rows can be deleted once ExpiresAtUtc has passed, because the token is expired anyway.
/// </summary>
public class RevokedSession
{
    public string Jti { get; set; } = string.Empty;
    public Guid? UserId { get; set; }
    public DateTime RevokedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}
