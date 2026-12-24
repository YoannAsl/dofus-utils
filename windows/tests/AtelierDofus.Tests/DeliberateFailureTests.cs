namespace AtelierDofus.Tests;

public class DeliberateFailureTests
{
    [Fact]
    public void Fails_on_purpose_to_check_the_workflow() => Assert.Equal(1, 2);
}
