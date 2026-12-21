using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BlockSync.Models;

namespace BlockSync.Services
{
    public sealed class ManifestReader
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public async Task<BlockSyncManifest> LoadAsync(
            string manifestPath,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(manifestPath))
                throw new ArgumentException("A manifest path is required.", nameof(manifestPath));

            string fullPath = Path.GetFullPath(manifestPath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("The BlockSync manifest could not be found.", fullPath);

            await using FileStream stream = new(
                fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 64 * 1024, useAsync: true);

            BlockSyncManifest? manifest;
            try
            {
                manifest = await JsonSerializer.DeserializeAsync<BlockSyncManifest>(
                    stream, JsonOptions, cancellationToken);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException(
                    "The manifest is not valid JSON or does not match the BlockSync format.", ex);
            }

            if (manifest == null)
                throw new InvalidDataException("The manifest is empty.");

            Validate(manifest);
            return manifest;
        }

        private static void Validate(BlockSyncManifest manifest)
        {
            if (manifest.SchemaVersion != 1)
                throw new InvalidDataException(
                    $"Manifest schema version {manifest.SchemaVersion} is not supported. Supported version: 1.");

            if (string.IsNullOrWhiteSpace(manifest.ServerId))
                throw new InvalidDataException("The manifest is missing its server ID.");

            if (string.IsNullOrWhiteSpace(manifest.MinecraftVersion))
                throw new InvalidDataException("The manifest is missing its Minecraft version.");

            if (manifest.Mods == null)
                throw new InvalidDataException("The manifest mod list is missing.");

            HashSet<string> fileNames = new(StringComparer.OrdinalIgnoreCase);

            foreach (BlockSyncMod? mod in manifest.Mods)
            {
                if (mod == null)
                    throw new InvalidDataException("The manifest contains an empty mod entry.");

                if (string.IsNullOrWhiteSpace(mod.FileName) ||
                    !string.Equals(Path.GetFileName(mod.FileName), mod.FileName, StringComparison.Ordinal) ||
                    mod.FileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !mod.FileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        $"The manifest contains an invalid mod filename: '{mod.FileName}'.");
                }

                if (!fileNames.Add(mod.FileName))
                    throw new InvalidDataException(
                        $"The manifest contains duplicate mod filename '{mod.FileName}'.");

                if (mod.SizeBytes < 0)
                    throw new InvalidDataException(
                        $"The manifest contains an invalid file size for '{mod.FileName}'.");

                if (mod.Sha256 == null || mod.Sha256.Length != 64 ||
                    !mod.Sha256.All(Uri.IsHexDigit))
                {
                    throw new InvalidDataException(
                        $"The manifest contains an invalid SHA-256 hash for '{mod.FileName}'.");
                }

                mod.Dependencies ??= new List<BlockSyncDependency>();
            }
        }
    }
}
