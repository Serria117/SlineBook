using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using SlineBook.Application.Common;
using SlineBook.Application.Persistence;
using SlineBook.Domain.Datasets;
using SlineBook.Infrastructure.Connections;

namespace SlineBook.Infrastructure.Persistence.DatasetDb;

public sealed class DatasetBackupService(
    ServerConnection connection,
    ILogger<DatasetBackupService> logger) : IDatasetBackupService
{
    private const string ManifestEntryName = "manifest.json";
    private const string DumpEntryName = "database.dump";
    private const int SupportedFormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public async Task<long> CreateBackupAsync(
        string databaseName,
        DatasetBackupManifest manifest,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        EnsureDatasetName(databaseName);
        var pgDump = PostgresToolsLocator.Find("pg_dump.exe")
            ?? throw new PostgresToolNotFoundException("pg_dump.exe");

        var conn = connection.GetConnectionParams();
        var tempDir = CreateTempDirectory();
        var tempDumpPath = Path.Combine(tempDir, DumpEntryName);
        var tempArchivePath = Path.Combine(tempDir, "backup.slinebak");

        try
        {
            await RunProcessAsync(
                pgDump,
                [
                    "--format=custom",
                    "--no-owner",
                    "--no-privileges",
                    $"--host={conn.Host}",
                    $"--port={conn.Port.ToString(CultureInfo.InvariantCulture)}",
                    $"--username={conn.Username}",
                    $"--file={tempDumpPath}",
                    databaseName,
                ],
                conn,
                cancellationToken);

            var sha256 = await ComputeSha256HexAsync(tempDumpPath, cancellationToken);
            var finalManifest = manifest with
            {
                AppVersion = AppVersion.Current,
                DumpSha256 = sha256,
            };

            await using (var archiveStream = File.Create(tempArchivePath))
            using (var archive = new ZipArchive(archiveStream, ZipArchiveMode.Create, leaveOpen: false))
            {
                var manifestEntry = archive.CreateEntry(ManifestEntryName, CompressionLevel.Optimal);
                await using (var entryStream = manifestEntry.Open())
                {
                    await JsonSerializer.SerializeAsync(entryStream, finalManifest, JsonOptions, cancellationToken);
                }

                // pg_dump custom format is already zlib-compressed, so store without double-compressing.
                archive.CreateEntryFromFile(tempDumpPath, DumpEntryName, CompressionLevel.NoCompression);
            }

            var destinationDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(destinationDir))
            {
                Directory.CreateDirectory(destinationDir);
            }

            File.Move(tempArchivePath, destinationPath, overwrite: true);
            return new FileInfo(destinationPath).Length;
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    public async Task<DatasetBackupManifest> ReadManifestAsync(
        string backupFilePath,
        bool verifyChecksum = false,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(backupFilePath))
        {
            throw new InvalidBackupFileException(AppMessages.BackupFileNotFound);
        }

        try
        {
            await using var stream = File.OpenRead(backupFilePath);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);

            var manifestEntry = archive.GetEntry(ManifestEntryName)
                ?? throw new InvalidBackupFileException(AppMessages.BackupFileInvalid);
            var dumpEntry = archive.GetEntry(DumpEntryName)
                ?? throw new InvalidBackupFileException(AppMessages.BackupFileInvalid);

            DatasetBackupManifest? manifest;
            await using (var manifestStream = manifestEntry.Open())
            {
                manifest = await JsonSerializer.DeserializeAsync<DatasetBackupManifest>(manifestStream, JsonOptions, cancellationToken);
            }

            if (manifest is null
                || manifest.FormatVersion != SupportedFormatVersion
                || manifest.Company is null
                || manifest.Dataset is null
                || string.IsNullOrWhiteSpace(manifest.Dataset.Alias))
            {
                throw new InvalidBackupFileException(AppMessages.BackupFileInvalid);
            }

            if (verifyChecksum && !string.IsNullOrWhiteSpace(manifest.DumpSha256))
            {
                await using var dumpStream = dumpEntry.Open();
                var actualHash = await ComputeSha256HexAsync(dumpStream, cancellationToken);
                if (!string.Equals(actualHash, manifest.DumpSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidBackupFileException(AppMessages.BackupChecksumMismatch);
                }
            }

            return manifest;
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidBackupFileException(AppMessages.BackupFileInvalid, ex);
        }
        catch (JsonException ex)
        {
            throw new InvalidBackupFileException(AppMessages.BackupFileInvalid, ex);
        }
    }

    public async Task RestoreDumpAsync(
        string backupFilePath,
        string targetDatabaseName,
        CancellationToken cancellationToken = default)
    {
        EnsureDatasetName(targetDatabaseName);
        var pgRestore = PostgresToolsLocator.Find("pg_restore.exe")
            ?? throw new PostgresToolNotFoundException("pg_restore.exe");

        await ReadManifestAsync(backupFilePath, verifyChecksum: true, cancellationToken);

        var conn = connection.GetConnectionParams();
        var tempDir = CreateTempDirectory();
        var tempDumpPath = Path.Combine(tempDir, DumpEntryName);

        try
        {
            await using (var stream = File.OpenRead(backupFilePath))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false))
            {
                var dumpEntry = archive.GetEntry(DumpEntryName)
                    ?? throw new InvalidBackupFileException(AppMessages.BackupFileInvalid);
                dumpEntry.ExtractToFile(tempDumpPath, overwrite: true);
            }

            await RunProcessAsync(
                pgRestore,
                [
                    "--no-owner",
                    "--no-privileges",
                    "--exit-on-error",
                    $"--host={conn.Host}",
                    $"--port={conn.Port.ToString(CultureInfo.InvariantCulture)}",
                    $"--username={conn.Username}",
                    $"--dbname={targetDatabaseName}",
                    tempDumpPath,
                ],
                conn,
                cancellationToken);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    private async Task RunProcessAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        PgConnectionParams conn,
        CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var arg in arguments)
        {
            psi.ArgumentList.Add(arg);
        }

        psi.Environment["PGPASSWORD"] = conn.Password;
        psi.Environment["PGSSLMODE"] = conn.SslMode;

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException($"Could not start '{Path.GetFileName(executablePath)}'.");

        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignore kill errors during cancellation.
            }

            throw;
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;

        if (process.ExitCode != 0)
        {
            var detail = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
            logger.LogError(
                "{Tool} exited with code {ExitCode}: {Detail}",
                Path.GetFileName(executablePath),
                process.ExitCode,
                detail.Trim());
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail)
                ? $"{Path.GetFileName(executablePath)} exited with code {process.ExitCode}."
                : detail.Trim());
        }
    }

    private static async Task<string> ComputeSha256HexAsync(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        return await ComputeSha256HexAsync(stream, cancellationToken);
    }

    private static async Task<string> ComputeSha256HexAsync(Stream stream, CancellationToken cancellationToken)
    {
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash);
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "SlineBook", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of temp files.
        }
    }

    private static void EnsureDatasetName(string databaseName)
    {
        if (!DatabaseNaming.IsValidDatasetDatabaseName(databaseName))
        {
            throw new ArgumentException($"Not a dataset database name: '{databaseName}'.", nameof(databaseName));
        }
    }
}
