using Riichi.Binary;
using System;
using System.Collections.Generic;
using System.Text;

namespace Riichi.DiscardProblem;

/// <summary>Represents a notebook of hand discard problems.</summary>
public class HandDiscardNotebook : IDisposable, IBinarySerializable<HandDiscardNotebook>
{
    public static HandDiscardNotebook Deserialize(ReadOnlySpan<byte> source, int length)
    {
        throw new NotImplementedException();
    }

    public static int Serialize(HandDiscardNotebook value, Span<byte> destination)
    {
        throw new NotImplementedException();
    }

    public void Dispose()
    {
        throw new NotImplementedException();
    }
}
