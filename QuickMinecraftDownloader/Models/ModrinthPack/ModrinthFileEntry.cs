using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace QuickMinecraftDownloader.Models.ModrinthPack
{
    
    public class ModrinthFileEntry
    {
        [JsonPropertyName("path")]
        public string Path { get; set; } = "";       // 如 "mods/sodium.jar"

        [JsonPropertyName("hashes")]
        public Dictionary<string, string> Hashes { get; set; } = new(); // sha1 / sha512

        [JsonPropertyName("downloads")]
        public List<string> Downloads { get; set; } = new(); // CDN 下载地址（可能有多个）

        [JsonPropertyName("fileSize")]
        public long FileSize { get; set; } = -1;

        [JsonPropertyName("env")]
        public ModrinthEnv? Env { get; set; }

        public string? Sha512 => Hashes != null && Hashes.TryGetValue("sha512", out var v) ? v : null;

        public string? Sha1 => Hashes != null && Hashes.TryGetValue("sha1", out var v) ? v : null;
    }

    public class ModrinthEnv
    {
        [JsonPropertyName("client")]
        public string Client { get; set; } = "required";   // required / optional / unsupported

        [JsonPropertyName("server")]
        public string Server { get; set; } = "required";
    }
}