using Riichi.Binary;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace Riichi.DiscardProblem;

/// <summary>Represents a notebook of hand discard problems.</summary>
/// <remarks>The binary format begins with a little-endian Int32 entry count. Each entry contains a problem, a little-endian Int32 content byte length, initialized metadata, and an optional reference answer. Metadata alone denotes an unanswered problem.</remarks>
public class HandDiscardNotebook : IBinarySerializable<HandDiscardNotebook>
{
    private readonly Dictionary<HandDiscardProblem, ProblemContentPack> _baseDict;
    private static int EntryHeaderSize => HandDiscardProblem.BinarySize + sizeof(int);

    /// <summary>Creates an empty notebook.</summary>
    public HandDiscardNotebook() => _baseDict = [];

    /// <summary>Gets the number of distinct problems, including unanswered ones.</summary>
    public int ProblemCount
    {
        get
        {
            lock (_baseDict)
                return _baseDict.Count;
        }
    }

    /// <summary>Returns the number of bytes needed to serialize the current notebook.</summary>
    /// <exception cref="OverflowException">The notebook exceeds the maximum span length.</exception>
    public int GetBinarySize()
    {
        lock (_baseDict)
            return checked((int)MeasureSize());
    }

    /// <inheritdoc cref="IBinarySerializable{HandDiscardNotebook}.Deserialize"/>
    public static HandDiscardNotebook Deserialize(ReadOnlySpan<byte> source, int length)
    {
        if (length < 0 || length > source.Length)
            throw new ArgumentOutOfRangeException(nameof(length));
        ReadOnlySpan<byte> remaining = source[..length];
        if (!BinaryPrimitives.TryReadInt32LittleEndian(remaining, out int count))
            throw new FormatException("Missing notebook entry count.");
        remaining = remaining[sizeof(int)..];
        int minEntrySize = EntryHeaderSize + HandDiscardProblemMetaData.BinarySize;
        if (count < 0 || count > remaining.Length / minEntrySize)
            throw new FormatException("Invalid notebook entry count.");

        var notebook = new HandDiscardNotebook();
        for (int i = 0; i < count; i++)
        {
            if (remaining.Length < minEntrySize)
                throw new FormatException("Incomplete notebook entry.");
            int contentLength = BinaryPrimitives.ReadInt32LittleEndian(remaining[HandDiscardProblem.BinarySize..]);
            if (contentLength < HandDiscardProblemMetaData.BinarySize || contentLength > remaining.Length - EntryHeaderSize)
                throw new FormatException("Invalid notebook entry length.");

            var problem = HandDiscardProblem.Deserialize(remaining);
            remaining = remaining[EntryHeaderSize..];
            var content = ProblemContentPack.Deserialize(remaining, contentLength);
            if (!notebook._baseDict.TryAdd(problem, content))
                throw new FormatException("Duplicate problem in the notebook.");
            remaining = remaining[contentLength..];
        }
        if (!remaining.IsEmpty)
            throw new FormatException("Trailing bytes inside the notebook payload.");
        return notebook;
    }

    /// <inheritdoc cref="IBinarySerializable{HandDiscardNotebook}.Serialize"/>
    /// <exception cref="ArgumentNullException">The notebook is null.</exception>
    public static int Serialize(HandDiscardNotebook value, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(value);
        lock (value._baseDict)
        {
            if (value.MeasureSize() > destination.Length)
                throw new ArgumentException("The destination is too short for the notebook.", nameof(destination));

            BinaryPrimitives.WriteInt32LittleEndian(destination, value._baseDict.Count);
            int offset = sizeof(int);
            foreach (var (problem, content) in value._baseDict)
            {
                HandDiscardProblem.Serialize(in problem, destination[offset..]);
                offset += HandDiscardProblem.BinarySize;
                BinaryPrimitives.WriteInt32LittleEndian(destination[offset..], content.BinarySize);
                offset += sizeof(int);
                offset += ProblemContentPack.Serialize(content, destination[offset..]);
            }
            return offset;
        }
    }

    private long MeasureSize()
    {
        long size = sizeof(int);
        foreach (var content in _baseDict.Values)
            size += EntryHeaderSize + (long)content.BinarySize;
        return size;
    }

    /// <summary>Returns a snapshot of the problem keys.</summary>
    public IEnumerable<HandDiscardProblem> EnumerateProblems()
    {
        lock (_baseDict)
            return _baseDict.Keys.ToArray();
    }

    /// <summary>Adds an unanswered problem with fresh metadata. Returns false if the problem already exists.</summary>
    public bool TryAddProblem(in HandDiscardProblem problem) => TryAddProblem(in problem, null);

    /// <summary>Adds a problem and its optional reference answer together. Returns false if the problem already exists.</summary>
    /// <exception cref="ArgumentException">The supplied answer contains invalid ranks, tiles, or text.</exception>
    public bool TryAddProblem(in HandDiscardProblem problem, HandDiscardReferenceAnswer? answer)
    {
        var pack = ProblemContentPack.FromAnswer(answer);
        pack.MetaData = HandDiscardProblemMetaData.New();
        lock (_baseDict)
            return _baseDict.TryAdd(problem, pack);
    }

