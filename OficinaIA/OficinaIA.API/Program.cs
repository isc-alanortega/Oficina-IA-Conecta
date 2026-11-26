using EngramaCoreStandar.Extensions;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.FileProviders;
using OficinaIA.API.EngramaLevels.Domain.Core;
using OficinaIA.API.EngramaLevels.Domain.Interfaces;
using OficinaIA.API.EngramaLevels.Infrastructure.Interfaces;
using OficinaIA.API.EngramaLevels.Infrastructure.Repository;
using OficinaIA.API.Hubs;
using OficinaIA.API.Services;
using System;
using System.IO;
using System.Reflection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddHealthChecks();

builder.Services.AddSignalR(options =>
{
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(45);
    options.MaximumReceiveMessageSize = 256 * 1024;
});

// Servicios Core de PlantillaPWA + OficinaIA
builder.Services.AddScoped<ITestDomain, TestDomain>();
builder.Services.AddScoped<ITestRepository, TestRepository>();

builder.Services.AddSingleton<OficinaLiveStateService>();
builder.Services.AddSingleton<AutonomousPatrolTrigger>();
builder.Services.AddScoped<IOficinaRepository, OficinaRepository>();
builder.Services.AddScoped<BossSmtpNotificationService>();
builder.Services.AddSingleton<OfiaCampusStore>();
builder.Services.AddScoped<IOficinaDomain, CursorOficinaDomain>();

builder.Services.AddEngramaDependenciesAPI();

builder.Services.AddSwaggerGen(options =>
{
    var xmlFilename = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var path = Path.Combine(AppContext.BaseDirectory, xmlFilename);
    if (File.Exists(path))
        options.IncludeXmlComments(path);
});

var app = builder.Build();

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.UseWebAssemblyDebugging();
}

app.UseCors(x => x
    .AllowAnyMethod()
    .AllowAnyHeader()
    .SetIsOriginAllowed(_ => true)
    .AllowCredentials());

app.UseHttpsRedirection();
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
var vistaCursor = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "..", "cursor", "vista"));
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(vistaCursor),
    RequestPath = "/js/cursor"
});
app.UseWebSockets();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllers();
app.MapHub<OficinaHub>("/hubs/oficina");
app.MapFallbackToFile("index.html");

app.Run();
