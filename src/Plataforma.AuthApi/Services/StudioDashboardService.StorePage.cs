using System.Text.Encodings.Web;
using System.Text.Json;
using Plataforma.AuthApi.Contracts;
using Plataforma.AuthApi.Services.Wallets;

namespace Plataforma.AuthApi.Services;

public sealed partial class StudioDashboardService
{
    public const int MaxStorePageModes = 6;
    public const int MaxStorePageHighlights = 10;
    public const int MaxStorePageTags = 10;
    public const int MaxStorePageShortText = 60;
    public const int MaxStorePageLongText = 240;

    internal static readonly JsonSerializerOptions StorePageJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <inheritdoc />
    public async Task<ServiceResult<StorePageContent>> GetStorePageAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        CancellationToken cancellationToken)
    {
        var game = await FindManageableGameAsync(userId, isAdmin, gameSlug, cancellationToken);
        if (game.Error is not null)
        {
            return ServiceResult<StorePageContent>.Fail(game.Error.Value.Status, game.Error.Value.Message);
        }

        return ServiceResult<StorePageContent>.Ok(ParseStorePage(game.Game!.StorePageJson));
    }

    /// <inheritdoc />
    public async Task<ServiceResult<StorePageContent>> UpdateStorePageAsync(
        Guid userId,
        bool isAdmin,
        string gameSlug,
        StorePageContent request,
        CancellationToken cancellationToken)
    {
        var game = await FindManageableGameAsync(userId, isAdmin, gameSlug, cancellationToken);
        if (game.Error is not null)
        {
            return ServiceResult<StorePageContent>.Fail(game.Error.Value.Status, game.Error.Value.Message);
        }

        var (page, error) = NormalizeStorePage(request);
        if (error is not null)
        {
            return ServiceResult<StorePageContent>.Fail(ServiceResultStatus.ValidationFailed, error);
        }

        game.Game!.StorePageJson = JsonSerializer.Serialize(page, StorePageJsonOptions);
        await database.SaveChangesAsync(cancellationToken);
        return ServiceResult<StorePageContent>.Ok(page!);
    }

    internal static StorePageContent ParseStorePage(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new StorePageContent();
        }

        try
        {
            return JsonSerializer.Deserialize<StorePageContent>(json, StorePageJsonOptions) ?? new StorePageContent();
        }
        catch (JsonException)
        {
            return new StorePageContent();
        }
    }

    /// <summary>Trims everything, drops empty entries and enforces the size limits.</summary>
    internal static (StorePageContent? Page, string? Error) NormalizeStorePage(StorePageContent request)
    {
        string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        // Arte hospedada no próprio site (ex.: /store/poker-party-cover.jpg).
        static bool IsSiteAsset(string url) => url.StartsWith("/store/", StringComparison.Ordinal) && !url.Contains("..");

        var shortFields = new (string Label, string? Value)[]
        {
            ("Selo", request.Badge), ("Legenda da mídia", request.MediaLabel), ("Classificação", request.AgeRating),
            ("Idiomas", request.Languages), ("Jogadores", request.Players),
            ("Tamanho (navegador)", request.DownloadSizeWeb), ("Tamanho (PC)", request.DownloadSizePc),
        };
        foreach (var (label, value) in shortFields)
        {
            if (Clean(value)?.Length > MaxStorePageShortText)
            {
                return (null, $"{label}: no máximo {MaxStorePageShortText} caracteres.");
            }
        }

        if (Clean(request.Headline)?.Length > MaxStorePageShortText)
        {
            return (null, $"Chamada: no máximo {MaxStorePageShortText} caracteres.");
        }

        var mediaUrl = Clean(request.MediaUrl);
        if (mediaUrl is not null
            && (mediaUrl.Length > 500
                || (!IsSiteAsset(mediaUrl)
                    && (!Uri.TryCreate(mediaUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))))
        {
            return (null, "A mídia precisa ser um link https válido.");
        }

        var modes = (request.Modes ?? [])
            .Select(m => new StorePageModeContent(Clean(m?.Icon), Clean(m?.Title), Clean(m?.Text)))
            .Where(m => m.Title is not null)
            .ToList();
        if (modes.Count > MaxStorePageModes)
        {
            return (null, $"No máximo {MaxStorePageModes} modos de jogo.");
        }

        if (modes.Any(m => m.Title!.Length > MaxStorePageShortText
                           || m.Text?.Length > MaxStorePageLongText
                           || m.Icon?.Length > 8))
        {
            return (null, "Modo de jogo: título até 60, texto até 240 e ícone de 1 emoji.");
        }

        var highlights = CleanList(request.Highlights);
        if (highlights.Count > MaxStorePageHighlights || highlights.Any(h => h.Length > MaxStorePageLongText))
        {
            return (null, $"Destaques: até {MaxStorePageHighlights} linhas de {MaxStorePageLongText} caracteres.");
        }

        var tags = CleanList(request.Tags).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (tags.Count > MaxStorePageTags || tags.Any(t => t.Length > 24))
        {
            return (null, $"Tags: até {MaxStorePageTags}, com no máximo 24 caracteres cada.");
        }

        return (new StorePageContent(
            Clean(request.Badge),
            Clean(request.Headline),
            Clean(request.MediaLabel),
            mediaUrl,
            modes.Count > 0 ? modes : null,
            highlights.Count > 0 ? highlights : null,
            tags.Count > 0 ? tags : null,
            Clean(request.AgeRating),
            Clean(request.Languages),
            Clean(request.Players),
            Clean(request.DownloadSizeWeb),
            Clean(request.DownloadSizePc)), null);

        static List<string> CleanList(IReadOnlyList<string>? values) =>
            (values ?? []).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).ToList();
    }
}
