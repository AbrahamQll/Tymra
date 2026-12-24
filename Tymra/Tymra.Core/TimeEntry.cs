namespace Tymra.Core;

public record TimeEntry(
    long Id,
    string ProjectName,
    string TaskName,
    long StartTimestampUnix,
    long? EndTimestampUnix,
    double HourlyRate,
    bool IsBillable
)
{
    public decimal ExactHourlyRate => double.IsFinite(HourlyRate) && HourlyRate > 0.0 ? (decimal)HourlyRate : 0.00m;
}
