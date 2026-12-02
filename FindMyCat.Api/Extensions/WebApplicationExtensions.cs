using FindMyCat.Api.Errors;
using FindMyCat.Api.Hubs;
using FindMyCat.Core.Services;
using FindMyCat.Data;
using Microsoft.EntityFrameworkCore;

namespace FindMyCat.Api.Extensions;

public static class WebApplicationExtensions
{
    public static WebApplication UseFindMyCatErrorResponses(this WebApplication app)
    {
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            ExceptionHandler = context => ApiErrorResults.WriteAsync(
                context.Response, StatusCodes.Status500InternalServerError,
                StatusCodeErrors.For(StatusCodes.Status500InternalServerError))
        });

        app.UseStatusCodePages(context => ApiErrorResults.WriteAsync(
            context.HttpContext.Response,
            context.HttpContext.Response.StatusCode,
            StatusCodeErrors.For(context.HttpContext.Response.StatusCode)));

        return app;
    }

    private static readonly string[] LiveUpdateRoutes = [DevicesHub.Route, TraccarSocketPassthrough.Route];

    public static WebApplication RejectCrossOriginLiveUpdateRequests(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (IsLiveUpdateRequest(context.Request) && IsCrossOrigin(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            await next(context);
        });

        return app;
    }

    private static bool IsLiveUpdateRequest(HttpRequest request) =>
        LiveUpdateRoutes.Any(route => request.Path.StartsWithSegments(route));

    internal static bool IsCrossOrigin(HttpRequest request)
    {
        var origin = request.Headers.Origin.ToString();
        var isNonBrowserClient = origin.Length == 0;
        if (isNonBrowserClient)
        {
            return false;
        }

        return !Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
            || !Uri.TryCreate($"{request.Scheme}://{request.Host}", UriKind.Absolute, out var requestOriginUri)
            || Uri.Compare(originUri, requestOriginUri, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) != 0;
    }

    public static WebApplication MigrateDatabase(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.Migrate();

        return app;
    }

    public static async Task SeedCredentialsAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var credentialService = scope.ServiceProvider.GetRequiredService<ICredentialService>();
        var status = await credentialService.GetStatusAsync();

        var traccarToken = app.Configuration["Traccar:ApiToken"];
        if (!string.IsNullOrWhiteSpace(traccarToken) && !status.TraccarConfigured)
        {
            await credentialService.SetTraccarTokenAsync(traccarToken);
        }

        var hologramKey = app.Configuration["Hologram:ApiKey"];
        if (!string.IsNullOrWhiteSpace(hologramKey) && !status.HologramConfigured)
        {
            await credentialService.SetHologramKeyAsync(hologramKey);
        }

        var hologramOrgId = app.Configuration["Hologram:OrgId"];
        if (!string.IsNullOrWhiteSpace(hologramOrgId) && !status.HologramOrgIdConfigured)
        {
            await credentialService.SetHologramOrgIdAsync(hologramOrgId);
        }

        var geolocationKey = app.Configuration["Google:GeolocationApiKey"];
        if (!string.IsNullOrWhiteSpace(geolocationKey) && !status.GeolocationConfigured)
        {
            await credentialService.SetGeolocationKeyAsync(geolocationKey);
        }

        var ingestKey = app.Configuration["Ingest:ApiKey"];
        if (!string.IsNullOrWhiteSpace(ingestKey) && !status.IngestConfigured)
        {
            await credentialService.SetIngestKeyAsync(ingestKey);
        }
    }
}
