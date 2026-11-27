using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Piston.Client;
using Piston.Client.Auth;
using Piston.SharedUI;
using Piston.Web.Auth;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// ApiBaseUrl comes from wwwroot/appsettings*.json. Empty = the API serves this PWA (same origin).
var apiBaseUrl = builder.Configuration["ApiBaseUrl"];
var baseUri = string.IsNullOrWhiteSpace(apiBaseUrl)
    ? new Uri(builder.HostEnvironment.BaseAddress)
    : new Uri(apiBaseUrl);

builder.Services.AddSingleton<ITokenStore, BrowserTokenStore>(); // before AddPistonClient (it only adds a fallback)
builder.Services.AddPistonUi();
builder.Services.AddPistonClient(baseUri);

await builder.Build().RunAsync();
