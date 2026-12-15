using Microsoft.IdentityModel.Tokens;

namespace TodoApp.Api.Services;

/// <summary>
/// Provides the symmetric signing key used to sign and validate JWT access tokens.
/// </summary>
public interface IJwtSigningKeyProvider
{
    SymmetricSecurityKey GetSigningKey();
}
