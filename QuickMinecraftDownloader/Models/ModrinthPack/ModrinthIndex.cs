using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace QuickMinecraftDownloader.Models.ModrinthPack
{
    public class ModrinthIndex
    {
        [JsonPropertyName("formatVersion")]
        public int FormatVersion { get; set; }

        [JsonPropertyName("game")]
        public string Game { get; set; } = "";

        [JsonPropertyName("versionId")]
        public string VersionId { get; set; } = "";

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("dependencies")]
        public Dictionary<string, string> Dependencies { get; set; } = new();

        [JsonRequired]
        [JsonPropertyName("files")]
        public List<ModrinthFileEntry> Files { get; set; } = new();
    }

    
}