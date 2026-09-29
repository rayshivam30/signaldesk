using SignalDesk.Domain.Entities;

namespace SignalDesk.Api.Security;

public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt);

public interface IAccessTokenService
{
    IssuedAccessToken Issue(User user);
}
