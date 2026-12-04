using System.Text.Json.Serialization;

namespace AllTech.Identity.Infrastructure.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum UserType
{
    Staff = 0,
    Merchant = 1,
    Developer = 2,
    System = 3,
    Organization = 4
}


