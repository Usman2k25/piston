using Microsoft.Extensions.Logging.Abstractions;
using Piston.Application.Ai;
using Piston.Application.Common;
using Piston.Application.Jobs;
using Piston.Domain.Common;
using Piston.Domain.Jobs;
using Piston.Domain.Knowledge;
using Piston.Domain.Records;

namespace Piston.Application.Tests.Ai;

public class ChatAndKnowledgeTests
{
    private readonly Harness _h = new();

    private AskAiHandler Ask(Guid? user = null) => new(
        new AskAiValidator(), _h.User(user), _h.Vehicles, _h.Conversations, _h.Retriever, _h.Ai, _h.Tools, _h.Costs, _h.UnitOfWork, _h.Clock,
        NullLogger<AskAiHandler>.Instance);

    [Fact]
    public async Task The_answer_cites_the_owners_record_and_only_cited_sources_are_shown()
    {
        var civic = _h.AddCivic();
        _h.Knowledge.Seed("Service 12 Sep 2026: Oil change", KnowledgeScope.Owner, _h.Owner, civic.Id,
            "2018 Honda Civic Oriel: 12 Sep 2026, 78,200 km, maintenance (Oil) Oil change at ABC Motors, Rs 8,500");
        _h.Knowledge.Seed("Maintenance basics", KnowledgeScope.Global, null, null, "Engine oil change every 5,000 km or 6 months.");
        _h.Ai.Reply = "Your last oil change was on 12 Sep 2026 at 78,200 km [S1].";

        var answer = (await Ask().HandleAsync(new AskAiCommand(null, civic.Id, "When was my last oil change?"))).Value;

        Assert.True(answer.AiUsed);
        var source = Assert.Single(answer.Sources); // the guide matched too, but the answer did not cite it
        Assert.Equal("S1", source.Ref);
        Assert.Equal(KnowledgeSourceType.Record, source.SourceType);
        Assert.Contains("ABC Motors", _h.Ai.LastPrompt);        // the record was given to the model
        Assert.Contains("2018 Honda Civic Oriel", _h.Ai.LastPrompt); // with the car's summary
        Assert.NotNull(_h.Ai.Requests[^1].Tools);                  // and the VehicleData functions
        Assert.Equal(AiPrompts.VehicleChat, _h.Ai.Requests[^1].SystemPrompt);
        var saved = Assert.Single(_h.Conversations.Items);
        Assert.Equal(2, saved.Messages.Count);
        Assert.Equal(1, _h.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Another_owners_records_never_reach_the_prompt()
    {
        var mine = _h.AddCivic();
        var theirs = _h.AddCivic(_h.Stranger);
        _h.Knowledge.Seed("Mine", KnowledgeScope.Owner, _h.Owner, mine.Id, "oil change at ABC Motors");
        _h.Knowledge.Seed("Theirs", KnowledgeScope.Owner, _h.Stranger, theirs.Id, "oil change at SECRET Garage");

        await Ask().HandleAsync(new AskAiCommand(null, null, "Where was my oil change done?"));

        Assert.DoesNotContain("SECRET", _h.Ai.LastPrompt);
        Assert.Contains("ABC Motors", _h.Ai.LastPrompt);
        Assert.Equal(_h.Owner, _h.Search.Last!.OwnerId);
    }

    [Fact]
    public async Task Asking_about_someone_elses_car_is_not_found_and_reaches_no_model()
    {
        var theirs = _h.AddCivic(_h.Stranger);

        var result = await Ask().HandleAsync(new AskAiCommand(null, theirs.Id, "Costs?"));

        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
        Assert.Empty(_h.Ai.Requests);
    }

    [Fact]
    public async Task With_the_ai_off_the_owner_still_gets_the_matching_records()
    {
        var civic = _h.AddCivic();
        _h.Knowledge.Seed("Service 12 Sep 2026: Oil change", KnowledgeScope.Owner, _h.Owner, civic.Id, "Oil change at ABC Motors");
        _h.Ai.IsEnabled = false;

        var answer = (await Ask().HandleAsync(new AskAiCommand(null, civic.Id, "When was the oil change?"))).Value;

        Assert.False(answer.AiUsed);
        Assert.NotNull(answer.Notice);
        Assert.Contains("Service 12 Sep 2026: Oil change", answer.Answer);
        Assert.Single(answer.Sources);
        Assert.Empty(_h.Ai.Requests);
    }

    [Fact]
    public async Task A_rate_limited_model_gives_a_friendly_answer_instead_of_an_error()
    {
        var civic = _h.AddCivic();
        _h.Ai.Fail = true;

        var result = await Ask().HandleAsync(new AskAiCommand(null, civic.Id, "Anything?"));

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.AiUsed);
        Assert.Contains("rate limit", result.Value.Notice);
    }

    [Fact]
    public async Task A_follow_up_question_sends_the_earlier_turns()
    {
        var civic = _h.AddCivic();
        var first = (await Ask().HandleAsync(new AskAiCommand(null, civic.Id, "First question"))).Value;

        await Ask().HandleAsync(new AskAiCommand(first.ConversationId, null, "And then?"));

        Assert.Equal(3, _h.Ai.Requests[^1].Messages.Count); // question, answer, new question
        Assert.Equal(4, _h.Conversations.Items.Single().Messages.Count);
    }

    [Fact]
    public async Task The_last_service_tool_matches_words_and_says_how_far_the_car_has_gone_since()
    {
        var civic = _h.AddCivic(odometer: 80_000);
        var oil = new ServiceRecord(civic.Id, new DateOnly(2026, 9, 12), Kilometres.Of(78_200), ServiceType.Maintenance, ServiceCategory.Oil,
            "Engine oil and filter", Money.Of(1_500), workshop: "ABC Motors");
        _h.Records.Services.Add(oil);
        _h.Records.Services.Add(new ServiceRecord(civic.Id, new DateOnly(2026, 10, 1), Kilometres.Of(79_000), ServiceType.Repair, ServiceCategory.Brakes,
            "Brake pads", Money.Of(3_000)));
        var tools = _h.Tools.Create(_h.Owner, civic);

        var text = await tools.GetLastServiceAsync("oil change");

        Assert.Contains("Engine oil and filter", text);
        Assert.Contains("1,800 km since", text);
        Assert.Equal(["GetLastService"], tools.Used);
    }

    [Theory]
    [InlineData("Done [S1].", new[] { 1 })]
    [InlineData("See [S1, S3] and [G2].", new[] { 1, 3 })]
    [InlineData("No sources.", new int[0])]
    [InlineData("On 12 Mar 2026 【S2】.", new[] { 2 })]
    [InlineData("See [S4†L1-L3].", new[] { 4 })]
    [InlineData("Changed at 99,300 km [​S1].", new[] { 1 })] // zero-width space seen from gpt-oss-120b on Groq
    [InlineData("See [S2,​ S5‌].", new[] { 2, 5 })]
    public void Cited_sources_are_read_from_the_answer(string answer, int[] expected) =>
        Assert.Equal(expected, AiPrompts.CitedNumbers(answer, "S"));

    [Fact]
    public void Other_citation_styles_are_shown_as_plain_tags() =>
        Assert.Equal("Done [S1, S2]. See [G1].", AiPrompts.NormaliseCitations("Done 【S1，S2】. See [G1†L4]."));

    [Fact]
    public void Zero_width_spaces_are_removed_from_citations() =>
        Assert.Equal("At 99,300 km [S1].", AiPrompts.NormaliseCitations("At 99,300 km [​S1]."));

    [Fact]
    public async Task A_full_width_citation_from_the_model_still_shows_its_source()
    {
        var civic = _h.AddCivic();
        _h.Knowledge.Seed("Service: Oil change", KnowledgeScope.Owner, _h.Owner, civic.Id, "Oil change at ABC Motors");
        _h.Ai.Reply = "Your last oil change was on **12 Mar 2026** 【S1】";

        var answer = (await Ask().HandleAsync(new AskAiCommand(null, civic.Id, "When was the oil change?"))).Value;

        Assert.EndsWith("[S1]", answer.Answer);
        Assert.Single(answer.Sources);
    }
}

public class IndexingTests
{
    private readonly Harness _h = new();

