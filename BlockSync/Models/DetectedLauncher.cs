
namespace BlockSync.Models
{
    public class DetectedLauncher
    {
        public string Name { get; set; } = "";
        public int ProcessId { get; set; }
        public bool IsRunning { get; set; }
    }
}
