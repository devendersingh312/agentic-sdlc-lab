using DocFlow.Api.Auth;
using Xunit;

namespace DocFlow.Api.Tests.Unit;

public sealed class RegistrationPasswordPolicyTests
{
    private static readonly PasswordPolicy Policy = new();

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(64, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void Counts_unicode_scalars(int length, bool accepted)
    {
        var value = string.Concat(Enumerable.Repeat("🐈", length));
        Assert.Equal(accepted, Policy.Check(value) is null);
    }

    [Fact]
    public void Checks_complete_password_with_its_original_spaces()
    {
        const string knownExample = "123456789012345";
        Assert.Equal(PasswordPolicy.ScreenedCode, Policy.Check(knownExample)?.Code);
        Assert.Equal(PasswordPolicy.ScreenedCode, Policy.Check("WelcomeToDocFlow")?.Code);
        Assert.Null(Policy.Check($" {knownExample} "));
        Assert.Null(Policy.Check($" {new string('a', 62)} "));
        Assert.Null(Policy.Check(new string('x', 15)));
        Assert.NotNull(Policy.Check(null));
    }

    [Fact]
    public void Missing_and_invalid_screening_data_fail_closed()
    {
        using var invalid = new MemoryStream(new byte[32]);
        Assert.Equal(PasswordPolicy.UnavailableCode, new PasswordPolicy(null).Check(" sample password ")?.Code);
        Assert.Equal(PasswordPolicy.UnavailableCode, new PasswordPolicy(invalid).Check(" sample password ")?.Code);
    }
}