    private IndexRecordJobHandler Handler => new(_h.Vehicles, _h.Records, _h.Indexer);

    private static ProcessingJob Job(Guid owner, Guid car, Guid record) =>
        new(owner, JobType.IndexRecord, $"{{\"vehicleId\":\"{car}\",\"recordType\":\"Expense\",\"recordId\":\"{record}\"}}");

    [Fact]
    public async Task A_record_becomes_one_embedded_chunk_for_its_owner_and_car_and_is_replaced_when_reindexed()
    {
        var civic = _h.AddCivic();
        var wash = new Expense(civic.Id, new DateOnly(2026, 11, 2), ExpenseCategory.Washing, Money.Of(700), "Full wash");
        _h.Records.Expenses.Add(wash);

        await Handler.RunAsync(Job(_h.Owner, civic.Id, wash.Id), default);
        await Handler.RunAsync(Job(_h.Owner, civic.Id, wash.Id), default); // edited → indexed again

        var doc = Assert.Single(_h.Knowledge.Documents);
        Assert.Equal(KnowledgeScope.Owner, doc.Scope);
        Assert.Equal(KnowledgeSourceType.Record, doc.SourceType);
        Assert.Equal(_h.Owner, doc.OwnerId);
        Assert.Equal(civic.Id, doc.VehicleId);
        Assert.Equal(wash.Id, doc.SourceId);
        var chunk = Assert.Single(_h.Knowledge.Chunks);
        Assert.Contains("expense Washing (Full wash), Rs 700", chunk.Chunk.Content);
        Assert.NotNull(chunk.Embedding);
    }

