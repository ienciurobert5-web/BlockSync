using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using BlockSync.Models;

namespace BlockSync.Services
{
    /// <summary>
    /// Read-only first-stage sync engine. It compares a local instance's mods folder
    /// with a BlockHost manifest and never downloads, overwrites, or deletes files.
    /// </summary>
    public sealed class SyncComparisonService
    {
        public async Task<SyncComparisonResult> CompareAsync(
            BlockSyncManifest manifest,
            string gameDirectory,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(manifest);

            if (string.IsNullOrWhiteSpace(gameDirectory))
                throw new ArgumentException("A Minecraft game directory is required.", nameof(gameDirectory));

            string gameRoot = Path.GetFullPath(gameDirectory);
            if (!Directory.Exists(gameRoot))
                throw new DirectoryNotFoundException(
                    "The selected Minecraft instance directory does not exist.");

            string modsDirectory = Path.GetFullPath(Path.Combine(gameRoot, "mods"));
            string expectedPrefix = gameRoot.TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            if (!modsDirectory.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The resolved mods directory is outside the selected Minecraft instance.");

            Dictionary<string, string> localFiles = new(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(modsDirectory))
            {
                foreach (string path in Directory.EnumerateFiles(
                    modsDirectory, "*.jar", SearchOption.TopDirectoryOnly))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    FileInfo info = new(path);
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;

                    localFiles[info.Name] = path;
                }
            }

            List<SyncFileComparison> comparisons = new();
            HashSet<string> expectedNames = new(StringComparer.OrdinalIgnoreCase);

            foreach (BlockSyncMod requiredMod in manifest.Mods)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Server-only files are not part of the client manifest requirements.
                if (string.Equals(requiredMod.ClientPolicy, "server-only", StringComparison.OrdinalIgnoreCase))
                    continue;

                expectedNames.Add(requiredMod.FileName);

                if (!localFiles.TryGetValue(requiredMod.FileName, out string? localPath))
                {
                    comparisons.Add(new SyncFileComparison
                    {
                        Status = SyncFileStatus.Missing,
                        FileName = requiredMod.FileName,
                        Title = GetTitle(requiredMod),
                        ProjectId = requiredMod.ProjectId,
                        VersionId = requiredMod.VersionId,
                        ExpectedSha256 = requiredMod.Sha256
                    });
                    continue;
                }

                string actualHash;
                await using (FileStream stream = new(
                    localPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                    bufferSize: 128 * 1024, useAsync: true))
                {
                    byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken);
                    actualHash = Convert.ToHexString(hash).ToLowerInvariant();
                }

                bool matches = actualHash.Equals(
                    requiredMod.Sha256, StringComparison.OrdinalIgnoreCase);

                comparisons.Add(new SyncFileComparison
                {
                    Status = matches ? SyncFileStatus.Matching : SyncFileStatus.Modified,
                    FileName = requiredMod.FileName,
                    Title = GetTitle(requiredMod),
                    ProjectId = requiredMod.ProjectId,
                    VersionId = requiredMod.VersionId,
                    ExpectedSha256 = requiredMod.Sha256,
                    ActualSha256 = actualHash,
                    LocalPath = localPath
                });
            }

            foreach (KeyValuePair<string, string> local in localFiles.OrderBy(
                x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (expectedNames.Contains(local.Key))
                    continue;

                comparisons.Add(new SyncFileComparison
                {
                    Status = SyncFileStatus.Extra,
                    FileName = local.Key,
                    Title = Path.GetFileNameWithoutExtension(local.Key),
                    LocalPath = local.Value
                });
            }

            return new SyncComparisonResult
            {
                ServerId = manifest.ServerId,
                ServerName = manifest.ServerName,
                MinecraftVersion = manifest.MinecraftVersion,
                Software = manifest.Software,
                LoaderVersion = manifest.LoaderVersion,
                LocalModsDirectory = modsDirectory,
                ComparedAtUtc = DateTimeOffset.UtcNow,
                Files = comparisons
            };
        }

        private static string GetTitle(BlockSyncMod mod)
        {
            return string.IsNullOrWhiteSpace(mod.Title)
                ? Path.GetFileNameWithoutExtension(mod.FileName)
                : mod.Title;
        }
    }
}
