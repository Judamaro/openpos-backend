// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Logging;

/// <summary>Serilog configuration with the PAN redaction pipeline.</summary>
public static class LoggingExtensions
{
    /// <summary>
    /// Serilog with the PAN redaction pipeline (enricher, destructuring policy and sink wrapper). Levels come from the
    /// <c>Serilog:MinimumLevel</c> configuration section.
    /// </summary>
    /// <param name="services">The service collection to extend.</param>
    /// <param name="configuration">Application configuration holding the <c>Serilog</c> section.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    public static IServiceCollection AddOpenPosLogging(this IServiceCollection services, IConfiguration configuration) =>
        services.AddLogging().AddSerilog((_, logger) => Configure(logger, configuration));

    /// <summary>Applies configuration, enrichers, the destructuring policy and the redacting sink to a logger configuration.</summary>
    /// <param name="logger">The logger configuration to extend.</param>
    /// <param name="configuration">Application configuration holding the <c>Serilog</c> section.</param>
    /// <returns>The same <paramref name="logger"/> configuration.</returns>
    public static LoggerConfiguration Configure(LoggerConfiguration logger, IConfiguration configuration)
    {
        var console = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss.fff} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}")
            .CreateLogger();

        return logger
            .ReadFrom.Configuration(configuration)
            .Enrich.FromLogContext()
            .Enrich.With<PanRedactingEnricher>()
            .Destructure.With<PanRedactingDestructuringPolicy>()
            .WriteTo.Sink(new PanRedactingSink(console));
    }

    /// <summary>Builds a standalone logger with the same redaction rules (used before the host exists).</summary>
    /// <param name="configuration">Application configuration holding the <c>Serilog</c> section.</param>
    /// <returns>The bootstrap logger.</returns>
    public static Serilog.ILogger CreateBootstrapLogger(IConfiguration configuration) =>
        Configure(new LoggerConfiguration(), configuration).CreateLogger();
}
