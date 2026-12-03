using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace Plataforma.AuthApi.Configuration;

/// <summary>
/// Interactive API reference (OpenAPI document + Scalar UI).
/// </summary>
/// <remarks>
/// On by default only in Development. In production set <c>ApiDocs:Enabled=true</c> (<c>API_DOCS_ENABLED</c>)
/// only while needed: the reference lists every route, including the admin ones (they still require an admin token).
/// </remarks>
public sealed class ApiDocsOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "ApiDocs";

    /// <summary>Route of the reference UI.</summary>
    public const string UiRoute = "/api/docs";

    /// <summary>Route pattern of the OpenAPI JSON document.</summary>
    public const string DocumentRoute = "/api/openapi/{documentName}.json";

    /// <summary>Security scheme name used for the platform access token.</summary>
    public const string BearerSchemeName = "Bearer";

    /// <summary>Gets or sets whether the docs are served. <c>null</c> means "only in Development".</summary>
    public bool? Enabled { get; set; }
}

/// <summary>
/// Registers and maps the API documentation.
/// </summary>
public static class ApiDocsExtensions
{
    private const string Description = """
        API da plataforma: autenticação, perfil, amigos e chat, loja e biblioteca, carteira (Pix via Woovi),
        itens e mercado entre jogadores.

        **Autenticação:** faça `POST /api/auth/login` e use o `accessToken` retornado no botão *Authorize*
        (esquema Bearer). Rotas de administrador exigem também o papel Admin.

        **Valores** são sempre em centavos de real (`...Cents`). **Erros** seguem o formato
        `application/problem+json` (RFC 9457), com a mensagem para o usuário em `detail`.
        """;

    /// <summary>Adds the OpenAPI document with the platform metadata and the Bearer scheme.</summary>
    public static IServiceCollection AddPlatformApiDocs(this IServiceCollection services)
    {
        services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info = new OpenApiInfo
            {
                Title = "Plataforma API",
                Version = "v1",
                Description = Description
            };

            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[ApiDocsOptions.BearerSchemeName] = new OpenApiSecurityScheme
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
            // Lock icon only on routes that really require a token (login, webhook, catalog stay open).
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;
            if (metadata.OfType<IAuthorizeData>().Any() && !metadata.OfType<IAllowAnonymous>().Any())
            {
                operation.Security ??= [];
                operation.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(ApiDocsOptions.BearerSchemeName, context.Document)] = []
                });
                operation.Responses ??= new OpenApiResponses();
                operation.Responses.TryAdd("401", new OpenApiResponse { Description = "Token ausente, inválido ou expirado." });
            }

            return Task.CompletedTask;
        }));
        return services;
    }

    /// <summary>Maps the OpenAPI JSON and the Scalar UI when enabled.</summary>
    public static WebApplication MapPlatformApiDocs(this WebApplication app)
    {
        var enabled = app.Configuration.GetValue<bool?>($"{ApiDocsOptions.SectionName}:{nameof(ApiDocsOptions.Enabled)}")
            ?? app.Environment.IsDevelopment();
        if (!enabled)
        {
            return app;
        }

        app.MapOpenApi(ApiDocsOptions.DocumentRoute).AllowAnonymous();
        app.MapScalarApiReference(ApiDocsOptions.UiRoute, options => options
                .WithTitle("Plataforma API")
                .WithOpenApiRoutePattern(ApiDocsOptions.DocumentRoute)
                .AddPreferredSecuritySchemes(ApiDocsOptions.BearerSchemeName)
                .WithDefaultHttpClient(ScalarTarget.JavaScript, ScalarClient.Fetch))
            .AllowAnonymous();
        return app;
    }
}
