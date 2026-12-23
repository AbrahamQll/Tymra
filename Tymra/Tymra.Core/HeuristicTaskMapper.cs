using System;

namespace Tymra.Core;

public record TaskMappingResult(
    string ProjectName,
    string TaskName
);

public static class HeuristicTaskMapper
{
    public static TaskMappingResult Map(ActiveWindowInfo windowInfo)
    {
        if (windowInfo == null || string.IsNullOrWhiteSpace(windowInfo.WindowTitle) || string.IsNullOrWhiteSpace(windowInfo.ProcessName))
        {
            return new TaskMappingResult("Idle", "Unknown Activity");
        }

        string title = windowInfo.WindowTitle.Trim();
        string process = windowInfo.ProcessName.ToLowerInvariant();

        // 1. Visual Studio / VS Code / IDEs
        if (process is "devenv" or "code" or "rider")
        {
            string[] parts = title.Split(new[] { " - ", " – " }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                return new TaskMappingResult(parts[0].Trim(), "Development");
            }
            return new TaskMappingResult("IDE Project", title);
        }

        // 2. Browsers (Chrome, Edge, Firefox)
        if (process is "chrome" or "msedge" or "firefox")
        {
            int lastDash = title.LastIndexOf(" - ");
            string pageTitle = lastDash > 0 ? title.Substring(0, lastDash).Trim() : title;

            return new TaskMappingResult("Web Research", pageTitle);
        }

        // 3. Fallback: Process name as Project, Window Title as Task
        string sanitizedProcess = char.ToUpperInvariant(process[0]) + process.Substring(1);
        return new TaskMappingResult(sanitizedProcess, title);
    }
}