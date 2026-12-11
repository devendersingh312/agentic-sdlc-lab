namespace DocFlow.Api.Data;

public sealed class AuthSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime LastActivityAtUtc { get; set; }
    public int IdleTimeoutSeconds { get; set; }
    public DateTime AbsoluteExpiresAtUtc { get; set; }
}
