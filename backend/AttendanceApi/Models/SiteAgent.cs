namespace AttendanceApi.Models;

// One installed Site Agent: the Windows service at a location that reads that
// location's devices on its LAN and uploads to /api/agent/*. It only ever makes
// outbound calls, so sites need no inbound ports.
//
// The API key itself is never stored - only its SHA-256 hash, which is what an
// incoming key is looked up by. KeyPrefix is the first few characters, kept so
// operators can tell keys apart without seeing them.
public class SiteAgent
{
    public int Id { get; set; }
    public required string Name { get; set; }

    public int LocationId { get; set; }
    public Location? Location { get; set; }

    public required string ApiKeyHash { get; set; }
    public required string KeyPrefix { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public string? AgentVersion { get; set; }
}
