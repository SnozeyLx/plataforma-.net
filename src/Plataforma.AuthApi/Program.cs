using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Endpoints;
using Plataforma.AuthApi.Hubs;
using Plataforma.AuthApi.Services;
using Plataforma.AuthApi.Services.Payments;
using Plataforma.AuthApi.Services.Wallets;
using Plataforma.Core.Configuration;
using Plataforma.Database;
using Plataforma.Database.Identity;

const string WebGlCorsPolicy = "WebGlCors";

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Platform");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Configure the ConnectionStrings:Platform setting before starting the authentication API.");
}

builder.Services.AddProblemDetails();
builder.Services.AddPlatformApiDocs(builder.Configuration);
builder.Services.AddSignalR();

var allowedCorsOrigins = CorsOriginHelper.ParseAllowedOrigins(builder.Configuration["Cors:AllowedOrigins"]);
var cdnOrigin = CorsOriginHelper.ParseAllowedOrigins(builder.Configuration["GameDelivery:CdnBaseUrl"]);
if (cdnOrigin.Length > 0)
{
    allowedCorsOrigins = [.. allowedCorsOrigins.Concat(cdnOrigin).Distinct(StringComparer.OrdinalIgnoreCase)];
}

builder.Services.AddCors(options =>
{
    options.AddPolicy(WebGlCorsPolicy, policy =>
    {
        if (allowedCorsOrigins.Length > 0)
        {
            policy.WithOrigins(allowedCorsOrigins);
        }
        else if (builder.Environment.IsDevelopment())
        {
            policy.SetIsOriginAllowed(CorsOriginHelper.IsLoopbackOrigin);
        }

        policy.WithHeaders("Authorization", "Content-Type")
            .WithMethods("GET", "POST", "PUT", "DELETE", "OPTIONS");
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 2;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Loopback, 8));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.IPv6Loopback, 128));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("10.0.0.0"), 8));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("172.16.0.0"), 12));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("192.168.0.0"), 16));
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("strict", httpContext =>
    {
        var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            remoteIp,
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromSeconds(10),
                PermitLimit = 5,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
    options.AddPolicy("standard", httpContext =>
    {
        var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            remoteIp,
            _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromSeconds(10),
                PermitLimit = 60,
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
});

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddDbContext<PlatformDbContext>(options => options.UseMySQL(connectionString));
builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<PlatformDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();
builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
    options.TokenLifespan = TimeSpan.FromMinutes(30));

builder.Services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
builder.Services.Configure<EmailOptions>(
    builder.Configuration.GetSection(EmailOptions.SectionName));
builder.Services.Configure<PasswordResetOptions>(
    builder.Configuration.GetSection(PasswordResetOptions.SectionName));
builder.Services.Configure<GameDeliveryOptions>(
    builder.Configuration.GetSection(GameDeliveryOptions.SectionName));
builder.Services.AddSingleton<IValidateOptions<WooviOptions>, WooviOptionsValidator>();
builder.Services.AddOptions<WooviOptions>()
    .BindConfiguration(WooviOptions.SectionName)
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<WalletOptions>, WalletOptionsValidator>();
builder.Services.AddOptions<WalletOptions>()
    .BindConfiguration(WalletOptions.SectionName)
    .ValidateOnStart();
builder.Services.Configure<PlatformAdminOptions>(
    builder.Configuration.GetSection(PlatformAdminOptions.SectionName));
builder.Services.AddOptions<JwtOptions>()
    .BindConfiguration(JwtOptions.SectionName)
    .ValidateOnStart();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, configuredJwt) =>
    {
        var jwt = configuredJwt.Value;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(jwt.SigningKeyBase64)),
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = ClaimTypes.Role,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPlayerPresenceTracker, PlayerPresenceTracker>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddSingleton<ITwoFactorChallengeService, TwoFactorChallengeService>();
builder.Services.AddScoped<AuthenticatorCodeGuard>();
builder.Services.AddScoped<PokerWalletService>();
builder.Services.AddScoped<IFriendService, FriendService>();
builder.Services.AddScoped<IFriendChatService, FriendChatService>();
builder.Services.AddScoped<IGameDeliveryService, GameDeliveryService>();
builder.Services.AddScoped<IStoreCatalogService, StoreCatalogService>();
builder.Services.AddScoped<IGameCommunityService, GameCommunityService>();
builder.Services.AddScoped<IStudioDashboardService, StudioDashboardService>();
builder.Services.AddScoped<IPasswordResetEmailSender, SmtpPasswordResetEmailSender>();
builder.Services.AddScoped<WalletLedger>();
builder.Services.AddScoped<IWalletService, WalletService>();
builder.Services.AddScoped<IItemMarketService, ItemMarketService>();
builder.Services.AddScoped<ICommunityFeedService, CommunityFeedService>();
builder.Services.AddScoped<IChipTableService, ChipTableService>();
builder.Services.AddHostedService<ChipSessionSweeper>();
builder.Services.AddHostedService<WithdrawalDispatchService>();
builder.Services.AddHostedService<DepositReconciliationService>();
builder.Services.AddHttpClient<IWooviClient, WooviClient>((services, client) =>
    client.Timeout = TimeSpan.FromSeconds(services.GetRequiredService<IOptions<WooviOptions>>().Value.RequestTimeoutSeconds));
builder.Services.AddHttpClient(WooviWebhookKeyProvider.HttpClientName, client =>
    client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddSingleton<IWooviWebhookKeyProvider, WooviWebhookKeyProvider>();
builder.Services.AddSingleton<IWooviWebhookSignatureVerifier, WooviWebhookSignatureVerifier>();

var app = builder.Build();

app.UseForwardedHeaders();
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors(WebGlCorsPolicy);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapPlatformApiDocs();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }))
    .WithName("GetHealth")
    .WithTags("Health")
    .WithSummary("Check that the API is up");
app.MapAuthEndpoints();
app.MapTwoFactorEndpoints();
app.MapPokerWalletEndpoints();
app.MapProfileEndpoints();
app.MapFriendEndpoints();
app.MapFriendChatEndpoints();
app.MapGameDeliveryEndpoints();
app.MapStoreAndSocialFeatureEndpoints();
app.MapStudioDashboardEndpoints();
app.MapWalletEndpoints();
app.MapMarketEndpoints();
app.MapCommunityEndpoints();
app.MapChipTableEndpoints();
app.MapHub<FriendChatHub>("/api/chat/hub").RequireAuthorization();

app.Run();
