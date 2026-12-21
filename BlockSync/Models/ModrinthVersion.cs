
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace BlockSync.Models
{
    public class ModrinthVersion
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = "";

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("version_number")]
        public string VersionNumber { get; set; } = "";

        [JsonPropertyName("game_versions")]
        public List<string> GameVersions { get; set; } = new();

        [JsonPropertyName("loaders")]
        public List<string> Loaders { get; set; } = new();

        [JsonPropertyName("version_type")]
        public string VersionType { get; set; } = "";

        [JsonPropertyName("files")]
        public List<ModrinthFile> Files { get; set; } = new();

        [JsonPropertyName("dependencies")]
        public List<ModrinthDependency> Dependencies { get; set; } = new();

        [JsonIgnore]
        public string DisplayName =>
            $"{VersionNumber} ({VersionType})";
    }

    public class ModrinthFile
    {
        [JsonPropertyName("filename")]
        public string FileName { get; set; } = "";

        [JsonPropertyName("url")]
        public string Url { get; set; } = "";

        [JsonPropertyName("primary")]
        public bool Primary { get; set; }

        [JsonPropertyName("hashes")]
        public Dictionary<string, string> Hashes { get; set; } = new();
    }

    public class ModrinthDependency
    {
        [JsonPropertyName("project_id")]
        public string? ProjectId { get; set; }

        [JsonPropertyName("version_id")]
        public string? VersionId { get; set; }

        [JsonPropertyName("dependency_type")]
        public string DependencyType { get; set; } = "";
    }
}
