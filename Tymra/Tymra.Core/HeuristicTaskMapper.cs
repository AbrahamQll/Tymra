using System;

namespace Tymra.Core;

public record TaskMappingResult(
    string ProjectName,
    string TaskName
);

public static class HeuristicTaskMapper
{
    private static readonly string[] IdeSeparators = { " - ", " – ", " — " };

    public static TaskMappingResult Map(ActiveWindowInfo? windowInfo)
    {
        if (windowInfo == null || string.IsNullOrWhiteSpace(windowInfo.WindowTitle) || string.IsNullOrWhiteSpace(windowInfo.ProcessName))
        {
            return new TaskMappingResult("Idle", "Unknown Activity");
        }

        string title = windowInfo.WindowTitle.Trim();
        string process = windowInfo.ProcessName.Trim().ToLowerInvariant();

        // 1. VS Code: "<File> - <Workspace> - Visual Studio Code" (or "- Insiders")
        if (process == "code")
        {
            string[] parts = title.Split(IdeSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length >= 3)
            {
                int endIdx = parts.Length - 1;
                if (endIdx >= 3 && parts[endIdx].Equals("Insiders", StringComparison.OrdinalIgnoreCase))
                {
                    endIdx--;
                }

                // parts[endIdx] is "Visual Studio Code", parts[endIdx - 1] is the workspace name
                string workspace = parts[endIdx - 1];
                string fileName = parts[0];
                string task = string.IsNullOrWhiteSpace(fileName) ? "Development" : fileName;
                return new TaskMappingResult(workspace, task);
            }

            if (parts.Length == 2)
            {
                return new TaskMappingResult(parts[0], "Development");
            }

            return new TaskMappingResult("IDE Project", title);
        }

        // 2. Visual Studio / Rider (32-bit & 64-bit)
        if (process is "devenv" or "rider" or "rider64")
        {
            string[] parts = title.Split(IdeSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length >= 2)
            {
                return new TaskMappingResult(parts[0], "Development");
            }

            return new TaskMappingResult("IDE Project", title);
        }

        // 3. Browsers (Chrome, Edge, Firefox) — handle ASCII hyphen, en-dash, and Firefox em-dash
        if (process is "chrome" or "msedge" or "firefox")
        {
            int lastDash = Math.Max(
                title.LastIndexOf(" - ", StringComparison.Ordinal),
                Math.Max(
                    title.LastIndexOf(" — ", StringComparison.Ordinal),
                    title.LastIndexOf(" – ", StringComparison.Ordinal)));

            string pageTitle = lastDash > 0 ? title.Substring(0, lastDash).Trim() : title;
            return new TaskMappingResult("Web Research", pageTitle);
        }

        // 4. Fallback: Process name as Project, Window Title as Task
        string sanitizedProcess = process.Length > 1
            ? char.ToUpperInvariant(process[0]) + process.Substring(1)
            : char.ToUpperInvariant(process[0]).ToString();
        return new TaskMappingResult(sanitizedProcess, title);
    }
}
