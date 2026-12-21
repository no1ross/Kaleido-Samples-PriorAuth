using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Kaleido.Samples.PriorAuth.Auth;

public static class PriorAuthOidcExtensions
{
    public static IServiceCollection AddPriorAuthOidc(this IServiceCollection services, IConfiguration configuration)
    {
        var issuer = configuration["PriorAuth:Identity:Issuer"]
            ?? throw new InvalidOperationException("PriorAuth:Identity:Issuer is required.");
        var audience = configuration["PriorAuth:Identity:Audience"]
            ?? configuration["Kaleido:ServiceName"]
            ?? throw new InvalidOperationException("PriorAuth:Identity:Audience or Kaleido:ServiceName is required.");
        var trustedClients = configuration.GetSection("PriorAuth:Identity:TrustedServiceClients")
            .Get<string[]>()?.ToHashSet(StringComparer.Ordinal) ?? [];
        var serviceAccountRole = configuration["PriorAuth:Identity:ServiceAccountRole"]
            ?? "priorauth-service";
        var roleClaimPath = configuration["PriorAuth:Identity:RoleClaimPath"] ?? "realm_access.roles";

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = issuer;
                options.MetadataAddress = configuration["PriorAuth:Identity:MetadataAddress"]
                    ?? $"{issuer.TrimEnd('/')}/.well-known/openid-configuration";
                if (configuration["PriorAuth:Identity:BackchannelOrigin"] is { } backchannelOrigin)
                {
                    options.BackchannelHttpHandler = new OidcBackchannelHandler(new Uri(issuer), new Uri(backchannelOrigin));
                }
                options.RequireHttpsMetadata = !configuration.GetValue<bool>("PriorAuth:Identity:AllowInsecureLocalHttp");
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    NameClaimType = "preferred_username",
                    RoleClaimType = ClaimTypes.Role
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        if (context.Principal?.Identity is ClaimsIdentity identity)
                        {
                            foreach (var role in ResolveRoles(identity, roleClaimPath))
                            {
                                identity.AddClaim(new Claim(ClaimTypes.Role, role));
                            }
                        }

                        return Task.CompletedTask;
                    }
                };
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(DevAuthPolicies.AuthenticatedUser,
                policy => policy.RequireAuthenticatedUser());
            options.AddPolicy(DevAuthPolicies.InternalCaller,
                policy => policy.RequireAssertion(context => IsTrustedServiceClient(context.User, trustedClients)));
            options.AddPolicy(DevAuthPolicies.OnBehalfOfUser,
                policy => policy.RequireAssertion(context =>
                    IsTrustedServiceClient(context.User, trustedClients) &&
                    !IsServiceAccount(context.User, serviceAccountRole)));
            options.AddPolicy(DevAuthPolicies.LocalRegistryReader,
                policy => policy.RequireAssertion(context =>
                    IsTrustedServiceClient(context.User, trustedClients) &&
                    IsServiceAccount(context.User, serviceAccountRole)));
        });
        return services;
    }

    public static IServiceCollection AddPriorAuthBrowserCors(this IServiceCollection services)
    {
        services.AddCors(options => options.AddPolicy("AllowAll", policy => policy
            .AllowAnyOrigin()
            .AllowAnyMethod()
            .AllowAnyHeader()
            .WithExposedHeaders("Retry-After", "Idempotent-Replayed", "ETag", "X-Kaleido-Request-Id", "X-Kaleido-Process-Id")));
        return services;
    }

    public static IApplicationBuilder UsePriorAuthOidc(this IApplicationBuilder app) =>
        app.UseAuthentication().UseAuthorization();

    private static bool IsTrustedServiceClient(ClaimsPrincipal user, HashSet<string> clients) =>
        user.Identity?.IsAuthenticated == true &&
        user.FindFirst("azp")?.Value is { } authorizedParty && clients.Contains(authorizedParty);

    private static bool IsServiceAccount(ClaimsPrincipal user, string role) =>
        user.IsInRole(role);

    private static IEnumerable<string> ResolveRoles(ClaimsIdentity identity, string path)
    {
        var parts = path.Split('.', 2);
        var claim = identity.FindFirst(parts[0])?.Value;
        if (claim is null)
        {
            return [];
        }

        try
        {
            using var json = JsonDocument.Parse(claim);
            var value = parts.Length == 2 ? json.RootElement.GetProperty(parts[1]) : json.RootElement;
            return value.ValueKind == JsonValueKind.Array
                ? value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString()!).ToArray()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
        catch (KeyNotFoundException)
        {
            return [];
        }
    }
}
