using BibleReader.Sync;

namespace BibleReader.Core.Tests;

public class SyncTests
{
    [Fact]
    public void GeneratedCodesAreLongAndUrlSafe()
    {
        var first = SyncCode.Generate();
        var second = SyncCode.Generate();

        Assert.True(SyncCode.IsValid(first));
        Assert.True(first.Length >= SyncCode.MinLength);
        Assert.NotEqual(first, second);
        Assert.DoesNotContain('+', first);
        Assert.DoesNotContain('/', first);
        Assert.DoesNotContain('=', first);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short-code")]
    [InlineData("this code has spaces in it!!")]
    [InlineData("bad+char+not+url+safe+enough")]
    public void InvalidCodesAreRejected(string? code)
    {
        Assert.False(SyncCode.IsValid(code));
    }

    [Fact]
    public void HashIsStableAndDoesNotStoreTheCode()
    {
        var code = SyncCode.Generate();
        var hash = SyncCode.Hash(code);

        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, SyncCode.Hash("  " + code + "  "));
        Assert.DoesNotContain(code, hash);
        Assert.Matches("^[0-9a-f]{64}$", hash);
    }

    [Theory]
    [InlineData(null, "The bookmark data is empty.")]
    [InlineData("   ", "The bookmark data is empty.")]
    [InlineData("[]", "JSON object")]
    [InlineData("{", "not valid JSON")]
    [InlineData("\"hello\"", "JSON object")]
    public void PayloadValidationRejectsBadBodies(string? json, string expected)
    {
        var error = SyncPayload.Validate(json);
        Assert.NotNull(error);
        Assert.Contains(expected, error);
    }

    [Fact]
    public void PayloadValidationAcceptsAReadingPlan()
    {
        var json = """{"version":2,"currentBookmarkId":"a","bookmarks":[]}""";
        Assert.Null(SyncPayload.Validate(json));
    }

    [Fact]
    public void PayloadValidationRejectsOversizedBodies()
    {
        var json = "{\"note\":\"" + new string('a', SyncPayload.MaxBytes) + "\"}";
        Assert.Contains("too large", SyncPayload.Validate(json));
    }

    [Fact]
    public void LastWriteWinsByUpdatedAt()
    {
        var older = DateTimeOffset.Parse("2026-12-06T12:00:00Z");
        var newer = older.AddMinutes(5);

        Assert.Equal(SyncStep.UploadLocal, SyncMerge.Decide(older, true, null));
        Assert.Equal(SyncStep.UseRemote, SyncMerge.Decide(null, false, newer));
        Assert.Equal(SyncStep.UseRemote, SyncMerge.Decide(older, true, newer));
        Assert.Equal(SyncStep.UploadLocal, SyncMerge.Decide(newer, true, older));
        Assert.Equal(SyncStep.None, SyncMerge.Decide(newer, false, older));
        Assert.Equal(SyncStep.None, SyncMerge.Decide(older, false, older));
        Assert.Equal(SyncStep.UploadLocal, SyncMerge.Decide(older, true, older));
    }
}
