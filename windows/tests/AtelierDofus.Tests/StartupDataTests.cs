using AtelierDofus.App.Platform;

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
}
