using NUnit.Framework;
using Riichi.Core;
using Riichi.DiscardProblem;

namespace Riichi.Tests;

[TestFixture]
internal sealed class HandDiscardProblemTests
{
    [TestCase("", false)]
    [TestCase("123456789m1234p", false)]
    [TestCase("123456789m123p;4p", false)]
    [TestCase("123456789m1234p;5p", true)]
    [TestCase("1m234p345s1234z[111m]", true)]
    public void RequiresFourteenEffectiveTiles(string notation, bool expected)
    {
        var problem = new HandDiscardProblem(CreateState(), Hand.Parse(notation));
        Assert.That(problem.IsValid, Is.EqualTo(expected));
    }

    [Test]
    public void RequiresAValidGameState()
    {
        var problem = new HandDiscardProblem(default, Hand.Parse("123456789m1234p;5p"));
        Assert.That(problem.IsValid, Is.False);
    }

    [TestCase("1111m234p345s123z;4z", "1m", false)]
    [TestCase("111m234p345s1234z;1m", "1m", false)]
    [TestCase("1m234p345s123z[111m];4z", "1m", false)]
    [TestCase("234p345s1234z[1111m];5z", "1m", false)]
    [TestCase("5550m234p345s123z;4z", "5m", false)]
    [TestCase("555m234p345s1234z;5m", "0m", false)]
    [TestCase("0m234p345s123456z;7z", "0m", false)]
    [TestCase("234p345s1234z[406m];5z", "0m", false)]
    [TestCase("234p345s1234567z;0m", "0m", false)]
    [TestCase("55m123p234s12345z;6z", "5m 7z 0m 5m", false)]
    [TestCase("55m123p234s12345z;6z", "5m 7z 0m", true)]
    [TestCase("0m234p345s123456z;7z", "0p", true)]
    [TestCase("1z[1111m][2222p-][3333s=][4444z];2z", "5m 5p 5s 6z 7z", true)]
    public void ChecksPhysicalCopiesAcrossTheHandAndIndicators(string notation, string indicators, bool expected)
    {
        var problem = new HandDiscardProblem(CreateState(indicators), Hand.Parse(notation));
        Assert.That(problem.IsValid, Is.EqualTo(expected));
    }

    private static GlobalGameState CreateState(string indicators = "")
    {
        Tile[] tiles = indicators.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(text => Tile.Parse(text, null)).ToArray();
        return GlobalGameState.Create(tiles, Wind.East, Wind.East, 1, 1);
    }
}
