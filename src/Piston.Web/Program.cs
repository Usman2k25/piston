using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Piston.Client;
using Piston.SharedUI;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// ApiBaseUrl comes from wwwroot/appsettings*.json. Empty = the API serves this PWA (same origin).
var apiBaseUrl = builder.Configuration["ApiBaseUrl"];
var baseUri = string.IsNullOrWhiteSpace(apiBaseUrl)
    ? new Uri(builder.HostEnvironment.BaseAddress)
    : new Uri(apiBaseUrl);

builder.Services.AddPistonUi();
builder.Services.AddPistonClient(baseUri);

await builder.Build().RunAsync();
