using BibleReader.Core;

namespace BibleReader.Core.Tests;

public class OriginHandoffTests
{
    private readonly ReadingPlanService _plans = new(BookCatalog.Load());

    [Theory]
    [InlineData("ambitious-field-0fe75c710.6.azurestaticapps.net", true)]
    [InlineData("AMBITIOUS-FIELD-0FE75C710.6.azurestaticapps.net", true)]
    [InlineData("www.biblebookmarks.app", true)]
    [InlineData("www.biblebookmarks.app.", true)]
    [InlineData("biblebookmarks.app", false)]
    [InlineData("localhost", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("ambitious-field-0fe75c710-20.centralus.6.azurestaticapps.net", false)]
    [InlineData("ambitious-field-0fe75c710.6.azurestaticapps.net.evil.test", false)]
    [InlineData("", false)]
    public void OnlyTheOldProductionHostAndWwwLeave(string host, bool leaves)
    {
        Assert.Equal(leaves, OriginHandoff.ShouldLeaveHost(host));
    }

    [Fact]
    public void EncodeAndDecodeKeepThePlanTheSyncCodeAndTheRequestedPage()
    {
        var plan = _plans.Export(_plans.Add(_plans.CreateDefault(), "Morning", "Psalm", "Proverbs"));
        var bundle = new HandoffBundle
        {
            Path = "/bookmarks",
            Query = "?from=old",
            Hash = "#share=v1;Morning|Psalms|Proverbs",
            Items = new[]
            {
                new HandoffItem(OriginHandoff.PlanKey, plan),
                new HandoffItem(OriginHandoff.SyncKey, """{"code":"abc","dirty":false}"""),
                new HandoffItem(OriginHandoff.MigratedFlagKey, "1"),
                new HandoffItem("other", "no")
            }
        };

        var decoded = OriginHandoff.Decode(OriginHandoff.Encode(bundle));

        Assert.Equal("/bookmarks?from=old#share=v1;Morning|Psalms|Proverbs", decoded.ContinueUrl);
        Assert.Equal(2, decoded.Items.Count);
        Assert.Contains(decoded.Items, item => item.Key == OriginHandoff.PlanKey && item.Value.Contains("Morning", StringComparison.Ordinal));
        Assert.Contains(decoded.Items, item => item.Key == OriginHandoff.SyncKey);
        Assert.Equal(
            OriginHandoff.CanonicalOrigin + "/migrate#" + OriginHandoff.Encode(bundle),
            OriginHandoff.RedirectUrl(true, OriginHandoff.Encode(bundle), bundle.Path, bundle.Query, bundle.Hash));
    }

    [Fact]
    public void EmptyStorageRedirectKeepsThePathQueryAndHash()
    {
        var url = OriginHandoff.RedirectUrl(false, "", "/upcoming", "?x=1", "#share=v1;Full%20Bible|Genesis|Revelation");
        Assert.Equal(
            "https://biblebookmarks.app/upcoming?x=1#share=v1;Full%20Bible|Genesis|Revelation",
            url);
    }

    [Theory]
    [InlineData("//evil.example/path")]
    [InlineData("https://evil.example/")]
    [InlineData("/\\evil")]
    public void UnsafePathsStayOnTheHomePage(string path)
    {
        Assert.Equal("/", OriginHandoff.SafePath(path));
        var decoded = OriginHandoff.Decode(OriginHandoff.Encode(new HandoffBundle
        {
            Path = path,
            Items = new[] { new HandoffItem(OriginHandoff.PlanKey, """{"version":2,"bookmarks":[]}""") }
        }));
        Assert.Equal("/", decoded.Path);
    }

    [Fact]
    public void DamagedPayloadIsRejected()
    {
        Assert.Throws<ReadingPlanException>(() => OriginHandoff.Decode("%%%"));
        Assert.Throws<ReadingPlanException>(() => OriginHandoff.Decode(OriginHandoff.Encode(new HandoffBundle()).Replace('A', 'A') + "!!!"));
    }

    [Fact]
    public void QuietPlansImportSilentlyAndARealPlanOrSyncCodeAsks()
    {
        var fresh = _plans.Export(_plans.CreateDefault());
        var renamed = fresh.Replace("Full Bible", "Genesis–Revelation", StringComparison.Ordinal);
        var custom = _plans.Export(_plans.Add(_plans.CreateDefault(), "Psalms", "Psalms", "Psalms"));
        var sync = """{"code":"abc123abc123abc123abc","updatedAt":"2026-12-06T00:00:00Z","dirty":false}""";

        Assert.Equal(HandoffChoice.ImportSilently, OriginHandoff.Decide(null, null, _plans));
        Assert.Equal(HandoffChoice.ImportSilently, OriginHandoff.Decide("  ", "", _plans));
        Assert.Equal(HandoffChoice.ImportSilently, OriginHandoff.Decide(fresh, null, _plans));
        Assert.Equal(HandoffChoice.ImportSilently, OriginHandoff.Decide(renamed, null, _plans));
        Assert.Equal(HandoffChoice.Ask, OriginHandoff.Decide(custom, null, _plans));
        Assert.Equal(HandoffChoice.Ask, OriginHandoff.Decide(fresh, sync, _plans));
        Assert.Equal(HandoffChoice.Ask, OriginHandoff.Decide("{", null, _plans));
        Assert.False(OriginHandoff.HasSyncCode("""{"code":"","dirty":false}"""));
    }

    [Fact]
    public void CollectSkipsTheMigratedFlagAndEmptyValues()
    {
        var items = OriginHandoff.Collect(new Dictionary<string, string?>
        {
            [OriginHandoff.PlanKey] = """{"version":2}""",
            [OriginHandoff.MigratedFlagKey] = "1",
            ["bible-reader.welcome.v1"] = "dismissed",
            ["bible-reader.empty"] = "",
            ["unrelated"] = "x"
        });

        Assert.Equal(2, items.Count);
        Assert.Contains(items, item => item.Key == "bible-reader.welcome.v1" && item.Value == "dismissed");
    }
}
