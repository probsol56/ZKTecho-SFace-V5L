using AttendanceApi.Data;
using AttendanceApi.Models;
using AttendanceApi.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;

// "AttendanceApi user ..." manages IT logins from the command line (see UserCommand)
// instead of starting the web server. Its arguments are not configuration.
var isUserCommand = UserCommand.IsUserCommand(args);

// A Windows service starts in System32, so appsettings*.json would not be found
// relative to the working directory - anchor the content root to the exe instead.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = isUserCommand ? [] : args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
});

// No-op unless started by the Service Control Manager; then it reports start/stop to
// Windows and logs to Event Viewer (Application, source "AttendanceApi").
builder.Services.AddWindowsService(options => options.ServiceName = "SfplAttendanceApi");

// The command line is an interactive prompt; EF's SQL logging would bury it. Errors
// still surface as exceptions.
if (isUserCommand) builder.Logging.ClearProviders();

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddDbContext<AttendanceDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddScoped<IZkDeviceClient, ZkemkeeperDeviceClient>();
builder.Services.AddScoped<DeviceSyncService>();
builder.Services.AddScoped<DeviceTemplateTransferService>();
builder.Services.AddScoped<AdmsTemplateService>();
builder.Services.AddScoped<AttendanceDayService>();
builder.Services.AddScoped<AgentCommandService>();
builder.Services.AddScoped<ProcessJobService>();
builder.Services.AddScoped<ProcessJobRunner>();
builder.Services.AddSingleton<ProcessJobQueue>();
builder.Services.AddHostedService<ProcessJobWorker>();
builder.Services.AddHostedService<DailyAttendanceFinalizerService>();

builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddScoped<UserAccountService>();

// Two kinds of caller. IT users (the web UI, via the Next.js server) use a session
// token - the default scheme. Site Agents use their API key, and their endpoints opt
// in with [Authorize(AuthenticationSchemes = AgentClaims.Scheme)].
builder.Services
    .AddAuthentication(UserClaims.Scheme)
    .AddScheme<AuthenticationSchemeOptions, UserSessionAuthenticationHandler>(UserClaims.Scheme, _ => { })
    .AddScheme<AuthenticationSchemeOptions, AgentAuthenticationHandler>(AgentClaims.Scheme, _ => { });

// Secure by default: every endpoint without its own [Authorize]/[AllowAnonymous]
// needs a signed-in IT user. The only anonymous ones are login and ADMS (/iclock),
// which terminals call without credentials.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder(UserClaims.Scheme).RequireAuthenticatedUser().Build());

var app = builder.Build();

// Fail at startup, not on the first request, when the server has no connection string.
// Checked after Build() so design-time tools (dotnet ef), which stop the host there,
// still work on a machine without one.
if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Default")))
{
    throw new InvalidOperationException(
        "ConnectionStrings:Default is not set. Use dotnet user-secrets in development, or the " +
        "ConnectionStrings__Default environment variable on a server (deploy/install-api-service.ps1 sets it).");
}

if (isUserCommand)
{
    Environment.ExitCode = await UserCommand.RunAsync(app.Services, args);
    return;
}

// Resolve the office timezone up front: BusinessTime.Zone is a static initializer, so
// a host without tzdata would otherwise fail deep inside the first request instead.
app.Logger.LogInformation("Business timezone resolved: {TimeZone}", BusinessTime.Zone.Id);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

// Log every /iclock/* request before auth/routing so we can see the exact path,
// query string, and status code sent by ADMS terminals (including unknown paths).
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/iclock"))
    {
        await next();
        app.Logger.LogInformation(
            "ADMS HTTP {Method} {Path}{QueryString} from {RemoteIp} -> {StatusCode}",
            context.Request.Method,
            context.Request.Path,
            context.Request.QueryString,
            context.Connection.RemoteIpAddress,
            context.Response.StatusCode);
        return;
    }

    await next();
});

// ZK terminals push to ADMS over plain HTTP and won't follow a redirect to
// HTTPS, so /iclock/* is exempted - everything else still gets redirected.
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/iclock"),
    branch => branch.UseHttpsRedirection());
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await app.RunAsync();
