using System.Text;
using DocFlow.Api.Auth;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace DocFlow.Api.Tests.Unit;

public sealed class AuthHttpTests
{
    [Fact]
    public async Task Credential_reader_accepts_json_within_the_limit()
    {
        var request = CreateRequest("""{"email":"test@example.invalid"}""");
        var (credentials, error) = await AuthHttp.ReadCredentialsAsync<TestCredentials>(request);
        Assert.Null(error);
        Assert.Equal("test@example.invalid", Assert.IsType<TestCredentials>(credentials).Email);
    }

    [Theory]
    [InlineData("text/plain", "test", 415)]
    [InlineData("application/json", "{malformed", 400)]
    public async Task Credential_reader_returns_safe_errors(string contentType, string body, int status)
    {
        var request = CreateRequest(body);
        request.ContentType = contentType;
        var (credentials, error) = await AuthHttp.ReadCredentialsAsync<TestCredentials>(request);
        Assert.Null(credentials);
        Assert.Equal(status, Assert.IsAssignableFrom<IStatusCodeHttpResult>(error).StatusCode);
    }

    [Theory]
    [InlineData(8192, 200)]
    [InlineData(8193, 413)]
    public async Task Credential_reader_enforces_the_limit_without_a_content_length(int length, int status)
    {
        const string json = """{"email":"test@example.invalid"}""";
        var request = CreateRequest(json.PadRight(length));
        Assert.Null(request.ContentLength);

        var (credentials, error) = await AuthHttp.ReadCredentialsAsync<TestCredentials>(request);
        if (status == 200)
        {
            Assert.NotNull(credentials);
            Assert.Null(error);
        }
        else
        {
            Assert.Null(credentials);
            Assert.Equal(status, Assert.IsAssignableFrom<IStatusCodeHttpResult>(error).StatusCode);
        }
    }

    private static HttpRequest CreateRequest(string body)
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        return request;
    }

    private sealed record TestCredentials(string Email);
}
