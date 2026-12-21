
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using BlockSync.Models;

namespace BlockSync.Providers
{
    public class ModrinthProvider
    {
        private readonly HttpClient httpClient = new();

        public ModrinthProvider()
        {
            httpClient.DefaultRequestHeaders.TryAddWithoutValidation(
                "User-Agent",
                "BlockSync/0.1.0 (contact: ienciurobert5-web)"
            );
        }

        public async Task<List<ModrinthProject>> SearchModsAsync(
            string query,
            string? gameVersion = null,
            string? loader = null,
            int limit = 30)
        {
            var facets = new List<List<string>>
            {
                new() { "project_type:mod" }
            };

            if (!string.IsNullOrWhiteSpace(gameVersion))
                facets.Add(new() { $"versions:{gameVersion}" });

            if (!string.IsNullOrWhiteSpace(loader))
                facets.Add(new()
                {
                    $"categories:{loader.ToLowerInvariant()}"
                });

            string facetJson = JsonSerializer.Serialize(facets);

            string index = string.IsNullOrWhiteSpace(query)
                ? "downloads"
                : "relevance";

            string url =
                "https://api.modrinth.com/v2/search" +
                $"?query={Uri.EscapeDataString(query ?? "")}" +
                $"&facets={Uri.EscapeDataString(facetJson)}" +
                $"&limit={Math.Clamp(limit, 1, 100)}" +
                $"&index={index}";

            using var response = await httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            await using var stream =
                await response.Content.ReadAsStreamAsync();

            var result =
                await JsonSerializer.DeserializeAsync<SearchResponse>(
                    stream,
                    JsonOptions());

            return result?.Hits ?? new();
        }

        public async Task<List<ModrinthVersion>> GetVersionsAsync(
            string projectId,
            string gameVersion,
            string loader)
        {
            string loaders = JsonSerializer.Serialize(
                new[] { loader.ToLowerInvariant() });

            string versions = JsonSerializer.Serialize(
                new[] { gameVersion });

            string url =
                $"https://api.modrinth.com/v2/project/{Uri.EscapeDataString(projectId)}/version" +
                $"?loaders={Uri.EscapeDataString(loaders)}" +
                $"&game_versions={Uri.EscapeDataString(versions)}";

            using var response = await httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            await using var stream =
                await response.Content.ReadAsStreamAsync();

            return await JsonSerializer.DeserializeAsync<List<ModrinthVersion>>(
                stream, JsonOptions()) ?? new();
        }

        private static JsonSerializerOptions JsonOptions()
        {
            return new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };
        }

        private class SearchResponse
        {
            [JsonPropertyName("hits")]
            public List<ModrinthProject> Hits { get; set; } = new();
        }
    }
}
