using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SiteAgent.Devices;

namespace SiteAgent.Server;

// The key was rejected - revoked, rotated, or mistyped. Retrying will not help
// until an operator fixes the configuration, so the worker backs off loudly.
public class AgentUnauthorizedException() : Exception(
    "The server rejected this agent's API key (401). It may have been rotated or the agent removed - " +
    "copy a new key from the Site agents page into the service configuration.");

public class ServerClient
{
    // The server's per-request cap (AgentController.MaxRecordsPerRequest).
    public const int MaxRecordsPerRequest = 5000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient http;

    public ServerClient(HttpClient http, IOptions<AgentOptions> options)
    {
        this.http = http;
        var settings = options.Value;
        http.BaseAddress = new Uri(settings.ServerUrl.TrimEnd('/') + "/");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        http.Timeout = TimeSpan.FromMinutes(2);
    }

    public Task<HeartbeatResponse> HeartbeatAsync(
        string agentVersion, List<DeviceHealthReport> deviceHealth, CancellationToken ct) =>
        PostAsync<HeartbeatRequest, HeartbeatResponse>(
            "api/agent/heartbeat", new HeartbeatRequest(agentVersion, deviceHealth), ct);

    public async Task<int> UploadUsersAsync(int deviceId, IReadOnlyList<DeviceUser> users, CancellationToken ct)
    {
        var received = 0;
        foreach (var batch in users.Chunk(MaxRecordsPerRequest))
        {
            var response = await PostAsync<UsersRequest, UsersResponse>(
                "api/agent/users", new UsersRequest(deviceId, batch), ct);
            received += response.Received;
        }
        return received;
    }

    // Sent in timestamp order and in batches, so if the connection drops mid-way the
    // caller can still advance its cursor to the last batch the server confirmed.
    public async Task<PunchesResponse> UploadPunchesAsync(
        int deviceId, IReadOnlyList<DevicePunch> punches, Action<DateTime> onBatchStored, CancellationToken ct)
    {
        var total = new PunchesResponse(0, 0, 0, 0);
        foreach (var batch in punches.OrderBy(p => p.LocalTime).Chunk(MaxRecordsPerRequest))
        {
            var r = await PostAsync<PunchesRequest, PunchesResponse>(
                "api/agent/punches", new PunchesRequest(deviceId, batch), ct);
            total = new PunchesResponse(
                total.Received + r.Received, total.Inserted + r.Inserted,
                total.Rejected + r.Rejected, total.DayRowsWritten + r.DayRowsWritten);
            onBatchStored(batch[^1].LocalTime);
        }
        return total;
    }

    public async Task<List<AgentCommand>> TakeCommandsAsync(CancellationToken ct)
    {
        using var response = await http.GetAsync("api/agent/commands", ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<List<AgentCommand>>(Json, ct) ?? [];
    }

    public async Task ReportResultAsync(int commandId, bool success, string message, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(
            $"api/agent/commands/{commandId}/result", new CommandResultRequest(success, message), Json, ct);
        await EnsureSuccessAsync(response, ct);
    }

    private async Task<TResponse> PostAsync<TRequest, TResponse>(string path, TRequest body, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(path, body, Json, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<TResponse>(Json, ct)
            ?? throw new InvalidOperationException($"Empty response from {path}.");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new AgentUnauthorizedException();

        // 400/404/409 bodies are short, operator-readable reasons ("Gate A is not set
        // to connect through a Site Agent"). Cap the length in case it is not.
        var body = await response.Content.ReadAsStringAsync(ct);
        if (body.Length > 300) body = body[..300];
        throw new HttpRequestException(
            $"{(int)response.StatusCode} {response.ReasonPhrase} from {response.RequestMessage?.RequestUri?.AbsolutePath}: {body}",
            null,
            response.StatusCode);
    }
}
