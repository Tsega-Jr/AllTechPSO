using System.Text.Json.Serialization;

namespace AllTech.Identity.Infrastructure.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum UserStatus
{
    Pending = 0,
    Active = 1,
    Suspended = 2,
    Deactivated = 3
}