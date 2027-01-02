using Rask.Core.ScopedAssets;

namespace Rask.Server.Tests;

// The only scoped TypeScript in this run is a library's (Rask.ScopedAssets.Fixture's widget): this assembly has none of its
// own, and no test here has touched the widget by the time a fresh run asks. Naming its type is not touching it.
public sealed class ScopedAssetsRegisteredFirstTests
{
    [Fact]
    public void A_librarys_scoped_typescript_is_in_the_bundle_before_any_test_touches_the_library()
    {
        var (library, kind) = (typeof(Rask.ScopedAssets.Fixture.ScopedWidget), AssetKind.Js);

        var bundle = ScopedAssetRegistry.GetBundleHash(kind);

        Assert.NotEmpty(bundle);
        Assert.NotEqual(typeof(ScopedAssetsRegisteredFirst).Assembly, library.Assembly);
    }
}
