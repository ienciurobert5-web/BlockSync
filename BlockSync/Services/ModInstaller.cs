
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using BlockSync.Models;

namespace BlockSync.Services
{
    public class ModInstaller
    {
        private readonly HttpClient httpClient = new();

        public Task<string> InstallAsync(
            ModrinthVersion version,
            string gameDirectory)
        {
            return InstallAsync(
                version,
                gameDirectory,
                null,
                null,
                null,
                CancellationToken.None);
        }

        public async Task<string> InstallAsync(
            ModrinthVersion version,
            string gameDirectory,
            string? expectedFileName,
            string? expectedSha256,
            IProgress<(long BytesReceived, long? TotalBytes)>? progress,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(version);

            if (string.IsNullOrWhiteSpace(gameDirectory))
                throw new Exception("No game directory was provided.");

            string gameRoot = Path.GetFullPath(gameDirectory);

            if (!Directory.Exists(gameRoot))
                throw new DirectoryNotFoundException(
                    "The selected Minecraft directory does not exist.");

            var file = version.Files.FirstOrDefault(x => x.Primary)
                       ?? version.Files.FirstOrDefault();

            if (file == null)
                throw new Exception("This version has no downloadable file.");

            if (!Uri.TryCreate(file.Url, UriKind.Absolute, out var downloadUri)
                || downloadUri.Scheme != Uri.UriSchemeHttps
                || !downloadUri.Host.Equals(
                    "cdn.modrinth.com",
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception(
                    "The download URL is not a trusted Modrinth CDN URL.");
            }

            string fileName = string.IsNullOrWhiteSpace(expectedFileName)
                ? Path.GetFileName(file.FileName)
                : expectedFileName;

            if (string.IsNullOrWhiteSpace(fileName)
                || Path.GetFileName(fileName) != fileName
                || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || !fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception("Invalid mod filename.");
            }

            if (!string.IsNullOrWhiteSpace(expectedSha256)
                && (expectedSha256.Length != 64
                    || !expectedSha256.All(Uri.IsHexDigit)))
            {
                throw new Exception("The manifest SHA-256 hash is invalid.");
            }

            if (file.Hashes == null)
                throw new Exception("Modrinth did not provide file hashes.");

            file.Hashes.TryGetValue("sha512", out string? expectedSha512);
            file.Hashes.TryGetValue("sha1", out string? expectedSha1);

            if (string.IsNullOrWhiteSpace(expectedSha512)
                && string.IsNullOrWhiteSpace(expectedSha1))
            {
                throw new Exception(
                    "Modrinth did not provide a supported verification hash.");
            }

            string modsDirectory = Path.GetFullPath(
                Path.Combine(gameRoot, "mods"));

            string expectedPrefix = gameRoot.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            if (!modsDirectory.StartsWith(
                expectedPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception("Invalid installation directory.");
            }

            Directory.CreateDirectory(modsDirectory);

            if ((File.GetAttributes(modsDirectory)
                & FileAttributes.ReparsePoint) != 0)
            {
                throw new Exception(
                    "The mods directory cannot be a symbolic link.");
            }

            string destination = Path.Combine(modsDirectory, fileName);
            string temporary = destination + "." +
                Guid.NewGuid().ToString("N") + ".download";

            string? backup = null;
            bool originalMoved = false;

            try
            {
                // Download and verify. All streams are closed
                // before attempting to move the temporary file.
                using (HttpResponseMessage response = await httpClient.GetAsync(
                    downloadUri,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken))
                {
                    response.EnsureSuccessStatusCode();

                    long? totalBytes = response.Content.Headers.ContentLength;

                    await using Stream input =
                        await response.Content.ReadAsStreamAsync(
                            cancellationToken);

                    using (IncrementalHash sha256 =
                        IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                    using (IncrementalHash? sha512 =
                        string.IsNullOrWhiteSpace(expectedSha512)
                            ? null
                            : IncrementalHash.CreateHash(HashAlgorithmName.SHA512))
                    using (IncrementalHash? sha1 =
                        string.IsNullOrWhiteSpace(expectedSha1)
                            ? null
                            : IncrementalHash.CreateHash(HashAlgorithmName.SHA1))
                    {
                        await using (FileStream output = new(
                            temporary,
                            FileMode.CreateNew,
                            FileAccess.Write,
                            FileShare.None,
                            128 * 1024,
                            FileOptions.Asynchronous |
                            FileOptions.SequentialScan))
                        {
                            byte[] buffer = new byte[128 * 1024];
                            long received = 0;

                            while (true)
                            {
                                cancellationToken.ThrowIfCancellationRequested();

                                int count = await input.ReadAsync(
                                    buffer.AsMemory(0, buffer.Length),
                                    cancellationToken);

                                if (count == 0)
                                    break;

                                await output.WriteAsync(
                                    buffer.AsMemory(0, count),
                                    cancellationToken);

                                sha256.AppendData(buffer, 0, count);
                                sha512?.AppendData(buffer, 0, count);
                                sha1?.AppendData(buffer, 0, count);

                                received += count;
                                progress?.Report((received, totalBytes));
                            }

                            await output.FlushAsync(cancellationToken);
                        }

                        string actualSha256 = Convert.ToHexString(
                            sha256.GetHashAndReset()).ToLowerInvariant();

                        if (!string.IsNullOrWhiteSpace(expectedSha256)
                            && !actualSha256.Equals(
                                expectedSha256,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            throw new Exception(
                                "BlockHost SHA-256 verification failed. Installation cancelled.");
                        }

                        if (sha512 != null)
                        {
                            string actual = Convert.ToHexString(
                                sha512.GetHashAndReset()).ToLowerInvariant();

                            if (!actual.Equals(
                                expectedSha512,
                                StringComparison.OrdinalIgnoreCase))
                            {
                                throw new Exception(
                                    "Modrinth SHA-512 verification failed.");
                            }
                        }

                        if (sha1 != null)
                        {
                            string actual = Convert.ToHexString(
                                sha1.GetHashAndReset()).ToLowerInvariant();

                            if (!actual.Equals(
                                expectedSha1,
                                StringComparison.OrdinalIgnoreCase))
                            {
                                throw new Exception(
                                    "Modrinth SHA-1 verification failed.");
                            }
                        }
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                }

                // Replace the destination only after verification
                // and after the download streams have been disposed.
                if (File.Exists(destination))
                {
                    backup = destination + ".backup-" +
                        Guid.NewGuid().ToString("N");

                    File.Move(destination, backup);
                    originalMoved = true;
                }

                try
                {
                    File.Move(temporary, destination);
                    originalMoved = false;
                }
                catch
                {
                    if (originalMoved && backup != null
                        && File.Exists(backup))
                    {
                        File.Move(backup, destination);
                        originalMoved = false;
                    }

                    throw;
                }

                return destination;
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }
    }
}
