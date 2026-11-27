using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Piston.Contracts.System;

namespace Piston.Api.IntegrationTests;

/// <summary>Starts the real API in memory (no database needed yet) and checks the host wiring.</summary>
public class ApiHostTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Health_endpoint_returns_200()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task System_info_returns_the_api_name()
    {
        var info = await _client.GetFromJsonAsync<ApiInfoResponse>("/api/system/info");

        Assert.NotNull(info);
        Assert.Equal("Piston API", info.Name);
    }

    [Fact]
    public async Task Swagger_document_is_served()
    {
        var response = await _client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/system/info", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Unknown_api_route_returns_problem_details_404()
    {
        var response = await _client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
