namespace DocFlow.Api.Auth;

public sealed class AuthSettings
{
    public string ThrottleKey { get; init; } = string.Empty;
    public SessionSettings Session { get; init; } = new();

    public bool HasValidThrottleKey()
    {
        Span<byte> key = stackalloc byte[32];
        return Convert.TryFromBase64String(ThrottleKey, key, out var length) && length == key.Length;
    }
}

public sealed class SessionSettings
{
    public TimeSpan IdleTimeout { get; init; }
    public TimeSpan AbsoluteLifetime { get; init; }
}
