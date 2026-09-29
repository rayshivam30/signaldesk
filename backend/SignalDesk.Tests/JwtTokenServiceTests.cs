using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using SignalDesk.Api.Security;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Tests;

public class JwtTokenServiceTests
{
    private const string SigningKey = "Phase4TestSigningKeyWithAtLeastThirtyTwoBytes!";

    [Fact]
    public void Issue_CreatesSignedTokenWithTenantAndRoleClaims()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Jwt:Issuer"] = "SignalDesk.Tests",
                ["Authentication:Jwt:Audience"] = "SignalDesk.Api.Tests",
                ["Authentication:Jwt:SigningKey"] = SigningKey,
                ["Authentication:Jwt:AccessTokenMinutes"] = "10"
            })
            .Build();
        var service = new JwtTokenService(configuration);
        var user = new User
        {
            Id = Guid.NewGuid(),
            OrganizationId = Guid.NewGuid(),
            FullName = "Test Admin",
            Email = "admin@example.test",
            Role = UserRole.OrganizationAdmin
        };

        var issued = service.Issue(user);
        var tokenHandler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var principal = tokenHandler.ValidateToken(
            issued.Token,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = "SignalDesk.Tests",
                ValidateAudience = true,
                ValidAudience = "SignalDesk.Api.Tests",
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            },
            out _);

        Assert.Equal(user.Id.ToString(), principal.FindFirst("sub")?.Value);
        Assert.Equal(user.OrganizationId.ToString(), principal.FindFirst("tenant_id")?.Value);
        Assert.Equal(UserRole.OrganizationAdmin.ToString(), principal.FindFirst(ClaimTypes.Role)?.Value);
        Assert.True(issued.ExpiresAt > DateTimeOffset.UtcNow);
    }
}
