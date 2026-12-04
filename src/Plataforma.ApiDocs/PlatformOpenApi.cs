using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;

namespace Plataforma.ApiDocs;

/// <summary>
/// Shared OpenAPI setup for every platform service, so all documents look and authenticate the same way.
/// </summary>
/// <remarks>
/// Docs are on by default only in Development. Elsewhere set <c>ApiDocs:Enabled=true</c> only while needed:
/// they list every route, including admin ones (which still require an admin token).
/// </remarks>
public static class PlatformOpenApi
{
    /// <summary>Configuration key that turns the docs on or off.</summary>
    public const string EnabledKey = "ApiDocs:Enabled";

    /// <summary>Route pattern of each service's own OpenAPI JSON document.</summary>
    public const string DocumentRoute = "/api/openapi/{documentName}.json";

    /// <summary>Name of the service's own document.</summary>
    public const string DocumentName = "v1";

    /// <summary>Security scheme name used for the platform access token.</summary>
    public const string BearerSchemeName = "Bearer";

    /// <summary>Text shared by every document about authentication, money and errors.</summary>
    public const string CommonDescription = """
        **Autenticação:** faça `POST /api/auth/login` na Auth API e use o `accessToken` retornado no botão
        *Authorize* (esquema Bearer). O token vale para todos os serviços. Rotas de administrador exigem também o papel Admin.

        **Valores** monetários são sempre em centavos de real (`...Cents`). **Erros** seguem o formato
        `application/problem+json` (RFC 9457), com a mensagem para o usuário em `detail`.
        """;

    /// <summary>Adds the OpenAPI document with title, description and the Bearer scheme on protected routes.</summary>
    public static IServiceCollection AddPlatformOpenApi(this IServiceCollection services, string title, string description) =>
        services.AddOpenApi(DocumentName, options => options
            .AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo
                {
                    Title = title,
                    Version = "v1",
                    Description = description + "\n\n" + CommonDescription
                };
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[BearerSchemeName] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "Access token de POST /api/auth/login (expira em minutos; renove em /api/auth/refresh)."
                };
                return Task.CompletedTask;
            })
            .AddOperationTransformer((operation, context, _) =>
            {
                // Lock icon only on routes that really require a token.
                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                var requiresToken = metadata.OfType<RequiresPlatformTokenMetadata>().Any()
                    || (metadata.OfType<IAuthorizeData>().Any() && !metadata.OfType<IAllowAnonymous>().Any());
                if (requiresToken)
                {
                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(BearerSchemeName, context.Document)] = []
                    });
                    operation.Responses ??= new OpenApiResponses();
                    operation.Responses.TryAdd("401", new OpenApiResponse { Description = "Token ausente, inválido ou expirado." });
                }

                return Task.CompletedTask;
            }));

    /// <summary>
    /// Documents that the routes validate the platform access token themselves (without ASP.NET authorization),
    /// so the reference shows them as protected.
    /// </summary>
    public static TBuilder RequiresPlatformTokenInDocs<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(RequiresPlatformTokenMetadata.Instance);

    /// <summary>Gets whether the docs are served (config, or Development by default).</summary>
    public static bool IsApiDocsEnabled(this WebApplication app) =>
        app.Configuration.GetValue<bool?>(EnabledKey) ?? app.Environment.IsDevelopment();

    /// <summary>Maps the service's OpenAPI JSON at <see cref="DocumentRoute"/> when enabled.</summary>
    public static WebApplication MapPlatformOpenApi(this WebApplication app)
    {
        if (app.IsApiDocsEnabled())
        {
            app.MapOpenApi(DocumentRoute).AllowAnonymous();
        }

        return app;
    }
}

/// <summary>Marker: the route checks the platform Bearer token in its handler.</summary>
public sealed class RequiresPlatformTokenMetadata
{
    /// <summary>Shared instance.</summary>
    public static RequiresPlatformTokenMetadata Instance { get; } = new();

    private RequiresPlatformTokenMetadata()
    {
    }
}
