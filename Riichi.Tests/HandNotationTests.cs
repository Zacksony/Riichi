using NUnit.Framework;
using Riichi.Core;

namespace Riichi.Tests;

[TestFixture]
internal sealed class HandNotationTests
{
    [Test]
    public void CalledTileMetadataDoesNotChangeMeldOrderInMpsz()
    {
        var before = Hand.Parse("46m123p123s12z[406m]");
        var five = Tile.Parse("5m", null);
        var chi = Meld.CreateChi(Tile.Parse("4m", null), five, Tile.Parse("6m", null), five, MeldSource.Kamicha);
        var after = before.ApplyMeld(chi);

        string text = after.ToString();
        Assert.That(text, Is.EqualTo("123p123s12z [456m] [406m]"));
        Assert.That(Hand.Parse(text).ToString(), Is.EqualTo(text));
        Assert.That(after.GetMeld(1), Is.EqualTo(chi));
    }

    [TestCase("[555p=0p]")]
    [TestCase("[550p=5p]")]
    [TestCase("[5550p=]")]
    [TestCase("[5555p=]")]
    public void PreservesAddedKanNotation(string meld)
    {
        string text = Hand.Parse($"14m{meld};0s").ToString();
        Assert.That(text, Is.EqualTo($"14m {meld} ;0s"));
        Assert.That(Hand.Parse(text).ToString(), Is.EqualTo(text));
    }
}
