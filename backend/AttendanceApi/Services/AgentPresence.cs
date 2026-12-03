namespace AttendanceApi.Services;

// Agents heartbeat every minute; missing two in a row means the service, the PC or
// the site's internet is down. One definition, shared by the agent list and by
// processing jobs deciding whether to wait for an agent.
public static class AgentPresence
{
    public static readonly TimeSpan OnlineThreshold = TimeSpan.FromMinutes(2);

    public static bool IsOnline(DateTime? lastSeenAt, DateTime nowUtc) =>
        lastSeenAt is { } seen && nowUtc - seen <= OnlineThreshold;
}
