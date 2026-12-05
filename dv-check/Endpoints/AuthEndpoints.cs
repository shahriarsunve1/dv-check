using System.Security.Claims;
using dv_check.Contracts;
using dv_check.Finance;
using dv_check.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace dv_check.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/auth").WithTags("Authentication");

        group.MapGet("/csrf", (
                IAntiforgery antiforgery,
                HttpContext context,
                CancellationToken cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var tokens = antiforgery.GetAndStoreTokens(context);
                var token = tokens.RequestToken
                    ?? throw new InvalidOperationException("The antiforgery service did not issue a request token.");
                return TypedResults.Ok(new AntiforgeryTokenResponse(token));
            })
            .WithName("GetAntiforgeryToken")
            .WithSummary("Get a token for protected requests")
            .Produces<AntiforgeryTokenResponse>();

        group.MapPost("/login", async Task<Results<Ok<AuthenticationResponse>, ProblemHttpResult>> (
                LoginRequest request,
                HttpContext context,
                ConfiguredFinanceAccount account,
                IPasswordHasher<ConfiguredFinanceAccount> passwordHasher,
                CancellationToken cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var verification = passwordHasher.VerifyHashedPassword(
                    account,
                    account.PasswordHash,
                    request.Password);
                if (!string.Equals(request.Username, account.Username, StringComparison.Ordinal)
                    || verification == PasswordVerificationResult.Failed)
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status401Unauthorized,
                        title: "Invalid username or password.");
                }

                var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, account.Username),
                    new Claim(ClaimTypes.Name, account.Username)
                ],
                CookieAuthenticationDefaults.AuthenticationScheme);
                var principal = new ClaimsPrincipal(identity);
                await context.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    principal,
                    new AuthenticationProperties { IsPersistent = false });

                return TypedResults.Ok(new AuthenticationResponse(account.Username));
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .RequireRateLimiting("finance-login")
            .WithName("Login")
            .WithSummary("Sign in to the private finance account")
            .Produces<AuthenticationResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapGet("/me", (ClaimsPrincipal user, CancellationToken cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return TypedResults.Ok(new AuthenticationResponse(user.Identity?.Name ?? string.Empty));
            })
            .RequireAuthorization()
            .WithName("GetCurrentAccount")
            .WithSummary("Get the signed-in finance account")
            .Produces<AuthenticationResponse>()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPost("/logout", async (HttpContext context, CancellationToken cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return TypedResults.NoContent();
            })
            .RequireAuthorization()
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .WithName("Logout")
            .WithSummary("Sign out of the private finance account")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        return endpoints;
    }
}
