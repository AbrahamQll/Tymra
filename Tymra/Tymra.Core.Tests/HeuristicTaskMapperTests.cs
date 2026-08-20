using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class HeuristicTaskMapperTests
{
    [Theory]
    [InlineData("Tymra - Microsoft Visual Studio", "devenv", "Tymra", "Development")]
    [InlineData("GitHub - Microsoft/WinUI - Google Chrome", "chrome", "Web Research", "GitHub - Microsoft/WinUI")]
    [InlineData("Spotify Free", "spotify", "Spotify", "Spotify Free")]
    public void Map_ParsesWindowHeadersIntoProjectsAndTasks(string title, string process, string expectedProject, string expectedTask)
    {
        var info = new ActiveWindowInfo(title, process, 1234);
        var result = HeuristicTaskMapper.Map(info);

        Assert.Equal(expectedProject, result.ProjectName);
        Assert.Equal(expectedTask, result.TaskName);
    }
}