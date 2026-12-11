using Microsoft.AspNetCore.Identity;

namespace DocFlow.Api.Data;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public required string DisplayName { get; set; }
}
