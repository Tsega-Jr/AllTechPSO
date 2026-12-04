using AllTech.Shared.Http;
namespace AllTech.Identity.Implementation.Options;

public class IdentitySeedOptions
{
    /// <summary>Placeholder password. The bootstrap admin is never seeded with it outside Development.</summary>
    public const string DevBootstrapPasswordPlaceholder = "ChangeMe-2026!";

public bool Enabled { get; set; }
    public string BootstrapAdminPhone { get; set; } = "+251913040250";
    public string BootstrapAdminEmail { get; set; } = "admin@alltech.et";
    public string BootstrapAdminPassword { get; set; } = "P@ssw0rd";
}