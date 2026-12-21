
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BlockSync.Models;

namespace BlockSync.Services
{
    public sealed class ModStagingResult
    {
        public string GameDirectory { get; init; } = "";
        public string StagingDirectory { get; init; } = "";
        public List<string> StagedFiles { get; init; } = new();
    }

    public sealed class ModStagingService
    {
        private readonly SyncDownloadCoordinator coordinator = new();

        public async Task<ModStagingResult> StageApprovedAsync(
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

            string fullGameDirectory = Path.GetFullPath(gameDirectory);

            if (!Directory.Exists(fullGameDirectory))
                throw new DirectoryNotFoundException(
                    "The Minecraft directory does not exist.");

            // Give each Minecraft instance its own staging directory.
            string normalizedPath = fullGameDirectory
                .TrimEnd(Path.DirectorySeparatorChar)
                .ToUpperInvariant();

            byte[] pathHash = SHA256.HashData(
                Encoding.UTF8.GetBytes(normalizedPath));

            string instanceId = Convert.ToHexString(pathHash)
                .ToLowerInvariant();

            string stagingDirectory = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "BlockSync",
                "Staging",
                instanceId);

            string stagingModsDirectory = Path.Combine(
                stagingDirectory,
                "mods");

            Directory.CreateDirectory(stagingModsDirectory);

            var approved = approvedFiles
                .Where(x =>
                    x.Status == SyncFileStatus.Missing ||
                    x.Status == SyncFileStatus.Modified)
                .ToList();

            if (approved.Count == 0)
            {
                return new ModStagingResult
                {
                    GameDirectory = fullGameDirectory,
                    StagingDirectory = stagingDirectory
                };
            }

            // Download into the staging directory, NOT Minecraft's mods folder.
            List<string> stagedFiles =
                await coordinator.DownloadApprovedAsync(
                    manifest,
                    approved,
                    stagingDirectory,
                    progress,
                    cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            // Ensure every returned file is actually inside the staging mods folder.
            foreach (string file in stagedFiles)
            {
                string fullFile = Path.GetFullPath(file);

                string prefix = Path.GetFullPath(stagingModsDirectory)
                    .TrimEnd(Path.DirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;

                if (!fullFile.StartsWith(
                    prefix,
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "A downloaded file was outside the staging directory.");
                }
            }

            return new ModStagingResult
            {
                GameDirectory = fullGameDirectory,
                StagingDirectory = stagingDirectory,
                StagedFiles = stagedFiles
            };
        }
    }
}
