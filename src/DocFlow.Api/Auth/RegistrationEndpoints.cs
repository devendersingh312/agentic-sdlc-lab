using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using DocFlow.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DocFlow.Api.Auth;

public static class RegistrationEndpoints
{
    private static readonly EmailAddressAttribute EmailFormat = new();

    public static void MapRegistrationEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/auth/register", RegisterAsync)
            .AllowAnonymous()
            .RequireRateLimiting(AuthHttp.CredentialRateLimit);
    }

    private static async Task<IResult> RegisterAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        UserManager<ApplicationUser> users,
        PasswordPolicy passwordPolicy,
        ILoggerFactory loggerFactory)
    {
        var antiforgeryError = await AuthHttp.ValidateAntiforgeryAsync(context, antiforgery);
        if (antiforgeryError is not null)
        {
            return antiforgeryError;
        }

        var (request, requestError) = await AuthHttp.ReadCredentialsAsync<RegistrationRequest>(context.Request);
        if (requestError is not null)
        {
            return requestError;
        }

        var displayName = request!.DisplayName?.Trim() ?? string.Empty;
        var email = request.Email?.Trim() ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        if (displayName.Length is 0 or > 100)
        {
            errors["displayName"] = ["Enter a name of 1 to 100 characters."];
        }

        if (email.Length is 0 or > 256 || email.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
            || !EmailFormat.IsValid(email) || !MailAddress.TryCreate(email, out var address)
            || !string.Equals(address.Address, email, StringComparison.Ordinal)
            || users.NormalizeEmail(email) is not { Length: > 0 and <= 256 }
            || users.NormalizeName(email) is not { Length: > 0 and <= 256 })
        {
            errors["email"] = ["Enter a valid email address of up to 256 characters."];
        }

        if (errors.Count > 0)
        {
            var passwordError = passwordPolicy.Check(request.Password);
            if (IsPasswordValidationError(passwordError))
            {
                errors["password"] = [passwordError!.Description];
            }
            return InvalidInput(errors);
        }

        var account = new ApplicationUser { Id = Guid.NewGuid(), DisplayName = displayName, Email = email, UserName = email };
        IdentityResult result;
        try
        {
            result = await users.CreateAsync(account, request.Password ?? string.Empty);
        }
        catch (DbUpdateException exception) when (IsDuplicateEmail(exception))
        {
            return Acknowledge();
        }
        catch (Exception exception) when (exception is DbUpdateException or SqlException)
        {
            return RetryRegistration("database-failure");
        }

        if (result.Succeeded)
        {
            return Acknowledge();
        }

        // Identity validates the password before checking username and email uniqueness.
        var identityErrors = result.Errors.ToArray();
        if (identityErrors.Length > 0 && identityErrors.All(error =>
            error.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return Acknowledge();
        }

        if (identityErrors.Length == 1 && IsPasswordValidationError(identityErrors[0]))
        {
            return InvalidInput(new Dictionary<string, string[]> { ["password"] = [identityErrors[0].Description] });
        }

        return RetryRegistration(identityErrors.Any(error => error.Code == PasswordPolicy.UnavailableCode)
            ? "screening-unavailable"
            : "identity-failure");

        IResult RetryRegistration(string category)
        {
            var logger = loggerFactory.CreateLogger(typeof(RegistrationEndpoints).FullName!);
            logger.LogWarning("Registration could not complete. Category {Category}. Trace identifier {TraceIdentifier}",
                category, context.TraceIdentifier);
            return AuthHttp.RetryLater();
        }
    }

    private static bool IsPasswordValidationError(IdentityError? error) =>
        error?.Code is PasswordPolicy.LengthCode or PasswordPolicy.ScreenedCode;

    private static bool IsDuplicateEmail(DbUpdateException exception) =>
        exception.InnerException is SqlException sqlException
        && sqlException.Errors.Cast<SqlError>().Any(error => error.Number is 2601 or 2627
            && (error.Message.Contains("'UX_AspNetUsers_NormalizedEmail'", StringComparison.Ordinal)
                || error.Message.Contains("'UX_AspNetUsers_NormalizedUserName'", StringComparison.Ordinal)));

    private static IResult Acknowledge() =>
        Results.Ok(new { message = "You can continue to sign in.", next = "/sign-in" });

    private static IResult InvalidInput(Dictionary<string, string[]> errors) =>
        Results.ValidationProblem(errors, title: "Invalid request",
            extensions: new Dictionary<string, object?> { ["code"] = "VALIDATION_FAILED" });

    private sealed record RegistrationRequest(string? DisplayName, string? Email, string? Password);
}
