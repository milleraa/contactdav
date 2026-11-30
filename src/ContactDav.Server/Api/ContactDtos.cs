using System.Text.Json.Serialization;

namespace ContactDav.Server.Api;

public sealed record PhoneDto(string? Label, string Value);

public sealed record EmailDto(string? Label, string Value);

public sealed record DatePartDto(int? Year, int Month, int Day);

/// <summary>kind: "birthday" | "anniversary" | "custom" (custom always carries a label).</summary>
public sealed record ContactDateDto(string Kind, string? Label, DatePartDto Date);

public sealed record ContactSummaryDto(
    string Id,
    string? Uid,
    [property: JsonPropertyName("etag")] string ETag,
    string DisplayName,
    string? GivenName,
    string? FamilyName,
    string? Organization,
    PhoneDto[] Phones,
    EmailDto[] Emails,
    ContactDateDto[] Dates,
    bool HasPhoto);

public sealed record ContactUpsertDto(
    string? DisplayName,
    string? GivenName,
    string? FamilyName,
    string? Organization,
    PhoneDto?[]? Phones,
    EmailDto?[]? Emails,
    ContactDateDto?[]? Dates,
    string? Photo = null);

public sealed record ContactEventDto(
    DateOnly Date,
    string Kind,
    string? Label,
    string ContactId,
    string ContactName,
    int? BirthYear);

public sealed class ValidationException(string message) : Exception(message);
