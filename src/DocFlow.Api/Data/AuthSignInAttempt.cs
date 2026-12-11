namespace DocFlow.Api.Data;

public sealed class AuthSignInAttempt
{
    public required byte[] EmailKey { get; set; }
    public string RecentFailuresUtc { get; set; } = "[]";
    public DateTime? PauseUntilUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}
