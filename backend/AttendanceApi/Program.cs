using AttendanceApi.Data;
using AttendanceApi.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddDbContext<AttendanceDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddScoped<IZkDeviceClient, ZkemkeeperDeviceClient>();
builder.Services.AddScoped<DeviceSyncService>();
builder.Services.AddScoped<DeviceTemplateTransferService>();
builder.Services.AddScoped<AttendanceDayService>();
builder.Services.AddScoped<AgentCommandService>();
builder.Services.AddScoped<ProcessJobService>();
builder.Services.AddScoped<ProcessJobRunner>();
builder.Services.AddSingleton<ProcessJobQueue>();
builder.Services.AddHostedService<ProcessJobWorker>();
builder.Services.AddHostedService<DailyAttendanceFinalizerService>();

// Only Site Agents authenticate today, so this is not a default scheme: endpoints
// opt in with [Authorize(AuthenticationSchemes = AgentClaims.Scheme)], and every
// other endpoint behaves exactly as before.
builder.Services
    .AddAuthentication()
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, AgentAuthenticationHandler>(
        AgentClaims.Scheme, _ => { });

var app = builder.Build();

// Resolve the office timezone up front: BusinessTime.Zone is a static initializer, so
// a host without tzdata would otherwise fail deep inside the first request instead.
app.Logger.LogInformation("Business timezone resolved: {TimeZone}", BusinessTime.Zone.Id);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// ZK terminals push to ADMS over plain HTTP and won't follow a redirect to
// HTTPS, so /iclock/* is exempted - everything else still gets redirected.
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/iclock"),
    branch => branch.UseHttpsRedirection());
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
