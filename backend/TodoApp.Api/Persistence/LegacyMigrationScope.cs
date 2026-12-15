namespace TodoApp.Api.Persistence;

/// <summary>
/// Ambient async-local scope supplying an explicitly verified owner ID during legacy workspace migrations.
/// </summary>
internal static class LegacyMigrationScope
{
    private static readonly AsyncLocal<string?> OwnerUserId = new();

    public static string? CurrentOwnerUserId => OwnerUserId.Value;

    public static IDisposable Begin(string ownerUserId)
    {
        if (string.IsNullOrWhiteSpace(ownerUserId))
        {
            throw new ArgumentException("Owner user ID must be non-empty.", nameof(ownerUserId));
        }

        var previous = OwnerUserId.Value;
        OwnerUserId.Value = ownerUserId;
        return new ScopeHandle(previous);
    }

    private sealed class ScopeHandle : IDisposable
    {
        private readonly string? _previous;
        private bool _disposed;

        public ScopeHandle(string? previous)
        {
            _previous = previous;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            OwnerUserId.Value = _previous;
            _disposed = true;
        }
    }
}
