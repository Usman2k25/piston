using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Piston.Infrastructure.Ai;
using Piston.Infrastructure.Options;

namespace Piston.Api.IntegrationTests;

/// <summary>Runs only when scripts/download-model.ps1 has put the MiniLM model in models/.</summary>
public sealed class ModelFactAttribute : FactAttribute
{
    public ModelFactAttribute()
    {
        if (!EmbeddingModelTests.ModelPresent)
        {
            Skip = "Embedding model not downloaded (scripts/download-model.ps1).";
        }
    }
}

/// <summary>The real ONNX model: 384 numbers of length 1, and similar meanings land closer together.</summary>
public class EmbeddingModelTests
{
    internal static bool ModelPresent
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "models", "all-MiniLM-L6-v2", "model.onnx")))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private static OnnxEmbeddingService Service() => new(
        Options.Create(new AiOptions()), new TestEnvironment(), NullLogger<OnnxEmbeddingService>.Instance);

    private static double Cosine(float[] a, float[] b) => a.Zip(b, (x, y) => (double)x * y).Sum(); // both have length 1

    [ModelFact]
    public async Task The_model_gives_unit_vectors_that_put_similar_meanings_closer()
    {
        using var service = Service();
        Assert.True(service.IsAvailable);

        var question = (await service.EmbedAsync("When was my oil changed?"))!;
        var oil = (await service.EmbedAsync("12 Sep 2026, 78,200 km, maintenance (Oil) Engine oil and filter replaced at ABC Motors, Rs 8,500"))!;
        var brakes = (await service.EmbedAsync("3 Oct 2026, 79,000 km, repair (Brakes) Front brake pads replaced, Rs 6,000"))!;

        Assert.Equal(384, question.Length);
        Assert.Equal(1.0, Math.Sqrt(question.Sum(v => (double)v * v)), 3);
        Assert.True(Cosine(question, oil) > Cosine(question, brakes) + 0.05,
            $"oil {Cosine(question, oil):0.000} vs brakes {Cosine(question, brakes):0.000}");
    }

    [ModelFact]
    public async Task A_guide_about_radiators_is_closest_to_a_radiator_question()
    {
        using var service = Service();
        var question = (await service.EmbedAsync("What does a radiator do?"))!;
        var cooling = (await service.EmbedAsync("The radiator keeps the engine at its working temperature by cooling the coolant with air."))!;
        var tyres = (await service.EmbedAsync("Check tyre pressure every two weeks when the tyres are cold."))!;

        Assert.True(Cosine(question, cooling) > Cosine(question, tyres));
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";

        public string ApplicationName { get; set; } = "Piston.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
