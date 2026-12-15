namespace TodoApp.Api.Entities;

/// <summary>
/// Persisted hashed refresh token supporting rotation, reuse detection, and bounded Remember Me sessions.
/// </summary>
public class RefreshToken
{
    public int Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public string FamilyId { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime SessionExpiresAtUtc { get; set; }

    public bool IsPersistent { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    public string? ReplacedByTokenHash { get; set; }

    public string? RevocationReason { get; set; }

    public ApplicationUser User { get; set; } = null!;
}
