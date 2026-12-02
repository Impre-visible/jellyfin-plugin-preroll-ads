using Jellyfin.Plugin.PrerollAds.Preferences;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.PrerollAds.Tests;

public sealed class JsonUserPreferenceStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "prerollads-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_dir, "preferences.json");

    private JsonUserPreferenceStore CreateStore() =>
        new(FilePath, NullLogger<JsonUserPreferenceStore>.Instance, TimeProvider.System);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Get_UnknownUser_ReturnsNull()
    {
        Assert.Null(CreateStore().Get(Guid.NewGuid()));
    }

    [Fact]
    public void Set_PersistsAcrossInstances()
    {
        var user = Guid.NewGuid();
        CreateStore().Set(user, adsEnabled: false);

        var reloaded = CreateStore().Get(user);

        Assert.NotNull(reloaded);
        Assert.False(reloaded.AdsEnabled);
    }

    [Fact]
    public void Set_OnlyAffectsTargetUser()
    {
        var store = CreateStore();
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        store.Set(alice, true);
        store.Set(bob, false);

        Assert.True(store.Get(alice)!.AdsEnabled);
        Assert.False(store.Get(bob)!.AdsEnabled);
        Assert.Equal(2, store.GetAll().Count);
    }

    [Fact]
    public void Remove_ForgetsUser()
    {
        var store = CreateStore();
        var user = Guid.NewGuid();
        store.Set(user, true);
        store.Remove(user);

        Assert.Null(CreateStore().Get(user));
    }

    [Fact]
    public void CorruptFile_FallsBackToEmptyAndKeepsBackup()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");

        var store = CreateStore();

        Assert.Empty(store.GetAll());
        Assert.Single(Directory.GetFiles(_dir, "preferences.json.corrupt-*"));
    }
}
