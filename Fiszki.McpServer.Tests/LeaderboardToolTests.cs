using FluentAssertions;
using Fiszki.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>Spec mcp-leaderboard-tool (task 4.1).</summary>
public class LeaderboardToolTests : IClassFixture<McpServerFactory>
{
    private readonly McpServerFactory _factory;

    public LeaderboardToolTests(McpServerFactory factory) => _factory = factory;

    private async Task<ToolAnswer> CallAsync(Guid caller, object arguments)
    {
        using var client = _factory.CreateClient();
        return await ToolCalls.CallAsync(client, McpServerFactory.Token(caller), "get_leaderboard", arguments);
    }

    [Fact]
    public async Task DefaultPage_IsPage1_WithUniqueConsecutivePositions_AndTheSameNumbersAsTheService()
    {
        var (me, _) = await _factory.AddUserAsync();
        await ToolCalls.AddFlashcardsAsync(_factory, me, 3);

        var answer = await CallAsync(me, new { });

        answer.IsError.Should().BeFalse(answer.Text);
        var result = answer.Structured;
        result.GetProperty("page").GetInt32().Should().Be(1);
        var rows = result.GetProperty("rows").EnumerateArray().ToList();
        rows.Should().HaveCountLessThanOrEqualTo(30);
        rows.Select(r => r.GetProperty("position").GetInt32()).Should().Equal(Enumerable.Range(1, rows.Count));

        await using var scope = _factory.Services.CreateAsyncScope();
        var expected = await scope.ServiceProvider.GetRequiredService<ILeaderboardService>().GetAsync(me, 1);
        rows.Select(r => (r.GetProperty("maskedEmail").GetString(), r.GetProperty("points").GetInt32()))
            .Should().Equal(expected.Rows.Select(r => ((string?)r.MaskedEmail, r.Points)));
        result.GetProperty("caller").GetProperty("position").GetInt32().Should().Be(expected.Banner.Position);
        result.GetProperty("caller").GetProperty("points").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task PagePastTheEnd_IsMovedToTheLastPage()
    {
        var (me, _) = await _factory.AddUserAsync();

        var result = (await CallAsync(me, new { page = 999 })).Structured;

        result.GetProperty("page").GetInt32().Should().Be(result.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    public async Task CallersRow_IsMarked_AndShowsOnlyTheMaskedEmail()
    {
        var (me, email) = await _factory.AddUserAsync();
        await ToolCalls.AddFlashcardsAsync(_factory, me, 5000); // far ahead of everyone, so on page 1

        var answer = await CallAsync(me, new { page = 1 });

        var mine = answer.Structured.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("isCaller").GetBoolean());
        mine.GetProperty("maskedEmail").GetString().Should().Contain("***").And.NotBe(email);
        answer.Text.Should().NotContain(email, "full emails never leave the server");
        answer.Text.Should().Contain("(you)");
    }

    [Fact]
    public async Task CallerOffThePage_StillGetsTheirPositionAndTheGapToTheUserAbove()
    {
        for (var i = 0; i < 31; i++)
        {
            var (other, _) = await _factory.AddUserAsync();
            await ToolCalls.AddFlashcardsAsync(_factory, other, 2);
        }
        var (me, _) = await _factory.AddUserAsync();
        await ToolCalls.AddFlashcardsAsync(_factory, me, 1);

        var answer = await CallAsync(me, new { page = 1 });

        var caller = answer.Structured.GetProperty("caller");
        caller.GetProperty("position").GetInt32().Should().BeGreaterThan(30);
        answer.Structured.GetProperty("rows").EnumerateArray().Should().NotContain(r => r.GetProperty("isCaller").GetBoolean());
        caller.GetProperty("pointsGap").GetInt32().Should().BeGreaterThan(0);
        caller.GetProperty("rivalMaskedEmail").GetString().Should().Contain("***");
    }

    [Fact]
    public async Task TextForm_NamesTheCallersPlaceAndListsTheRows()
    {
        var (me, _) = await _factory.AddUserAsync();
        await ToolCalls.AddFlashcardsAsync(_factory, me, 2);

        var answer = await CallAsync(me, new { });

        var caller = answer.Structured.GetProperty("caller");
        answer.Text.Should().StartWith($"You are at position {caller.GetProperty("position").GetInt32()} with 2 points");
        var first = answer.Structured.GetProperty("rows")[0];
        answer.Text.Should().Contain($"1. {first.GetProperty("maskedEmail").GetString()}: {first.GetProperty("points").GetInt32()} points");
    }
}
