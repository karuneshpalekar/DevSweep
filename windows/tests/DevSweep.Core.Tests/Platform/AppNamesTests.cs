using DevSweep.Core.Platform;
using Xunit;

namespace DevSweep.Core.Tests.Platform;

public sealed class AppNamesTests
{
    [Theory]
    [InlineData("chrome", "Chrome")]
    [InlineData("msedge.exe", "Microsoft Edge")]
    [InlineData("Code", "Visual Studio Code")]
    [InlineData("idea64", "IntelliJ IDEA")]
    [InlineData("somethingelse", "Somethingelse")]
    [InlineData("", "")]
    public void A_process_name_becomes_the_name_people_know(string process, string expected)
        => Assert.Equal(expected, AppNames.Friendly(process));

    [Fact]
    public void Two_processes_of_one_app_are_named_once()
        => Assert.Equal("the Android emulator, Chrome", AppNames.Join(["emulator", "qemu-system-x86_64", "chrome"]));
}
