
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BlockSync.Models;
using BlockSync.Providers;

namespace BlockSync.Services
{
    public sealed class SyncDownloadProgress
    {
        public string FileName { get; init; } = "";
        public int CurrentFile { get; init; }
        public int TotalFiles { get; init; }
        public long BytesReceived { get; init; }
        public long? TotalBytes { get; init; }
    }

    public sealed class SyncDownloadCoordinator
    {
        private readonly ModrinthProvider provider;
        private readonly ModInstaller installer;

        public SyncDownloadCoordinator()
        {
            provider = new ModrinthProvider();
            installer = new ModInstaller();
        }

        public async Task<List<string>> DownloadApprovedAsync(
            BlockSyncManifest manifest,
            IEnumerable<SyncFileComparison> approvedFiles,
            string gameDirectory,
            IProgress<SyncDownloadProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(manifest);
            ArgumentNullException.ThrowIfNull(approvedFiles);

            if (string.IsNullOrWhiteSpace(gameDirectory))
                throw new ArgumentException("Minecraft directory is required.");

            var selected = approvedFiles
                .Where(x =>
                    x.Status == SyncFileStatus.Missing ||
                    x.Status == SyncFileStatus.Modified)
                .ToList();

            if (selected.Count == 0)
                return new List<string>();

            string loader = GetLoaderId(manifest.Software);

            var installedPaths = new List<string>();

            for (int i = 0; i < selected.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                SyncFileComparison comparison = selected[i];

                BlockSyncMod? mod = manifest.Mods.FirstOrDefault(x =>
                    string.Equals(
                        x.FileName,
                        comparison.FileName,
                        StringComparison.OrdinalIgnoreCase));

                if (mod == null)
                {
                    throw new InvalidOperationException(
                        $"'{comparison.FileName}' is not present in the server manifest.");
                }

                if (string.IsNullOrWhiteSpace(mod.ProjectId) ||
                    string.IsNullOrWhiteSpace(mod.VersionId))
                {
                    throw new InvalidOperationException(
                        $"'{mod.FileName}' has no Modrinth project/version metadata. " +
                        "BlockSync cannot safely identify its exact download.");
                }

                if (!string.Equals(
                    mod.ProjectId,
                    comparison.ProjectId,
                    StringComparison.Ordinal) ||
                    !string.Equals(
                    mod.VersionId,
                    comparison.VersionId,
                    StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"The comparison metadata for '{mod.FileName}' does not match the manifest.");
                }

                if (string.IsNullOrWhiteSpace(mod.Sha256) ||
                    mod.Sha256.Length != 64 ||
                    !mod.Sha256.All(Uri.IsHexDigit))
                {
                    throw new InvalidOperationException(
                        $"'{mod.FileName}' has an invalid SHA-256 hash in the manifest.");
                }

                progress?.Report(new SyncDownloadProgress
                {
                    FileName = mod.FileName,
                    CurrentFile = i + 1,
                    TotalFiles = selected.Count
                });

                var versions = await provider.GetVersionsAsync(
                    mod.ProjectId,
                    manifest.MinecraftVersion,
                    loader);

                cancellationToken.ThrowIfCancellationRequested();

                var exactVersion = versions.FirstOrDefault(x =>
                    string.Equals(
                        x.Id,
                        mod.VersionId,
                        StringComparison.Ordinal));

                if (exactVersion == null)
                {
                    throw new InvalidOperationException(
                        $"The exact version for '{mod.FileName}' was not found " +
                        $"for Minecraft {manifest.MinecraftVersion} ({loader}). " +
                        "BlockSync will not substitute a different version.");
                }

                var fileProgress = new Progress<(long BytesReceived, long? TotalBytes)>(
                    value =>
                    {
                        progress?.Report(new SyncDownloadProgress
                        {
                            FileName = mod.FileName,
                            CurrentFile = i + 1,
                            TotalFiles = selected.Count,
                            BytesReceived = value.BytesReceived,
                            TotalBytes = value.TotalBytes
                        });
                    });

                string installedPath = await installer.InstallAsync(
                    exactVersion,
                    gameDirectory,
                    mod.FileName,
                    mod.Sha256,
                    fileProgress,
                    cancellationToken);

                installedPaths.Add(installedPath);
            }

            return installedPaths;
        }

        private static string GetLoaderId(string software)
        {
            return software.Trim().ToLowerInvariant() switch
            {
                "fabric" => "fabric",
                "quilt" => "quilt",
                "forge" => "forge",
                "neoforge" => "neoforge",

                _ => throw new NotSupportedException(
                    $"The server software '{software}' is not supported for mod downloads.")
            };
        }
    }
}
