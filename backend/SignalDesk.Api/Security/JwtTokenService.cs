using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Api.Security;

public sealed class JwtTokenService : IAccessTokenService
{
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _tokenMinutes;
    private readonly SigningCredentials _credentials;

    public JwtTokenService(IConfiguration configuration)
    {
        _issuer = configuration["Authentication:Jwt:Issuer"]
            ?? throw new InvalidOperationException("JWT issuer is not configured.");
        _audience = configuration["Authentication:Jwt:Audience"]
            ?? throw new InvalidOperationException("JWT audience is not configured.");
        _tokenMinutes = configuration.GetValue<int>("Authentication:Jwt:AccessTokenMinutes", 15);
        if (_tokenMinutes is < 1 or > 1440)
            throw new InvalidOperationException("JWT access token lifetime must be between 1 and 1440 minutes.");

        var signingKey = configuration["Authentication:Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
            throw new InvalidOperationException("JWT signing key must be configured with at least 32 bytes.");

        _credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            SecurityAlgorithms.HmacSha256);
    }

    public IssuedAccessToken Issue(User user)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(_tokenMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim("tenant_id", user.OrganizationId.ToString()),
            new Claim(ClaimTypes.Name, user.FullName),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role.ToString())
        };

        var token = new JwtSecurityToken(
            _issuer,
            _audience,
            claims,
            now.UtcDateTime,
            expiresAt.UtcDateTime,
            _credentials);

        return new IssuedAccessToken(new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }
}
