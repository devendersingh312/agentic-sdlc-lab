using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;
using DocFlow.Api.Data;
using Microsoft.AspNetCore.Identity;

namespace DocFlow.Api.Auth;

public sealed class PasswordPolicy : IPasswordValidator<ApplicationUser>
{
    public const int MinimumLength = 15;
    public const int MaximumLength = 128;
    public const string LengthCode = "RegistrationPasswordLength";
    public const string ScreenedCode = "RegistrationPasswordScreened";
    public const string UnavailableCode = "RegistrationPasswordScreeningUnavailable";

    private const string ResourceName = "DocFlow.PasswordScreening.Digests";
    private const string ResourceSha256 = "E8709BCD516D611AC09158BDE186121D3F0946FEB7504A09217A490EAB2AB585";
    private readonly FrozenSet<string>? _digests;

    public PasswordPolicy()
    {
        using var resource = typeof(PasswordPolicy).Assembly.GetManifestResourceStream(ResourceName);
        _digests = LoadDigests(resource);
    }

    public PasswordPolicy(Stream? resource)
    {
        _digests = LoadDigests(resource);
    }

    public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password)
    {
        var error = Check(password);
        return Task.FromResult(error is null ? IdentityResult.Success : IdentityResult.Failed(error));
    }

    public IdentityError? Check(string? password)
    {
        var length = password?.EnumerateRunes().Count() ?? 0;
        if (length is < MinimumLength or > MaximumLength)
        {
            return new IdentityError
            {
                Code = LengthCode,
                Description = $"Use {MinimumLength} to {MaximumLength} characters.",
            };
        }

        if (_digests is null)
        {
            return new IdentityError { Code = UnavailableCode };
        }

        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password!)));
        return _digests.Contains(digest)
            ? new IdentityError { Code = ScreenedCode, Description = "Choose a different password. This password is widely used or has appeared in a breach." }
            : null;
    }

    private static FrozenSet<string>? LoadDigests(Stream? resource)
    {
        if (resource is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(ResourceSha256, StringComparison.Ordinal))
        {
            return null;
        }

        var digests = new HashSet<string>(bytes.Length / SHA256.HashSizeInBytes, StringComparer.Ordinal);
        for (var offset = 0; offset < bytes.Length; offset += SHA256.HashSizeInBytes)
        {
            digests.Add(Convert.ToHexString(bytes.Slice(offset, SHA256.HashSizeInBytes)));
        }
        return digests.ToFrozenSet(StringComparer.Ordinal);
    }
}
