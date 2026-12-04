using System.Text.Json.Nodes;
using Plataforma.ApiDocs;
using Scalar.AspNetCore;

namespace Plataforma.AuthApi.Configuration;

/// <summary>
/// Settings of the unified API reference served by the Auth API at <see cref="ApiDocsHost.UiRoute"/>.
/// </summary>
public sealed class ApiDocsOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "ApiDocs";

    /// <summary>Gets or sets the other services whose OpenAPI documents are shown in the same reference.</summary>
    public Dictionary<string, ApiDocsServiceOptions> Services { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets or sets the public URL of the web portal, used as server of the portal (BFF) document.</summary>
    public string PortalPublicUrl { get; set; } = string.Empty;
}

/// <summary>Another platform service documented in the unified reference.</summary>
public sealed class ApiDocsServiceOptions
{
    /// <summary>Gets or sets the title shown in the document selector.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the URL the Auth API uses to fetch the service's OpenAPI JSON (internal network).</summary>
    public string OpenApiUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the public base URL used by "Try it" for this service. Empty keeps the document's own.</summary>
    public string PublicUrl { get; set; } = string.Empty;
}

/// <summary>
/// Hosts the unified reference: the Auth API document, the game servers' documents (fetched server-side, so the
/// browser needs no CORS to read them) and the hand-written document of the web portal's BFF routes.
/// </summary>
public static class ApiDocsHost
{
    /// <summary>Route of the reference UI.</summary>
    public const string UiRoute = "/api/docs";

    /// <summary>Route of the documents of the other services.</summary>
    public const string ServiceDocumentRoute = "/api/openapi/services/{service}.json";

    /// <summary>Key of the web portal document.</summary>
    public const string PortalKey = "portal";

    /// <summary>Named HTTP client used to fetch the other services' documents.</summary>
    public const string HttpClientName = "ApiDocs";

    private const string PortalResourceName = "Plataforma.AuthApi.ApiDocs.portal-bff.openapi.json";

    private const string Description = """
        API central da plataforma: contas e sessões, perfil, amigos e chat, notificações, loja, biblioteca e
        entrega de jogos, carteira (Pix via Woovi), itens e mercado entre jogadores.

        Use o seletor no topo para ver também os **servidores de jogo** (Massive e Coop) e as rotas do **portal web**.
        """;

    /// <summary>Registers the Auth API document and the client used to fetch the other documents.</summary>
    public static IServiceCollection AddPlatformApiDocs(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPlatformOpenApi("Auth API", Description);
        services.Configure<ApiDocsOptions>(configuration.GetSection(ApiDocsOptions.SectionName));
        services.AddHttpClient(HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(5));
        return services;
    }

    /// <summary>Maps the documents and the Scalar UI when the docs are enabled.</summary>
    public static WebApplication MapPlatformApiDocs(this WebApplication app)
    {
        if (!app.IsApiDocsEnabled())
        {
            return app;
        }

        app.MapPlatformOpenApi();
        app.MapGet(ServiceDocumentRoute, GetServiceDocumentAsync)
            .ExcludeFromDescription()
            .AllowAnonymous();

        var options = app.Configuration.GetSection(ApiDocsOptions.SectionName).Get<ApiDocsOptions>() ?? new ApiDocsOptions();
        app.MapScalarApiReference(UiRoute, scalar =>
            {
                scalar.WithTitle("Plataforma — documentação das APIs")
                    .AddPreferredSecuritySchemes(PlatformOpenApi.BearerSchemeName)
                    .WithDefaultHttpClient(ScalarTarget.JavaScript, ScalarClient.Fetch)
                    // Keep the docs self-contained: no "Ask AI" (sends the document to Scalar) nor the vendor toolbar.
                    .DisableAgent()
                    .HideDeveloperTools()
                    .AddDocument(PlatformOpenApi.DocumentName, "Auth API", PlatformOpenApi.DocumentRoute, isDefault: true);
                foreach (var (key, service) in options.Services.Where(entry => !string.IsNullOrWhiteSpace(entry.Value.OpenApiUrl)))
                {
                    scalar.AddDocument(key, string.IsNullOrWhiteSpace(service.Title) ? key : service.Title, ServiceDocumentRoute.Replace("{service}", key));
                }

                scalar.AddDocument(PortalKey, "Portal web (BFF)", ServiceDocumentRoute.Replace("{service}", PortalKey));
            })
            .AllowAnonymous();
        return app;
    }

    private static async Task<IResult> GetServiceDocumentAsync(
        string service,
        Microsoft.Extensions.Options.IOptions<ApiDocsOptions> configured,
        IHttpClientFactory httpClientFactory,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var options = configured.Value;
        JsonNode? document;
        string publicUrl;

        if (string.Equals(service, PortalKey, StringComparison.OrdinalIgnoreCase))
        {
            await using var stream = typeof(ApiDocsHost).Assembly.GetManifestResourceStream(PortalResourceName)
                ?? throw new InvalidOperationException($"Embedded resource {PortalResourceName} is missing.");
            document = await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken);
            publicUrl = options.PortalPublicUrl;
        }
        else if (options.Services.TryGetValue(service, out var settings) && !string.IsNullOrWhiteSpace(settings.OpenApiUrl))
        {
            try
            {
                using var response = await httpClientFactory.CreateClient(HttpClientName).GetAsync(settings.OpenApiUrl, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    return TypedResults.Problem(
                        detail: $"O serviço respondeu HTTP {(int)response.StatusCode} ao pedir a documentação. Confira se ApiDocs__Enabled=true também nele.",
                        statusCode: StatusCodes.Status502BadGateway);
                }

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                document = await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                && !cancellationToken.IsCancellationRequested)
            {
                loggerFactory.CreateLogger(typeof(ApiDocsHost)).LogWarning(exception, "Could not load the {Service} API document.", service);
                return TypedResults.Problem(
                    detail: "Não foi possível carregar a documentação desse serviço. Confira se ele está no ar.",
                    statusCode: StatusCodes.Status502BadGateway);
            }

            publicUrl = settings.PublicUrl;
        }
        else
        {
            return TypedResults.NotFound();
        }

        if (document is JsonObject root && !string.IsNullOrWhiteSpace(publicUrl))
        {
            // "Try it" must call the service's public address, not the internal one the document was read from.
            root["servers"] = new JsonArray(new JsonObject { ["url"] = publicUrl.TrimEnd('/') });
        }

        return TypedResults.Text(document?.ToJsonString() ?? "{}", "application/json");
    }
}
