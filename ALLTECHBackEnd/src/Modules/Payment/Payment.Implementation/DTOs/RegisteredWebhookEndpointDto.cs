using System;
using System.Collections.Generic;

namespace AllTech.Payments.Implementation.DTOs;

/// <summary>
/// A webhook endpoint the merchant registered on the portal, as returned by the Merchant module's
/// internal API. Events are portal subscription names; empty means every event.
/// </summary>
public sealed record RegisteredWebhookEndpointDto(
    Guid Id,
    string Url,
    bool IsActive,
    bool IsSandbox,
    string? SigningSecret,
    IReadOnlyList<string> Events);
