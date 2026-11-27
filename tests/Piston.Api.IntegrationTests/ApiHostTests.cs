using System.Net;
using System.Net.Http.Json;
using Piston.Api.IntegrationTests.Infrastructure;
using Piston.Contracts.System;

namespace Piston.Api.IntegrationTests;

/// <summary>Starts the real API in memory without a database and checks the host wiring.</summary>
public class ApiHostTests(PistonApiFactory factory) : IClassFixture<PistonApiFactory>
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
    public async Task Swagger_document_is_served_with_bearer_auth()
    {
        var response = await _client.GetAsync("/swagger/v1/swagger.json");
        var json = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/system/info", json);
        Assert.Contains("/api/auth/login", json);
        Assert.Contains("bearer", json);
    }

    [Fact]
    public async Task Unknown_api_route_returns_problem_details_404()
    {
        var response = await _client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/api/vehicles")]
    [InlineData("/api/auth/me")]
    [InlineData("/api/reference/makes")]
    public async Task Protected_endpoints_need_a_token(string path)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
