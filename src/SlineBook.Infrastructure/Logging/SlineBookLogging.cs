using System.Globalization;
using Serilog;
using Serilog.Events;

namespace SlineBook.Infrastructure.Logging;

/// <summary>
/// Serilog configuration: daily rolling files in <c>%LOCALAPPDATA%\SlineBook\logs</c>, 30 days kept.
/// Connection strings and passwords must never be logged; use <c>NpgsqlConnectionStrings.Redact</c> when needed.
/// </summary>
public static class SlineBookLogging
{
    public static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlineBook", "logs");

    public static ILogger CreateLogger(bool verbose = false) =>
        new LoggerConfiguration()
            .MinimumLevel.Is(verbose ? LogEventLevel.Debug : LogEventLevel.Information)
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(LogDirectory, "slinebook-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                formatProvider: CultureInfo.InvariantCulture,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
}
