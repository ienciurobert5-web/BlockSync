using System;
using System.Collections.Generic;
using System.Linq;

namespace BlockSync.Models
{
    public enum SyncFileStatus
    {
        Matching,
        Missing,
        Modified,
        Extra
    }

    public sealed class SyncFileComparison
    {
        public SyncFileStatus Status { get; init; }
        public string FileName { get; init; } = "";
        public string Title { get; init; } = "";
        public string ProjectId { get; init; } = "";
        public string VersionId { get; init; } = "";
        public string ExpectedSha256 { get; init; } = "";
        public string ActualSha256 { get; init; } = "";
        public string LocalPath { get; init; } = "";
    }

    public sealed class SyncComparisonResult
    {
        public string ServerId { get; init; } = "";
        public string ServerName { get; init; } = "";
        public string MinecraftVersion { get; init; } = "";
        public string Software { get; init; } = "";
        public string LoaderVersion { get; init; } = "";
        public string LocalModsDirectory { get; init; } = "";
        public DateTimeOffset ComparedAtUtc { get; init; }
        public List<SyncFileComparison> Files { get; init; } = new();

        public int MatchingCount => Files.Count(x => x.Status == SyncFileStatus.Matching);
        public int MissingCount => Files.Count(x => x.Status == SyncFileStatus.Missing);
        public int ModifiedCount => Files.Count(x => x.Status == SyncFileStatus.Modified);
        public int ExtraCount => Files.Count(x => x.Status == SyncFileStatus.Extra);
        public bool IsInSync => MissingCount == 0 && ModifiedCount == 0 && ExtraCount == 0;
    }
}
