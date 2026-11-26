using EngramaCoreStandar.Extensions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MudBlazor.Services;
using OficinaIA.PWA;
using OficinaIA.PWA.Helpers;
using OficinaIA.PWA.Modules.OficinaModulo.Utiles;
using OficinaIA.PWA.Shared.Workspace;
using System;
using System.Net.Http;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Hosted Blazor WASM + Azure App Service: mismo origen automático en local y en https://<app>.azurewebsites.net/
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

builder.Services.AddMudServices();
builder.Services.AddScoped<LoadingState>();
builder.Services.AddEngramaDependenciesBlazor();
builder.Services.AddSingleton<WorkspaceService>();
builder.Services.AddScoped<MainOficina>();

await builder.Build().RunAsync();
