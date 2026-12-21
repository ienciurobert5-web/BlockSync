
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace BlockSync.Models
{
    public class ModrinthProject
    {
        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = "";

        [JsonPropertyName("slug")]
        public string Slug { get; set; } = "";

        [JsonPropertyName("title")]
        public string Title { get; set; } = "";

        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        [JsonPropertyName("author")]
        public string Author { get; set; } = "";

        [JsonPropertyName("icon_url")]
        public string IconUrl { get; set; } = "";

        [JsonPropertyName("downloads")]
        public long Downloads { get; set; }

        [JsonPropertyName("categories")]
        public List<string> Categories { get; set; } = new();

        [JsonPropertyName("versions")]
        public List<string> Versions { get; set; } = new();

        [JsonPropertyName("environment")]
        public List<string> Environment { get; set; } = new();
    }
}
