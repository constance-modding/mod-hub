using Microsoft.AspNetCore.Components.Authorization;
using ModHub.Web.Common;

namespace ModHub.Web.Auth;

public interface ICurrentUserAccessor
{
    Task<ActingUser?> GetAsync();
}

public sealed class CurrentUserAccessor(AuthenticationStateProvider provider) : ICurrentUserAccessor
{
    public async Task<ActingUser?> GetAsync()
    {
        var state = await provider.GetAuthenticationStateAsync();
        return ActingUser.FromPrincipal(state.User);
    }
}
