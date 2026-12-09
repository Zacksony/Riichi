using System.Runtime.CompilerServices;
using NUnit.Framework;
using Riichi.Common;
using Riichi.Core;

namespace Riichi.Tests;

[TestFixture]
internal sealed class OptionalTests
{
    [Test]
    public void UnwrappingAFailureWithoutAnExceptionThrows()
    {
        Assert.Throws<InvalidOperationException>(() => Optional<Tile>.Failed().ThrowIfFailed());
        Assert.Throws<InvalidOperationException>(() => default(Optional<Tile>).ThrowIfFailed());
    }

    [Test]
    public void RethrowingPreservesTheRecordedExceptionAndItsOrigin()
    {
        var original = Assert.Throws<FormatException>(ThrowAtOrigin)!;
        var failure = Optional<Tile>.Failed(original);
        var thrown = Assert.Throws<FormatException>(() => failure.ThrowIfFailed());
        Assert.That(thrown, Is.SameAs(original));
        Assert.That(thrown!.StackTrace, Does.Contain(nameof(ThrowAtOrigin)));
    }

    [Test]
    public void ADefaultValueOrNullCanBeASuccessfulResult()
    {
        var tile = Optional<Tile>.Successful(default);
        var nullable = Optional<string?>.Successful(null);
        Assert.That(tile.ThrowIfFailed(), Is.EqualTo(tile));
        Assert.That(nullable.ThrowIfFailed(), Is.EqualTo(nullable));
    }

    [Test]
    public void InvalidTileInputReportsFailureThroughEachParseApi()
    {
        Assert.That(Tile.TryParse("0z", null, out _), Is.False);
        Assert.Throws<FormatException>(() => Tile.Parse("0z", null));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowAtOrigin() => throw new FormatException("Invalid notation.");
}