    /// <summary>Replaces a problem and its optional answer while preserving its creation time and practice counts.</summary>
    /// <returns>False if the original is missing or a different entry already has the replacement key.</returns>
    /// <exception cref="ArgumentException">The supplied answer contains invalid ranks, tiles, or text.</exception>
    public bool TryUpdateProblem(in HandDiscardProblem original, in HandDiscardProblem replacement, HandDiscardReferenceAnswer? answer)
    {
        var updated = ProblemContentPack.FromAnswer(answer);
        lock (_baseDict)
        {
            bool keyChanged = original != replacement;
            if (!_baseDict.TryGetValue(original, out var existing) || (keyChanged && _baseDict.ContainsKey(replacement)))
                return false;
            updated.MetaData = existing.MetaData;
            updated.MetaData.Touch();
            _baseDict[replacement] = updated;
            if (keyChanged)
                _baseDict.Remove(original);
            return true;
        }
    }

    /// <summary>Indicates whether the problem has a stored reference answer.</summary>
    public bool HasAnswer(in HandDiscardProblem problem) => TryGetAnswer(in problem, out _);

    /// <summary>Gets the reference answer, or returns false if the problem is absent or unanswered.</summary>
    public bool TryGetAnswer(in HandDiscardProblem problem, [NotNullWhen(true)] out HandDiscardReferenceAnswer? answer)
    {
        lock (_baseDict)
        {
            answer = _baseDict.TryGetValue(problem, out var pack) ? pack.Answer : null;
            return answer is not null;
        }
    }

    /// <summary>Gets a copy of the problem's timestamps and counts, or returns false with default metadata.</summary>
    public bool TryGetMetaData(in HandDiscardProblem problem, out HandDiscardProblemMetaData result)
    {
        lock (_baseDict)
        {
            if (_baseDict.TryGetValue(problem, out var pack))
            {
                result = pack.MetaData;
                return true;
            }
            result = default;
            return false;
        }
    }

    /// <summary>Stores a snapshot of the reference answer, creating the problem if needed and preserving its practice history.</summary>
    /// <exception cref="ArgumentException">The answer is null or contains invalid ranks, tiles, or text.</exception>
    public void SetAnswer(in HandDiscardProblem problem, HandDiscardReferenceAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var pack = ProblemContentPack.FromAnswer(answer);

        lock (_baseDict)
        {
            if (_baseDict.TryGetValue(problem, out var existing))
            {
                pack.MetaData = existing.MetaData;
                pack.MetaData.Touch();
            }
            else
            {
                pack.MetaData = HandDiscardProblemMetaData.New();
            }
            _baseDict[problem] = pack;
        }
    }

    /// <summary>Records an attempt on a stored problem and counts an incorrect attempt as a mistake. Both counts saturate at <see cref="uint.MaxValue"/>.</summary>
    /// <returns>True if the problem exists.</returns>
    public bool TryAddAttemptCount(in HandDiscardProblem problem, bool isCorrect)
    {
        lock (_baseDict)
        {
            if (!_baseDict.TryGetValue(problem, out var pack))
                return false;
            if (pack.MetaData.AttemptCount < uint.MaxValue)
                pack.MetaData.AttemptCount++;
            if (!isCorrect && pack.MetaData.MistakeCount < uint.MaxValue)
                pack.MetaData.MistakeCount++;
            pack.MetaData.Touch();
            return true;
        }
    }

    /// <summary>Removes the problem, its reference answer, and its history. Returns true if the problem existed.</summary>
    public bool Remove(in HandDiscardProblem problem)
    {
        lock (_baseDict)
            return _baseDict.Remove(problem);
    }

    private sealed class ProblemContentPack(HandDiscardProblemMetaData metaData, HandDiscardReferenceAnswer? answer = null, int answerSize = 0)
        : IBinarySerializable<ProblemContentPack>
    {
        public HandDiscardProblemMetaData MetaData = metaData;
        public HandDiscardReferenceAnswer? Answer { get; } = answer;
        public int BinarySize { get; } = checked(HandDiscardProblemMetaData.BinarySize + answerSize);

        public static ProblemContentPack FromAnswer(HandDiscardReferenceAnswer? answer)
        {
            int size = 0;
            var snapshot = answer?.CreateSnapshot(out size);
            return new(default, snapshot, size);
        }

        public static int Serialize(ProblemContentPack value, Span<byte> destination)
        {
            if (destination.Length < value.BinarySize)
                throw new ArgumentException("The destination is too short for the entry.", nameof(destination));
            HandDiscardProblemMetaData.Serialize(in value.MetaData, destination);
            if (value.Answer is { } answer)
                HandDiscardReferenceAnswer.Serialize(answer, destination[HandDiscardProblemMetaData.BinarySize..value.BinarySize]);
            return value.BinarySize;
        }

        public static ProblemContentPack Deserialize(ReadOnlySpan<byte> source, int length)
        {
            if (length < 0 || length > source.Length)
                throw new ArgumentOutOfRangeException(nameof(length));
            if (length < HandDiscardProblemMetaData.BinarySize)
                throw new FormatException("Incomplete notebook entry metadata.");
            var metadata = HandDiscardProblemMetaData.Deserialize(source[..length]);
            if (metadata.CreateTimeUtc.Kind != DateTimeKind.Utc)
                throw new FormatException("A notebook entry requires a UTC creation time.");

            var bytes = source[HandDiscardProblemMetaData.BinarySize..length];
            var answer = bytes.IsEmpty ? null : HandDiscardReferenceAnswer.Deserialize(bytes, bytes.Length);
            return new(metadata, answer, bytes.Length);
        }
    }
}
