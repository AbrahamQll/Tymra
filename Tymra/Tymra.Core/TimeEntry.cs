namespace Tymra.Core;

public record TimeEntry(
    long Id,
    string ProjectName,
    string TaskName,
    long StartTimestampUnix,
    long? EndTimestampUnix,
    double HourlyRate,
    bool IsBillable
);