using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TodoApp.Api.Configuration;

namespace TodoApp.Api.Services;

/// <summary>
/// Resolves the JWT signing key from configuration or generates a cryptographically random
/// in-memory ephemeral key when no signing key is configured, avoiding hardcoded secrets in source.
/// </summary>
public sealed class JwtSigningKeyProvider : IJwtSigningKeyProvider
{
    private const int MinimumKeyBytes = 32;
    private readonly SymmetricSecurityKey _signingKey;

    public JwtSigningKeyProvider(IOptions<AuthOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var configuredKey = options.Value.SigningKey?.Trim();
        if (!string.IsNullOrEmpty(configuredKey))
        {
            var keyBytes = Encoding.UTF8.GetBytes(configuredKey);
            if (keyBytes.Length < MinimumKeyBytes)
            {
                throw new InvalidOperationException(
                    $"Auth:SigningKey must be at least {MinimumKeyBytes} bytes (256 bits) long.");
            }

            _signingKey = new SymmetricSecurityKey(keyBytes);
        }
        else
        {
            _signingKey = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(MinimumKeyBytes));
        }
    }

    public SymmetricSecurityKey GetSigningKey() => _signingKey;
}
