using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class HeuristicTaskMapperTests
{
    [Theory]
    [InlineData("Tymra - Microsoft Visual Studio", "devenv", "Tymra", "Development")]
    [InlineData("Tymra - JetBrains Rider", "rider64", "Tymra", "Development")]
    [InlineData("CoreLib - JetBrains Rider", "rider", "CoreLib", "Development")]
    [InlineData("Program.cs - Tymra - Visual Studio Code", "code", "Tymra", "Program.cs")]
    [InlineData("App.xaml.cs - MyWorkspace - Visual Studio Code - Insiders", "code", "MyWorkspace", "App.xaml.cs")]
    [InlineData("Tymra - Visual Studio Code", "code", "Tymra", "Development")]
    [InlineData("GitHub - Microsoft/WinUI - Google Chrome", "chrome", "Web Research", "GitHub - Microsoft/WinUI")]
    [InlineData("MDN Web Docs — Mozilla Firefox", "firefox", "Web Research", "MDN Web Docs")]
    [InlineData("Docs - API Reference — Mozilla Firefox", "firefox", "Web Research", "Docs - API Reference")]
    [InlineData("Release Notes – Microsoft Edge", "msedge", "Web Research", "Release Notes")]
    [InlineData("Spotify Free", "  spotify  ", "Spotify", "Spotify Free")]
    public void Map_ParsesWindowHeadersIntoProjectsAndTasks(string title, string process, string expectedProject, string expectedTask)
    {
        var info = new ActiveWindowInfo(title, process, 1234);
        var result = HeuristicTaskMapper.Map(info);

        Assert.Equal(expectedProject, result.ProjectName);
        Assert.Equal(expectedTask, result.TaskName);
    }

    [Fact]
    public void Map_NullOrBlankInput_ReturnsIdleUnknownActivity()
    {
        var nullResult = HeuristicTaskMapper.Map(null);
        Assert.Equal("Idle", nullResult.ProjectName);
        Assert.Equal("Unknown Activity", nullResult.TaskName);

        var blankTitle = HeuristicTaskMapper.Map(new ActiveWindowInfo("   ", "code", 10));
        Assert.Equal("Idle", blankTitle.ProjectName);

        var blankProcess = HeuristicTaskMapper.Map(new ActiveWindowInfo("Something", "  ", 10));
        Assert.Equal("Idle", blankProcess.ProjectName);
    }
}