    [Fact]
    public async Task A_deleted_record_loses_its_chunk()
    {
        var civic = _h.AddCivic();
        var wash = new Expense(civic.Id, new DateOnly(2026, 11, 2), ExpenseCategory.Washing, Money.Of(700));
        _h.Records.Expenses.Add(wash);
        await Handler.RunAsync(Job(_h.Owner, civic.Id, wash.Id), default);

        _h.Records.Expenses.Remove(wash);
        var result = await Handler.RunAsync(Job(_h.Owner, civic.Id, wash.Id), default);

        Assert.Empty(_h.Knowledge.Documents);
        Assert.Empty(_h.Knowledge.Chunks);
        Assert.Contains("\"removed\":true", result);
    }

    [Fact]
    public async Task Without_the_embedding_model_the_chunk_is_stored_for_keyword_search()
    {
        _h.Embeddings.IsAvailable = false;
        var civic = _h.AddCivic();
        var wash = new Expense(civic.Id, new DateOnly(2026, 11, 2), ExpenseCategory.Washing, Money.Of(700));
        _h.Records.Expenses.Add(wash);

        await Handler.RunAsync(Job(_h.Owner, civic.Id, wash.Id), default);

        Assert.Null(Assert.Single(_h.Knowledge.Chunks).Embedding);
    }

    [Fact]
    public void Long_text_is_split_into_overlapping_chunks_of_limited_size()
    {
        var words = Enumerable.Range(1, 1000).Select(i => $"w{i}");
        var chunks = TextChunker.Split([string.Join(' ', words)], maxWords: 300, overlapWords: 30);

        Assert.Equal(4, chunks.Count);
        Assert.All(chunks, c => Assert.True(c.Content.Split(' ', '\n').Length <= 300));
        Assert.StartsWith("w271 ", chunks[1].Content); // the last 30 words of chunk 0 start chunk 1
        Assert.EndsWith("w1000", chunks[^1].Content);
        Assert.Equal([0, 1, 2, 3], chunks.Select(c => c.Index));
    }

    [Fact]
    public void Short_paragraphs_stay_together_and_pdf_pages_keep_their_numbers()
    {
        var chunks = TextChunker.Split(["Page one.\n\nSecond paragraph.", "Page two."]);

        Assert.Equal(2, chunks.Count);
        Assert.Equal("Page one.\nSecond paragraph.", chunks[0].Content);
        Assert.Equal((1, 2), (chunks[0].PageNumber!.Value, chunks[1].PageNumber!.Value));
    }

    [Fact]
    public async Task An_admin_guide_is_chunked_and_embedded_by_its_job()
    {
        var guide = new KnowledgeDocument("Maintenance basics", KnowledgeScope.Global, KnowledgeSourceType.Guide);
        _h.Knowledge.Add(guide);
        var payload = System.Text.Json.JsonSerializer.Serialize(new IndexKnowledgePayload(guide.Id, ["The radiator cools the engine.", "Brakes stop the car."]), JobScheduler.Json);

        await new IndexKnowledgeJobHandler(_h.Knowledge, _h.Embeddings).RunAsync(new ProcessingJob(Guid.NewGuid(), JobType.IndexKnowledgeDoc, payload), default);

        Assert.Equal(2, _h.Knowledge.Chunks.Count);
        Assert.All(_h.Knowledge.Chunks, c => Assert.Null(c.Chunk.OwnerId)); // global: no owner
    }
}
