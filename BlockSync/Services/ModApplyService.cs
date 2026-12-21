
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
    public sealed class ModApplyResult
    {
        public List<string> AppliedFiles { get; init; } = new();
        public string BackupDirectory { get; init; } = "";
    }

    public sealed class ModApplyService
    {
        public async Task<ModApplyResult> ApplyAsync(
            BlockSyncManifest manifest,
            ModStagingResult staging,
            Func<string, bool> isInstanceRunning,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(manifest);
            ArgumentNullException.ThrowIfNull(staging);
            ArgumentNullException.ThrowIfNull(isInstanceRunning);

            string gameDirectory = Path.GetFullPath(staging.GameDirectory);
            string stagingMods = Path.GetFullPath(
                Path.Combine(staging.StagingDirectory, "mods"));

            if (!Directory.Exists(gameDirectory) ||
                !Directory.Exists(stagingMods))
                throw new DirectoryNotFoundException(
                    "The Minecraft or staging directory is missing.");

            if (isInstanceRunning(gameDirectory))
                throw new InvalidOperationException(
                    "Close Minecraft completely before applying mod updates.");

            string modsDirectory = Path.GetFullPath(
                Path.Combine(gameDirectory, "mods"));

            Directory.CreateDirectory(modsDirectory);

            if ((File.GetAttributes(modsDirectory) &
                 FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException(
                    "The Minecraft mods directory cannot be a symbolic link.");

            string backupDirectory = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "BlockSync",
                "Backups",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff"));

            Directory.CreateDirectory(backupDirectory);

            var applied = new List<string>();
            var transactions = new List<(string Destination, string? Backup)>();

            try
            {
                foreach (string stagedPath in staging.StagedFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string source = Path.GetFullPath(stagedPath);

                    string stagingPrefix = stagingMods.TrimEnd(
                        Path.DirectorySeparatorChar) +
                        Path.DirectorySeparatorChar;

                    if (!source.StartsWith(
                        stagingPrefix,
                        StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(
                            "A staged file is outside the staging mods directory.");

                    string fileName = Path.GetFileName(source);

                    if (string.IsNullOrWhiteSpace(fileName) ||
                        !fileName.EndsWith(".jar",
                            StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(
                            "Invalid staged mod filename.");

                    BlockSyncMod? mod = manifest.Mods.FirstOrDefault(x =>
                        string.Equals(x.FileName, fileName,
                            StringComparison.OrdinalIgnoreCase));

                    if (mod == null ||
                        string.IsNullOrWhiteSpace(mod.Sha256))
                        throw new InvalidOperationException(
                            $"No valid manifest hash exists for {fileName}.");

                    string actualHash;

                    await using (FileStream stream = new(
                        source, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        actualHash = Convert.ToHexString(
                            await SHA256.HashDataAsync(
                                stream, cancellationToken))
                            .ToLowerInvariant();
                    }

                    if (!actualHash.Equals(
                        mod.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(
                            $"Staged file verification failed: {fileName}");

                    string destination = Path.Combine(modsDirectory, fileName);
                    string temporary = destination + "." +
                        Guid.NewGuid().ToString("N") + ".install";

                    string? backup = null;

                    try
                    {
                        File.Copy(source, temporary, false);

                        if (File.Exists(destination))
                        {
                            backup = Path.Combine(
                                backupDirectory, fileName);

                            File.Copy(destination, backup, false);
                        }

                        transactions.Add((destination, backup));

                        cancellationToken.ThrowIfCancellationRequested();

                        File.Move(temporary, destination, true);

                        applied.Add(fileName);
                    }
                    finally
                    {
                        if (File.Exists(temporary))
                            File.Delete(temporary);
                    }
                }

                return new ModApplyResult
                {
                    AppliedFiles = applied,
                    BackupDirectory = backupDirectory
                };
            }
            catch
            {
                // Roll back changes in reverse order.
                foreach (var transaction in transactions.AsEnumerable().Reverse())
                {
                    try
                    {
                        if (transaction.Backup != null &&
                            File.Exists(transaction.Backup))
                        {
                            File.Copy(
                                transaction.Backup,
                                transaction.Destination,
                                true);
                        }
                        else if (File.Exists(transaction.Destination))
                        {
                            File.Delete(transaction.Destination);
                        }
                    }
                    catch
                    {
                        // Keep the backup for manual recovery if restoration fails.
                    }
                }

                throw;
            }
        }
    }
}
