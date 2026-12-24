using JC.Web.ClientProfiling.Middleware;
using JC.Web.RateLimiting;
using JC.Web.SEO.Middleware;
using JC.Web.SEO.Models.Options;
using JC.Web.Security.Middleware;
using JC.Web.Security.Models;
using JC.Web.Security.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace JC.Web.Extensions;

/// <summary>
/// Extension methods for <see cref="IApplicationBuilder"/> providing JC.Web middleware registration.
/// </summary>
public static class ApplicationBuilderExtensions
{
    /// <summary>
    /// Adds all JC.Web middleware to the pipeline: security headers and client profiling
    /// (request metadata and bot filtering). This is the recommended single entry point
    /// for consuming applications. Must be called after <see cref="ServiceCollectionExtensions.AddWebDefaults"/>.
    /// Place early in the pipeline to ensure headers and profiling are applied to all requests.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for chaining.</returns>
    public static IApplicationBuilder UseWebDefaults(this IApplicationBuilder app)
    {
        app.UseSecurityHeaders();
        app.UseClientProfiling();

        return app;
    }


    #region Hosting

    /// <summary>
    /// Applies the client address and scheme a reverse proxy reports, so the application sees the visitor's address
    /// and whether they used HTTPS. Only headers from a trusted proxy are used: loopback, and any network given.
    /// Call it before all other middleware.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <param name="trustedNetworks">Networks the proxy connects from, in CIDR form, such as <c>172.18.0.0/16</c>.</param>
    /// <returns>The application builder for chaining.</returns>
    /// <exception cref="FormatException">Thrown if a network is not valid CIDR.</exception>
    public static IApplicationBuilder UseProxyHeaders(this IApplicationBuilder app, params string[] trustedNetworks)
    {
        // The host is not forwarded: trusting it would let a caller choose the host the application sees.
        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
        };

