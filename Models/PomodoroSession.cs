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
}
