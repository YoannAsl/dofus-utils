using AtelierDofus.App.Platform;
using AtelierDofus.Core.Storage;

namespace AtelierDofus.Tests;

public sealed class StartupDataTests
{
    [Theory]
    [InlineData()]
    [InlineData("--data-dir")]
    public void A_test_never_starts_on_the_real_data(params string[] arguments) => Assert.Throws<InvalidOperationException>(() => StartupData.DirectoryFrom(arguments));

    [Fact]
    public void Starts_on_the_folder_it_is_given()
    {
        using var data = new TemporaryData();
        Assert.Equal(data.Directory.Path, StartupData.DirectoryFrom(["--data-dir", data.Directory.Path]).Path);
    }

    [Theory]
    [InlineData()]
    [InlineData("--data-dir")]
    public void A_development_build_refuses_the_real_data_and_says_how_to_start(params string[] arguments)
    {
        var refusal = Assert.Throws<DataDirectoryRequiredException>(() => StartupData.DirectoryFrom(arguments, startedAsApp: true, published: false));
        Assert.Contains("--data-dir", refusal.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Any_build_starts_on_the_folder_it_is_given(bool published)
    {
        using var data = new TemporaryData();
        Assert.Equal(data.Directory.Path, StartupData.DirectoryFrom(["--data-dir", data.Directory.Path], startedAsApp: true, published).Path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_folder_can_follow_an_equals_sign(bool published)
    {
        using var data = new TemporaryData();
        Assert.Equal(data.Directory.Path, StartupData.DirectoryFrom([$"--data-dir={data.Directory.Path}"], startedAsApp: true, published).Path);
    }

    [Theory]
    [InlineData("--data-dir")]
    [InlineData("--data-dir", "")]
    [InlineData("--data-dir", " ")]
    [InlineData("--data-dir", "--other")]
    [InlineData("--data-dir=")]
    [InlineData("--data-dir= ")]
    [InlineData("--DATA-DIR", @"C:\Temp\test")]
    [InlineData(@"--Data-Dir=C:\Temp\test")]
    [InlineData(@"--data-dir:C:\Temp\test")]
    [InlineData(@"--data-dir C:\Temp\test")]
    [InlineData("-data-dir", @"C:\Temp\test")]
    [InlineData("–data-dir", @"C:\Temp\test")]
    [InlineData("/data-dir", @"C:\Temp\test")]
    [InlineData("--datadir", @"C:\Temp\test")]
    [InlineData("--data_dir", @"C:\Temp\test")]
    [InlineData("--data-dri", @"C:\Temp\test")]
    [InlineData("--data", @"C:\Temp\test")]
    public void A_malformed_option_never_opens_the_real_data(params string[] arguments)
    {
        foreach (var published in new[] { false, true })
        {
            var refusal = Assert.Throws<DataDirectoryRequiredException>(() => StartupData.DirectoryFrom(arguments, startedAsApp: true, published));
            Assert.Contains("--data-dir", refusal.Message);
        }
    }

    [Fact]
    public void A_published_build_opens_the_real_data_by_default() => Assert.Equal(DataDirectory.Default, StartupData.DirectoryFrom([], startedAsApp: true, published: true));

    [Fact]
    public void Another_argument_changes_nothing() => Assert.Equal(DataDirectory.Default, StartupData.DirectoryFrom(["--other"], startedAsApp: true, published: true));

    [Fact]
    public void The_app_built_for_the_tests_is_a_development_build() => Assert.False(StartupData.IsPublished(typeof(StartupData).Assembly));
}
