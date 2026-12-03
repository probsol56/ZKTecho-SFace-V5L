using Microsoft.Extensions.Options;
using SiteAgent;
using SiteAgent.Devices;
using SiteAgent.Server;

var builder = Host.CreateApplicationBuilder(args);

// Runs as a Windows service when started by the SCM, and as a console app when run
// by hand - handy for a first test at a site before installing.
builder.Services.AddWindowsService(o => o.ServiceName = "SfplSiteAgent");

builder.Services
    .AddOptions<AgentOptions>()
    .Bind(builder.Configuration.GetSection(AgentOptions.Section))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<AgentOptions>, AgentOptionsValidator>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<CursorStore>();

var useSimulator = builder.Configuration.GetValue<bool>($"{AgentOptions.Section}:{nameof(AgentOptions.UseSimulator)}");
if (useSimulator)
{
    builder.Services.AddSingleton<IDeviceReader, SimulatedDeviceReader>();
}
else
{
    builder.Services.AddSingleton<IDeviceReader, ZkemkeeperDeviceReader>();
}

builder.Services.AddHttpClient<ServerClient>();
builder.Services.AddHostedService<AgentWorker>();

var host = builder.Build();
host.Run();