        foreach (var network in trustedNetworks)
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));

        return app.UseForwardedHeaders(options);
    }

    /// <summary>
    /// Serves the application's health checks: 200 when healthy, 503 when not, with only the status as the body.
    /// Requires <c>AddHealthChecks</c>, which the database packages call when <c>addHealthCheck</c> is <c>true</c>.
    /// Call it before error handling, the bot filter and authentication, so that probes are not blocked or redirected.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <param name="path">The path to serve. Defaults to <c>/health</c>.</param>
    /// <returns>The application builder for chaining.</returns>
    public static IApplicationBuilder UseHealthEndpoint(this IApplicationBuilder app, string path = "/health")
        => app.UseHealthChecks(path);

    #endregion


    #region Security

    /// <summary>
    /// Adds the security headers middleware to the request pipeline.
    /// Must be called after <see cref="ServiceCollectionExtensions.AddSecurityHeaders"/>.
    /// Place early in the pipeline to ensure headers are applied to all responses.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for chaining.</returns>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
    {
        app.UseMiddleware<SecurityHeaderMiddleware>();
        return app;
    }

    /// <summary>
    /// Registers one or more unencrypted cookie profiles from tuples at startup.
    /// Each tuple is used to construct a <see cref="CookieProfile"/> — construction will throw
    /// if the cookie name is null, empty, or whitespace.
    /// Must be called after <see cref="ServiceCollectionExtensions.AddCookieServices"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <param name="standardCookies">
    /// One or more tuples of cookie name and optional <see cref="CookieDefaultOverride"/>.
    /// </param>
    /// <returns>The application builder for chaining.</returns>
    /// <exception cref="ArgumentException">Thrown if any cookie name is null, empty, or whitespace.</exception>
    /// <exception cref="ArgumentNullException">Thrown if <see cref="CookieProfileDictionary"/> is not registered.</exception>
    /// <exception cref="InvalidOperationException">Thrown if a profile already exists for any cookie name.</exception>
    public static IApplicationBuilder PopulateStandardCookieProfiles(this IApplicationBuilder app,
        params IEnumerable<(string CookieName, CookieDefaultOverride? Override)> standardCookies)
    {
        app.PopulateCookieProfiles(standardCookies, []);
        return app;
    }

    /// <summary>
    /// Registers one or more encrypted cookie profiles from tuples at startup.
    /// Each tuple is used to construct a <see cref="CookieProfile"/> — construction will throw
    /// if the cookie name is null/empty/whitespace or the protector purpose is null/empty.
    /// Must be called after <see cref="ServiceCollectionExtensions.AddCookieServices"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <param name="encryptedCookies">
    /// One or more tuples of cookie name, Data Protection protector purpose string,
    /// and optional <see cref="CookieDefaultOverride"/>.
    /// </param>
    /// <returns>The application builder for chaining.</returns>
    /// <exception cref="ArgumentException">Thrown if any cookie name is null, empty, or whitespace.</exception>
    /// <exception cref="ArgumentNullException">Thrown if any protector purpose is null/empty, or if <see cref="CookieProfileDictionary"/> is not registered.</exception>
    /// <exception cref="InvalidOperationException">Thrown if a profile already exists for any cookie name.</exception>
    public static IApplicationBuilder PopulateEncryptedCookieProfiles(this IApplicationBuilder app,
        params IEnumerable<(string CookieName, string ProtectorPurpose, CookieDefaultOverride? Override)> encryptedCookies)
    {
        app.PopulateCookieProfiles([], encryptedCookies);
        return app;
    }

    /// <summary>
    /// Registers both unencrypted and encrypted cookie profiles from tuples at startup.
    /// Each tuple is used to construct a <see cref="CookieProfile"/> — construction will throw
    /// if required values are missing (null/empty cookie name, or null/empty protector purpose for encrypted cookies).
    /// Must be called after <see cref="ServiceCollectionExtensions.AddCookieServices"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <param name="standardCookies">
    /// Tuples of cookie name and optional <see cref="CookieDefaultOverride"/> for unencrypted profiles.
    /// </param>
    /// <param name="encryptedCookies">
    /// Tuples of cookie name, Data Protection protector purpose string,
    /// and optional <see cref="CookieDefaultOverride"/> for encrypted profiles.
    /// </param>
    /// <returns>The application builder for chaining.</returns>
    /// <exception cref="ArgumentException">Thrown if any cookie name is null, empty, or whitespace.</exception>
    /// <exception cref="ArgumentNullException">Thrown if any protector purpose is null/empty, or if <see cref="CookieProfileDictionary"/> is not registered.</exception>
    /// <exception cref="InvalidOperationException">Thrown if a profile already exists for any cookie name.</exception>
    public static IApplicationBuilder PopulateCookieProfiles(this IApplicationBuilder app,
        IEnumerable<(string CookieName, CookieDefaultOverride? Override)> standardCookies,
        IEnumerable<(string CookieName, string ProtectorPurpose, CookieDefaultOverride? Override)> encryptedCookies)
    {
        var standard = standardCookies
            .Select(c => new CookieProfile(c.CookieName, c.Override))
            .ToList();
        var encrypted = encryptedCookies
            .Select(c => new CookieProfile(c.CookieName, c.ProtectorPurpose, c.Override))
            .ToList();

        app.PopulateCookieProfiles(standard, encrypted);
        return app;
    }

    /// <summary>
    /// Registers one or more pre-built unencrypted <see cref="CookieProfile"/> instances at startup.
    /// Must be called after <see cref="ServiceCollectionExtensions.AddCookieServices"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <param name="standardCookies">One or more <see cref="CookieProfile"/> instances to register as unencrypted profiles.</param>
    /// <returns>The application builder for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <see cref="CookieProfileDictionary"/> is not registered.</exception>
    /// <exception cref="InvalidOperationException">Thrown if a profile already exists for any cookie name.</exception>
    public static IApplicationBuilder PopulateStandardCookieProfiles(this IApplicationBuilder app,
        params IEnumerable<CookieProfile> standardCookies)
    {
        app.PopulateCookieProfiles(standardCookies, []);
        return app;
    }

    /// <summary>
    /// Registers one or more pre-built encrypted <see cref="CookieProfile"/> instances at startup.
    /// Must be called after <see cref="ServiceCollectionExtensions.AddCookieServices"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <param name="encryptedCookies">One or more <see cref="CookieProfile"/> instances to register as encrypted profiles.</param>
    /// <returns>The application builder for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <see cref="CookieProfileDictionary"/> is not registered.</exception>
    /// <exception cref="InvalidOperationException">Thrown if a profile already exists for any cookie name.</exception>
    public static IApplicationBuilder PopulateEncryptedCookieProfiles(this IApplicationBuilder app,
        params IEnumerable<CookieProfile> encryptedCookies)
    {
        app.PopulateCookieProfiles([], encryptedCookies);
        return app;
    }

    /// <summary>
    /// Registers both unencrypted and encrypted pre-built <see cref="CookieProfile"/> instances
    /// in the <see cref="CookieProfileDictionary"/> at startup. Throws if any profile cannot be saved
    /// (e.g. duplicate cookie name).
    /// Must be called after <see cref="ServiceCollectionExtensions.AddCookieServices"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <param name="standardCookies"><see cref="CookieProfile"/> instances to register as unencrypted profiles.</param>
    /// <param name="encryptedCookies"><see cref="CookieProfile"/> instances to register as encrypted profiles.</param>
    /// <returns>The application builder for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <see cref="CookieProfileDictionary"/> is not registered.</exception>
    /// <exception cref="InvalidOperationException">Thrown if a profile already exists for any cookie name.</exception>
    public static IApplicationBuilder PopulateCookieProfiles(this IApplicationBuilder app,
        IEnumerable<CookieProfile> standardCookies, IEnumerable<CookieProfile> encryptedCookies)
    {
        var profileDictionary = app.ApplicationServices.GetService<CookieProfileDictionary>();
        if (profileDictionary == null)
            throw new ArgumentNullException(nameof(app), 
                "CookieProfileDictionary is not registered. Call AddCookieServices() before PopulateCookieProfiles().");

        foreach (var profile in standardCookies)
        {
            var result = profileDictionary.TryCreateProfile(profile);
            if (!result)
                throw new InvalidOperationException(
                    $"Unable to create a standard cookie profile for '{profile.CookieName}'.");
        }

        foreach (var profile in encryptedCookies)
        {
            var result = profileDictionary.TryCreateProfile(profile);
            if (!result)
                throw new InvalidOperationException(
                    $"Unable to create an encrypted cookie profile for '{profile.CookieName}' with purpose protector: '{profile.ProtectorPurpose}'.");
        }

        return app;
    }

    #endregion


    #region Client Profiling

    /// <summary>
    /// Adds the request metadata middleware to the pipeline. Builds <see cref="ClientProfiling.Models.RequestMetadata"/>
    /// from each request (client IP, user agent, geolocation) and stores it in <see cref="Microsoft.AspNetCore.Http.HttpContext.Items"/>
    /// for downstream access via <see cref="ClientProfiling.HttpContextExtensions.GetRequestMetadata"/>.
    /// Must be called after <see cref="ServiceCollectionExtensions.AddClientProfiling"/>.
    /// Place early in the pipeline so downstream middleware and handlers can access the metadata.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for chaining.</returns>
    public static IApplicationBuilder UseRequestMetadata(this IApplicationBuilder app)
    {
        app.UseMiddleware<RequestMetadataMiddleware>();
        return app;
    }

    /// <summary>
    /// Adds the bot filter middleware to the pipeline. Blocks requests from detected bots
    /// unless they are in the <see cref="ClientProfiling.Models.Options.BotFilterOptions.AllowedBots"/> list.
    /// Must be registered after <see cref="UseRequestMetadata"/> as it depends on the
    /// <see cref="ClientProfiling.Models.RequestMetadata"/> stored in <see cref="Microsoft.AspNetCore.Http.HttpContext.Items"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for chaining.</returns>
    public static IApplicationBuilder UseBotFilter(this IApplicationBuilder app)
    {
        app.UseMiddleware<BotFilterMiddleware>();
        return app;
    }

    /// <summary>
    /// Adds both request metadata and bot filter middleware to the pipeline in the correct order.
    /// Equivalent to calling <see cref="UseRequestMetadata"/> followed by <see cref="UseBotFilter"/>.
    /// Must be called after <see cref="ServiceCollectionExtensions.AddClientProfiling"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for chaining.</returns>
    public static IApplicationBuilder UseClientProfiling(this IApplicationBuilder app)
    {
        app.UseRequestMetadata();
        app.UseBotFilter();
        return app;
    }

    #endregion


    #region Rate Limiting

    /// <summary>
    /// Adds the ASP.NET Core rate limiting middleware to the pipeline using the JC.Web policy.
    /// Only applies if rate limiting was enabled via <see cref="ServiceCollectionExtensions.AddRateLimiting"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for chaining.</returns>
    public static IApplicationBuilder UseRateLimiting(this IApplicationBuilder app)
    {
        var options = app.ApplicationServices.GetService<IOptions<RateLimitingOptions>>()?.Value;
        if (options is not { IsEnabled: true })
            return app;

        app.UseRateLimiter();

        return app;
    }

    #endregion


    #region SEO

    /// <summary>
    /// Serves the sitemap at the configured path (<c>/sitemap.xml</c> by default), splitting into
    /// numbered files behind an index once the URL count exceeds the configured maximum.
    /// Requires <see cref="ServiceCollectionExtensions.AddSitemap(IServiceCollection, IConfiguration?, Action{SitemapOptions}?)"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for chaining.</returns>
    /// <remarks>
    /// Register this <b>before</b> <see cref="UseBotFilter"/>. The bot filter blocks every detected
    /// crawler by default, and a sitemap exists solely for crawlers — the other way round, the
    /// search engines it was written for receive a 403.
    /// </remarks>
    public static IApplicationBuilder UseSitemap(this IApplicationBuilder app)
    {
        app.UseMiddleware<SitemapMiddleware>();
        return app;
    }

    /// <summary>
    /// Serves robots.txt at the configured path (<c>/robots.txt</c> by default).
    /// Requires <see cref="ServiceCollectionExtensions.AddRobots(IServiceCollection, IConfiguration?, Action{RobotsOptions}?)"/>.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for chaining.</returns>
    /// <remarks>
    /// Register this <b>before</b> <see cref="UseBotFilter"/>, for the same reason as the sitemap.
    /// A robots.txt crawlers cannot read tells them nothing, and some treat the failure as
    /// permission to crawl everything.
    /// </remarks>
    public static IApplicationBuilder UseRobots(this IApplicationBuilder app)
    {
        app.UseMiddleware<RobotsMiddleware>();
        return app;
    }

    /// <summary>
    /// Adds both SEO endpoints to the pipeline: the sitemap and robots.txt.
    /// </summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The application builder for chaining.</returns>
    /// <remarks>
    /// Place before <see cref="UseBotFilter"/> or <see cref="UseWebDefaults"/>, both of which
    /// register the bot filter.
    /// </remarks>
    public static IApplicationBuilder UseSeo(this IApplicationBuilder app)
    {
        app.UseSitemap();
        app.UseRobots();

        return app;
    }

    #endregion
}
