using System.Text.Json;
using FluentAssertions;
using Fiszki.Services.Services.AiGeneration;
using Xunit;

namespace Fiszki.Tests.Services.AiGeneration;

/// <summary>
/// Complete flashcards cut out of a partial JSON answer (change refresh-generate-page-with-live-progress, design D2).
/// </summary>
public class FlashcardStreamParserTests
{
    // Escapes, Polish letters, an emoji (a surrogate pair) and whitespace a model may put between tokens.
    private const string Answer = """
        {
          "flashcards": [
            {"front": "dom", "back": "house", "example": "Mój dom jest duży. - My house is big."},
            { "front" : "\"Cześć\"", "back":"\"Hi\" \\ hello", "example":"Cześć, jak się masz?\nHi, how are you? 😀" },
            {"front":"żółć","back":"bile","example":"Gorzki jak \u017c\u00f3\u0142\u0107. - Bitter as bile."}
          ]
        }
        """;

    private static readonly (string Front, string Back, string Example)[] Expected =
    [
        ("dom", "house", "Mój dom jest duży. - My house is big."),
        ("\"Cześć\"", "\"Hi\" \\ hello", "Cześć, jak się masz?\nHi, how are you? 😀"),
        ("żółć", "bile", "Gorzki jak żółć. - Bitter as bile."),
    ];

    private static List<(string, string, string)> Feed(FlashcardStreamParser parser, IEnumerable<string> parts) =>
        parts.SelectMany(parser.Append).Select(c => (c.Front, c.Back, c.Example)).ToList();

    [Fact]
    public void AnAnswerCutAnywhereInTwo_GivesTheSameCards()
    {
        for (var cut = 0; cut <= Answer.Length; cut++)
        {
            var parser = new FlashcardStreamParser(maxCards: 10);

            var cards = Feed(parser, [Answer[..cut], Answer[cut..]]);

            cards.Should().Equal(Expected, $"the answer was cut at character {cut}");
            parser.Invoking(p => p.Complete()).Should().NotThrow();
        }
    }

    [Fact]
    public void AnAnswerArrivingOneCharacterAtATime_GivesTheSameCards()
    {
        var parser = new FlashcardStreamParser(maxCards: 10);

        var cards = Feed(parser, Answer.Select(c => c.ToString()));

        cards.Should().Equal(Expected);
        parser.Count.Should().Be(3);
        parser.Invoking(p => p.Complete()).Should().NotThrow();
    }

    [Fact]
    public void ACard_IsReturnedWhenItsClosingBraceArrives()
    {
        var parser = new FlashcardStreamParser(maxCards: 10);
        var firstCardEnd = Answer.IndexOf("big.\"}", StringComparison.Ordinal) + "big.\"".Length;

        parser.Append(Answer[..firstCardEnd]).Should().BeEmpty();
        parser.Append(Answer[firstCardEnd..(firstCardEnd + 1)]).Should().ContainSingle().Which.Front.Should().Be("dom");
    }

    [Fact]
    public void ALongCard_InSmallParts_IsReadWhole()
    {
        var example = new string('ą', 5000);
        var answer = $$"""{"flashcards":[{"front":"a","back":"b","example":"{{example}}"}]}""";
        var parser = new FlashcardStreamParser(maxCards: 1);

        var cards = Feed(parser, answer.Chunk(7).Select(c => new string(c)));

        cards.Should().ContainSingle().Which.Item3.Should().Be(example);
    }

    [Fact]
    public void CardsBeyondTheMaximum_AreIgnored()
    {
        var parser = new FlashcardStreamParser(maxCards: 2);

        var cards = Feed(parser, [Answer]);

        cards.Should().Equal(Expected.Take(2));
        parser.Count.Should().Be(2);
        parser.Invoking(p => p.Complete()).Should().NotThrow();
    }

    [Fact]
    public void ACardWithoutABack_IsUnreadable()
    {
        var parser = new FlashcardStreamParser(maxCards: 10);

        var append = () => parser.Append("""{"flashcards":[{"front":"a","back":"b","example":"c"},{"front":"a","example":"c"}]}""");

        append.Should().Throw<JsonException>("a card without a required property cannot be shown");
    }

    [Fact]
    public void ACardWithAnEmptyFront_IsUnreadable_AtItsPath()
    {
        var parser = new FlashcardStreamParser(maxCards: 10);

        var append = () => parser.Append("""{"flashcards":[{"front":"a","back":"b","example":"c"},{"front":" ","back":"b","example":"c"}]}""");

        append.Should().Throw<JsonException>().Which.Path.Should().Be("$.flashcards[1]");
    }

    [Fact]
    public void AnAnswerThatEndsIncomplete_IsUnreadable()
    {
        var parser = new FlashcardStreamParser(maxCards: 10);
        var cards = parser.Append(Answer[..(Answer.Length / 2)]);

        cards.Should().NotBeEmpty("the cards completed before the end are still returned");
        parser.Invoking(p => p.Complete()).Should().Throw<JsonException>();
    }

    [Fact]
    public void AnAnswerWithoutAFlashcardsArray_IsUnreadable()
    {
        var parser = new FlashcardStreamParser(maxCards: 10);

        parser.Append("""{"cards":[{"front":"a","back":"b","example":"c"}]}""").Should().BeEmpty();
        parser.Invoking(p => p.Complete()).Should().Throw<JsonException>();
    }

    [Fact]
    public void TextThatIsNotJson_IsUnreadable()
    {
        var parser = new FlashcardStreamParser(maxCards: 10);

        var append = () => parser.Append("Here are your flashcards: {");

        append.Should().Throw<JsonException>();
    }
}
