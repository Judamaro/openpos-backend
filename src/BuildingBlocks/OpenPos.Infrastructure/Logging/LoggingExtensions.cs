// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace OpenPos.Infrastructure.Logging;

public static class LoggingExtensions
{
    /// <summary>
    /// Serilog with the PAN redaction pipeline (enricher, destructuring policy and sink wrapper). Levels come from the
    /// <c>Serilog:MinimumLevel</c> configuration section.
    /// </summary>
    public static IServiceCollection AddOpenPosLogging(this IServiceCollection services, IConfiguration configuration) =>
        services.AddLogging().AddSerilog((_, logger) => Configure(logger, configuration));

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
    public static ILogger CreateBootstrapLogger(IConfiguration configuration) =>
        Configure(new LoggerConfiguration(), configuration).CreateLogger();
}
