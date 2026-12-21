
using System;
using System.Linq;
using BlockSync.Detection;

namespace BlockSync.Services
{
    public sealed class MinecraftProcessService
    {
        private readonly ProcessDetector detector = new();

        public bool IsInstanceRunning(string gameDirectory)
        {
            if (string.IsNullOrWhiteSpace(gameDirectory))
                return false;

            string targetDirectory =
                System.IO.Path.GetFullPath(gameDirectory)
                    .TrimEnd(
                        System.IO.Path.DirectorySeparatorChar,
                        System.IO.Path.AltDirectorySeparatorChar);

            return detector.DetectMinecraftInstances().Any(instance =>
            {
                if (string.IsNullOrWhiteSpace(instance.GameDirectory))
                    return false;

                string detectedDirectory =
                    System.IO.Path.GetFullPath(instance.GameDirectory)
                        .TrimEnd(
                            System.IO.Path.DirectorySeparatorChar,
                            System.IO.Path.AltDirectorySeparatorChar);

                return string.Equals(
                    targetDirectory,
                    detectedDirectory,
                    StringComparison.OrdinalIgnoreCase);
            });
        }
    }
}
