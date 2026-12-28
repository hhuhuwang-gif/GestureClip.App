using GestureClip.Infrastructure.Updates;
using Xunit;

namespace GestureClip.Tests.Updates;

public sealed class ReleasePackageSelectorTests
{
    [Fact]
    public void Select_prefers_setup_exe_over_setup_zip_and_portable()
    {
        const string digest = "sha256:0123456789abcdef";
        var assets = new[]
        {
            Asset("GestureClip-v0.6.25-beta-win-x64.zip", "https://example/portable.zip", digest),
            Asset("GestureClip-Setup-v0.6.25-beta-win-x64.zip", "https://example/setup.zip", digest),
            Asset("GestureClip-Setup-v0.6.25-beta-win-x64.exe", "https://example/setup.exe", digest),
        };

        var selected = ReleasePackageSelector.Select(assets);

        Assert.NotNull(selected);
        Assert.Equal(ReleasePackageSelector.PackageKind.SetupExe, selected!.Kind);
        Assert.EndsWith(".exe", selected.Name, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(digest, selected.Digest);
    }

    [Fact]
    public void Select_prefers_setup_zip_over_portable()
    {
        var assets = new[]
        {
            Asset("GestureClip-v0.6.25-beta-win-x64.zip", "https://example/portable.zip"),
            Asset("GestureClip-Setup-v0.6.25-beta-win-x64.zip", "https://example/setup.zip"),
        };

        var selected = ReleasePackageSelector.Select(assets);

        Assert.NotNull(selected);
        Assert.Equal(ReleasePackageSelector.PackageKind.SetupZip, selected!.Kind);
        Assert.Contains("Setup", selected.Name, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Select_falls_back_to_portable_zip()
    {
        var assets = new[]
        {
            Asset("notes.txt", "https://example/notes.txt"),
            Asset("GestureClip-v0.6.25-beta-win-x64.zip", "https://example/portable.zip"),
        };

        var selected = ReleasePackageSelector.Select(assets);

        Assert.NotNull(selected);
        Assert.Equal(ReleasePackageSelector.PackageKind.PortableZip, selected!.Kind);
    }

    [Fact]
    public void Select_prefers_portable_when_requested()
    {
        var assets = new[]
        {
            Asset("GestureClip-v0.6.25-beta-win-x64.zip", "https://example/portable.zip", "sha256:aa"),
            Asset("GestureClip-Setup-v0.6.25-beta-win-x64.zip", "https://example/setup.zip", "sha256:bb"),
            Asset("GestureClip-Setup-v0.6.25-beta-win-x64.exe", "https://example/setup.exe", "sha256:cc"),
        };

        var selected = ReleasePackageSelector.Select(assets, preferPortable: true);

        Assert.NotNull(selected);
        Assert.Equal(ReleasePackageSelector.PackageKind.PortableZip, selected!.Kind);
        Assert.Contains("win-x64.zip", selected.Name, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Setup", selected.Name, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Select_prefers_portable_falls_back_to_setup_when_missing()
    {
        var assets = new[]
        {
            Asset("GestureClip-Setup-v0.6.25-beta-win-x64.exe", "https://example/setup.exe", "sha256:cc"),
        };

        var selected = ReleasePackageSelector.Select(assets, preferPortable: true);

        Assert.NotNull(selected);
        Assert.Equal(ReleasePackageSelector.PackageKind.SetupExe, selected!.Kind);
    }

    [Fact]
    public void Select_returns_null_when_no_windows_package()
    {
        var assets = new[]
        {
            Asset("README.md", "https://example/readme"),
            Asset("Source.tar.gz", "https://example/src"),
        };

        Assert.Null(ReleasePackageSelector.Select(assets));
    }

    private static GitHubReleaseUpdateCheckService.GitHubReleaseAsset Asset(
        string name,
        string url,
        string? digest = null) =>
        new(name, url, digest);
}
