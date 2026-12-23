using SQLite;

namespace ProjectTimer.Models;

[Table("PomodoroSessions")]
public sealed class PomodoroSession
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int TimerId { get; set; }
    public long CompletedAtUtcTicks { get; set; }
    public bool CycleEligible { get; set; }
    public string? ForestGroup { get; set; }

    public bool IsPendingOn(DateTime asOfUtc)
    {
        var utc = asOfUtc.ToUniversalTime();
        return CycleEligible && ForestGroup is null && CompletedAtUtcTicks <= utc.Ticks
            && new DateTime(CompletedAtUtcTicks, DateTimeKind.Utc).ToLocalTime().Date == utc.ToLocalTime().Date;
    }
}
