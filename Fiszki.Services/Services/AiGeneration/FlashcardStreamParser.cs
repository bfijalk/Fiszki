using System.Text;
using System.Text.Json;

namespace Fiszki.Services.Services.AiGeneration;

/// <summary>
/// Cuts complete flashcards out of the AI's answer while it is still being written (change
/// refresh-generate-page-with-live-progress, design D2). The answer is the JSON object
/// <c>{"flashcards":[{"front":...,"back":...,"example":...}, ...]}</c>; it arrives in parts that can end anywhere,
/// even inside a string or an escape. A <see cref="Utf8JsonReader"/> reads what has arrived without treating it as the
/// end (<c>isFinalBlock: false</c>) and keeps its state between parts; each object of the <c>flashcards</c> array is
/// deserialized when its closing brace arrives. Bytes are dropped once read, except those of a card still open.
/// </summary>
/// <remarks>
/// Problems are thrown as <see cref="JsonException"/> whose path and position say where reading stopped. Its message
/// can quote the answer, so callers must log only the path and the position, never the message.
/// </remarks>
internal sealed class FlashcardStreamParser
{
    private static readonly JsonSerializerOptions CardOptions = new(JsonSerializerDefaults.Web);

    private readonly int _maxCards;
    private readonly Encoder _encoder = Encoding.UTF8.GetEncoder();
    private byte[] _buffer = new byte[1024];
    private int _length;
    private int _readFrom;
    private int _cardStart = -1;
    private JsonReaderState _state;
    private bool _nextValueIsFlashcards;
    private bool _inFlashcards;
    private bool _sawFlashcards;
    private bool _rootClosed;
    private int _cardsInAnswer;

    public FlashcardStreamParser(int maxCards)
    {
        if (maxCards < 1)
            throw new ArgumentOutOfRangeException(nameof(maxCards), "At least one card must be allowed");
        _maxCards = maxCards;
    }

    /// <summary>The number of cards returned so far; cards beyond the maximum are not returned.</summary>
    public int Count { get; private set; }

    /// <summary>Adds the next part of the answer and returns the cards it completed, in order.</summary>
    public IReadOnlyList<GeneratedFlashcard> Append(string text)
    {
        if (text.Length == 0)
        {
            return Array.Empty<GeneratedFlashcard>();
        }

        AppendBytes(text);

        var cards = new List<GeneratedFlashcard>();
        var reader = new Utf8JsonReader(_buffer.AsSpan(_readFrom, _length - _readFrom), isFinalBlock: false, _state);
        while (reader.Read())
        {
            var depth = reader.CurrentDepth;
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName when depth == 1:
                    _nextValueIsFlashcards = reader.ValueTextEquals("flashcards"u8);
                    break;

                case JsonTokenType.StartArray when depth == 1 && _nextValueIsFlashcards:
                    _inFlashcards = true;
                    _sawFlashcards = true;
                    break;

                case JsonTokenType.EndArray when depth == 1 && _inFlashcards:
                    _inFlashcards = false;
                    break;

                case JsonTokenType.StartObject when depth == 2 && _inFlashcards:
                    _cardStart = _readFrom + (int)reader.TokenStartIndex;
                    break;

                case JsonTokenType.EndObject when depth == 2 && _inFlashcards && _cardStart >= 0:
                    var cardEnd = _readFrom + (int)reader.BytesConsumed;
                    var card = ReadCard(_buffer.AsSpan(_cardStart, cardEnd - _cardStart), _cardsInAnswer++);
                    _cardStart = -1;
                    if (card is not null)
                    {
                        cards.Add(card);
                    }
                    break;

                case JsonTokenType.EndObject when depth == 0:
                    _rootClosed = true;
                    break;
            }
        }

        _readFrom += (int)reader.BytesConsumed;
        _state = reader.CurrentState;
        DropReadBytes();
        return cards;
    }

    /// <summary>
    /// Confirms that the answer, which ended normally, was complete JSON with a <c>flashcards</c> array; otherwise
    /// throws.
    /// </summary>
    public void Complete()
    {
        if (!_rootClosed || !_sawFlashcards)
        {
            throw new JsonException(
                _sawFlashcards ? "The answer ended before its JSON was complete" : "The answer has no flashcards array",
                path: "$", lineNumber: null, bytePositionInLine: null);
        }
    }

    private GeneratedFlashcard? ReadCard(ReadOnlySpan<byte> json, int index)
    {
        if (Count >= _maxCards)
        {
            return null;
        }

        // A missing required property throws a JsonException with its path; an empty one is caught below.
        var card = JsonSerializer.Deserialize<GeneratedFlashcard>(json, CardOptions);
        if (card is null || string.IsNullOrWhiteSpace(card.Front) || string.IsNullOrWhiteSpace(card.Back)
            || string.IsNullOrWhiteSpace(card.Example))
        {
            throw new JsonException("A flashcard lacks its front, its back or its example",
                path: $"$.flashcards[{index}]", lineNumber: null, bytePositionInLine: null);
        }

        Count++;
        return card;
    }

    private void AppendBytes(string text)
    {
        // A stateful encoder keeps a surrogate pair together when a part ends between its two halves.
        var needed = _encoder.GetByteCount(text, flush: false);
        if (_length + needed > _buffer.Length)
        {
            Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _length + needed));
        }
        _length += _encoder.GetBytes(text, _buffer.AsSpan(_length), flush: false);
    }

    /// <summary>Drops the bytes already read, keeping those of a card that is still open.</summary>
    private void DropReadBytes()
    {
        var keepFrom = _cardStart >= 0 ? _cardStart : _readFrom;
        if (keepFrom == 0)
        {
            return;
        }

        Buffer.BlockCopy(_buffer, keepFrom, _buffer, 0, _length - keepFrom);
        _length -= keepFrom;
        _readFrom -= keepFrom;
        if (_cardStart >= 0)
        {
            _cardStart -= keepFrom;
        }
    }
}
