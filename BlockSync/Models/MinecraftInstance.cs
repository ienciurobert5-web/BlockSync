
namespace BlockSync.Models
{
    public class MinecraftInstance
    {
        public int ProcessId { get; set; }
        public string GameDirectory { get; set; } = "";
        public string Launcher { get; set; } = "Unknown";
        public string ProcessName { get; set; } = "";
        public string DisplayName =>
            $"{Launcher} — {GameDirectory}";
    }
}
