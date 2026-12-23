using ProjectTimer.Models;
using SQLite;

namespace ProjectTimer.Services;

public sealed class DatabaseService
{
    private readonly SQLiteAsyncConnection _database;
    private readonly TimeEntryFactory _timeEntryFactory;
    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private bool _isInitialized;

    public DatabaseService(TimeEntryFactory timeEntryFactory)
    {
        _timeEntryFactory = timeEntryFactory;
        var databasePath = Path.Combine(FileSystem.AppDataDirectory, "projecttimer.db3");
        _database = new SQLiteAsyncConnection(
            databasePath,
            SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache | SQLiteOpenFlags.FullMutex);
    }

    public async Task InitializeAsync()
    {
        if (_isInitialized)
        {
            return;
        }

        await _initializationLock.WaitAsync();
        try
        {
            if (_isInitialized)
            {
                return;
            }

            await _database.CreateTableAsync<Project>();
            await _database.CreateTableAsync<TimeEntry>();
            await _database.CreateTableAsync<ActiveTimerState>();
            await _database.CreateTableAsync<PomodoroSession>();
            await _database.ExecuteAsync("CREATE UNIQUE INDEX IF NOT EXISTS IX_PomodoroSessions_ProjectDeadline ON PomodoroSessions (ProjectId, CompletedAtUtcTicks)");
            await MigrateProjectColumnsAsync();
            await MigrateActiveTimerStateAsync();
            await MigrateActiveTimerColumnsAsync();
            _isInitialized = true;
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    private async Task MigrateProjectColumnsAsync()
    {
        var columns = await _database.QueryAsync<DatabaseColumn>("PRAGMA table_info(Projects)");
        if (columns.All(column => column.Name != "IsQuickAccess"))
        {
            await _database.ExecuteAsync(
                "ALTER TABLE Projects ADD COLUMN IsQuickAccess INTEGER NOT NULL DEFAULT 0");
        }

        if (columns.All(column => column.Name != "QuickAccessOrder"))
        {
            await _database.ExecuteAsync(
                "ALTER TABLE Projects ADD COLUMN QuickAccessOrder INTEGER NOT NULL DEFAULT 0");
        }

        var hasArchiveColumn = columns.Any(column => column.Name == "IsArchived");
        if (!hasArchiveColumn)
        {
            await _database.ExecuteAsync(
                "ALTER TABLE Projects ADD COLUMN IsArchived INTEGER NOT NULL DEFAULT 0");
        }

        // Projects created before archiving existed must remain visible. SQLite
        // databases from early builds can contain NULL in newly added columns.
        await _database.ExecuteAsync("UPDATE Projects SET IsArchived = 0 WHERE IsArchived IS NULL");
    }

    private async Task MigrateActiveTimerStateAsync()
    {
        // The first development version used ActiveTimer. Keep a running timer if
        // an existing installation is updated to the canonical ActiveTimeEntry table.
        var legacyTableExists = await _database.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = ?",
            "ActiveTimer");
        if (legacyTableExists == 0)
        {
            return;
        }

        await _database.ExecuteAsync(
            """
            INSERT OR IGNORE INTO ActiveTimeEntry (Id, ProjectId, StartedAtUtcTicks)
            SELECT Id, ProjectId, StartedAtUtcTicks
            FROM ActiveTimer
            WHERE Id = 1
            """);
    }

    private async Task MigrateActiveTimerColumnsAsync()
    {
        var columns = await _database.QueryAsync<DatabaseColumn>("PRAGMA table_info(ActiveTimeEntry)");
        if (columns.All(column => column.Name != "AccumulatedTicks"))
        {
            await _database.ExecuteAsync(
                "ALTER TABLE ActiveTimeEntry ADD COLUMN AccumulatedTicks INTEGER NOT NULL DEFAULT 0");
        }

        if (columns.All(column => column.Name != "IsPaused"))
        {
            await _database.ExecuteAsync(
                "ALTER TABLE ActiveTimeEntry ADD COLUMN IsPaused INTEGER NOT NULL DEFAULT 0");
        }

        if (columns.All(column => column.Name != "Note"))
        {
            await _database.ExecuteAsync(
                "ALTER TABLE ActiveTimeEntry ADD COLUMN Note TEXT NULL");
        }
    }

    public async Task<List<Project>> GetProjectsAsync(bool? isArchived = null)
    {
        await InitializeAsync();
        var query = _database.Table<Project>();
        if (isArchived.HasValue)
        {
            query = query.Where(project => project.IsArchived == isArchived.Value);
        }

        return await query.OrderBy(project => project.Name).ToListAsync();
    }

    public async Task<List<ProjectTotal>> GetProjectsWithTotalsAsync(bool isArchived = false)
    {
        await InitializeAsync();
        const string sql = """
            WITH ProjectTotals AS
            (
                SELECT p.Id, p.Name, p.Description, p.IsQuickAccess, p.QuickAccessOrder, p.IsArchived, p.CreatedAtUtcTicks,
                       COALESCE(SUM(t.EndUtcTicks - t.StartUtcTicks), 0) AS TotalTicks,
                       MAX(CASE
                               WHEN t.EndUtcTicks > t.CreatedAtUtcTicks THEN t.EndUtcTicks
                               ELSE t.CreatedAtUtcTicks
                           END) AS LastEntryUtcTicks
                FROM Projects p
                LEFT JOIN TimeEntries t ON t.ProjectId = p.Id
                WHERE COALESCE(p.IsArchived, 0) = ?
                GROUP BY p.Id, p.Name, p.Description, p.IsQuickAccess, p.QuickAccessOrder, p.IsArchived, p.CreatedAtUtcTicks
            )
            SELECT p.Id, p.Name, p.Description, p.IsQuickAccess, p.QuickAccessOrder, p.IsArchived, p.CreatedAtUtcTicks, p.TotalTicks
            FROM ProjectTotals p
            LEFT JOIN ActiveTimeEntry a ON a.ProjectId = p.Id
            ORDER BY MAX(
                         p.CreatedAtUtcTicks,
                         COALESCE(p.LastEntryUtcTicks, 0),
                         COALESCE(a.StartedAtUtcTicks, 0)
                     ) DESC,
                     p.Name COLLATE NOCASE
            """;
        return await _database.QueryAsync<ProjectTotal>(sql, isArchived ? 1 : 0);
    }

    public async Task<Project?> GetProjectAsync(int id)
    {
        await InitializeAsync();
        return await _database.FindAsync<Project>(id);
    }

    public async Task<int> SaveProjectAsync(Project project)
    {
        await InitializeAsync();
        project.Name = project.Name.Trim();
        project.Description = string.IsNullOrWhiteSpace(project.Description) ? null : project.Description.Trim();

        if (string.IsNullOrWhiteSpace(project.Name))
        {
            throw new ArgumentException("Bitte geben Sie einen Projektnamen ein.");
        }

        if (project.Name.Length > 200 || project.Description?.Length > 2000)
        {
            throw new ArgumentException("Projektname oder Beschreibung ist zu lang.");
        }

        if (project.Id == 0)
        {
            var rowsInserted = 0;
            await _database.RunInTransactionAsync(connection =>
            {
                var names = connection.QueryScalars<string>("SELECT Name FROM Projects");
                if (names.Any(name => string.Equals(name?.Trim(), project.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ArgumentException("Ein Projekt mit diesem Namen ist bereits vorhanden.");
                }

                project.CreatedAt = DateTime.UtcNow;
                rowsInserted = connection.Insert(project);
            });
            return rowsInserted;
        }

        var existing = await _database.FindAsync<Project>(project.Id);
        if (existing is null)
        {
            throw new InvalidOperationException("Das Projekt wurde nicht gefunden.");
        }

        project.IsQuickAccess = existing.IsQuickAccess;
        project.QuickAccessOrder = existing.QuickAccessOrder;
        project.IsArchived = existing.IsArchived;
        return await _database.UpdateAsync(project);
    }

    public async Task SetProjectQuickAccessAsync(int projectId, bool isQuickAccess)
    {
        await InitializeAsync();
        var project = await _database.FindAsync<Project>(projectId)
            ?? throw new InvalidOperationException("Das Projekt wurde nicht gefunden.");
        if (isQuickAccess && !project.IsQuickAccess)
        {
            project.QuickAccessOrder = await _database.ExecuteScalarAsync<int>(
                "SELECT COALESCE(MAX(QuickAccessOrder), 0) + 1 FROM Projects WHERE IsQuickAccess = 1");
        }

        project.IsQuickAccess = isQuickAccess;
        await _database.UpdateAsync(project);
    }

    public async Task SetProjectArchivedAsync(int projectId, bool isArchived)
    {
        await InitializeAsync();
        await _database.RunInTransactionAsync(connection =>
        {
            var project = connection.Find<Project>(projectId)
                ?? throw new InvalidOperationException("Das Projekt wurde nicht gefunden.");
            if (isArchived && connection.Table<ActiveTimerState>().Any(timer => timer.ProjectId == projectId))
            {
                throw new InvalidOperationException("Beende oder lösche die pausierte Zeiterfassung, bevor du das Projekt archivierst.");
            }

            project.IsArchived = isArchived;
            if (isArchived)
            {
                project.IsQuickAccess = false;
            }

            connection.Update(project);
        });
    }

    public async Task<int> DeleteProjectAsync(Project project)
    {
        await InitializeAsync();
        if (project.Id <= 0)
        {
            return 0;
        }

        var deleted = 0;
        await _database.RunInTransactionAsync(connection =>
        {
            var active = connection.Table<ActiveTimerState>().FirstOrDefault(timer => timer.ProjectId == project.Id);
            if (active is not null)
            {
                throw new InvalidOperationException("Ein Projekt mit laufender Zeiterfassung kann nicht gelöscht werden.");
            }

            connection.Execute("DELETE FROM TimeEntries WHERE ProjectId = ?", project.Id);
            connection.Execute("DELETE FROM PomodoroSessions WHERE ProjectId = ?", project.Id);
            deleted = connection.Delete<Project>(project.Id);
        });
        return deleted;
    }

    public async Task ClearAllDataAsync()
    {
        await InitializeAsync();
        await _database.RunInTransactionAsync(connection =>
        {
            connection.Execute("DELETE FROM ActiveTimeEntry");
            connection.Execute("DELETE FROM TimeEntries");
            connection.Execute("DELETE FROM PomodoroSessions");
            connection.Execute("DELETE FROM Projects");
        });
    }

    public async Task<List<TimeEntry>> GetTimeEntriesAsync(int projectId)
    {
        await InitializeAsync();
        return await _database.Table<TimeEntry>()
            .Where(entry => entry.ProjectId == projectId)
            .OrderByDescending(entry => entry.StartUtcTicks)
            .ToListAsync();
    }

    public async Task<int> GetTimeEntryCountAsync(int projectId)
    {
        await InitializeAsync();
        return await _database.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM TimeEntries WHERE ProjectId = ?", projectId);
    }

    public async Task<List<TimeEntry>> GetAllTimeEntriesAsync()
    {
        await InitializeAsync();
        return await _database.Table<TimeEntry>().ToListAsync();
    }

    public async Task<List<PomodoroSession>> GetPomodoroSessionsAsync(DateTime? asOfUtc = null)
    {
        await InitializeAsync();
        await _database.RunInTransactionAsync(connection =>
        {
            foreach (var timer in connection.Table<ActiveTimerState>().Where(timer => timer.PomodoroPhase == 1 && !timer.IsPaused))
            {
                RecordCompletedPomodoro(connection, timer, asOfUtc ?? DateTime.UtcNow);
            }
        });
        return await _database.Table<PomodoroSession>().ToListAsync();
    }

    public async Task ImportPomodoroSessionAsync(int projectId, DateTime completedAtUtc, bool cycleEligible = false, string? forestGroup = null)
    {
        await InitializeAsync();
        await _database.ExecuteAsync(
            "INSERT OR IGNORE INTO PomodoroSessions (ProjectId, TimerId, CompletedAtUtcTicks, CycleEligible, ForestGroup) VALUES (?, 0, ?, ?, ?)",
            projectId, completedAtUtc.ToUniversalTime().Ticks, cycleEligible, forestGroup);
    }

    private static void RecordCompletedPomodoro(SQLiteConnection connection, ActiveTimerState timer, DateTime atUtc)
    {
        if (timer.PomodoroPhase == 1 && !timer.IsPaused && timer.PomodoroDeadlineUtcTicks > 0
            && timer.PomodoroDeadlineUtcTicks <= atUtc.Ticks)
        {
            connection.Execute(
                "INSERT OR IGNORE INTO PomodoroSessions (ProjectId, TimerId, CompletedAtUtcTicks, CycleEligible) " +
                "SELECT ?, ?, ?, 1 WHERE NOT EXISTS (SELECT 1 FROM PomodoroSessions WHERE TimerId = ? AND CompletedAtUtcTicks = ?)",
                timer.ProjectId, timer.Id, timer.PomodoroDeadlineUtcTicks, timer.Id, timer.PomodoroDeadlineUtcTicks);
        }
    }

    public async Task<TimeEntry?> GetTimeEntryAsync(int id)
    {
        await InitializeAsync();
        return await _database.FindAsync<TimeEntry>(id);
    }

    public async Task<TimeSpan> GetTotalDurationAsync(int projectId)
    {
        await InitializeAsync();
        var totalTicks = await _database.ExecuteScalarAsync<long>(
            "SELECT COALESCE(SUM(EndUtcTicks - StartUtcTicks), 0) FROM TimeEntries WHERE ProjectId = ?",
            projectId);
        return TimeSpan.FromTicks(Math.Max(0, totalTicks));
    }

    public async Task<int> SaveTimeEntryAsync(TimeEntry entry)
    {
        await InitializeAsync();
        _timeEntryFactory.Validate(entry);

        if (await _database.FindAsync<Project>(entry.ProjectId) is null)
        {
            throw new InvalidOperationException("Das zugehörige Projekt existiert nicht mehr.");
        }

        if (entry.Id == 0)
        {
            entry.CreatedAt = DateTime.UtcNow;
            return await _database.InsertAsync(entry);
        }

        var existing = await _database.FindAsync<TimeEntry>(entry.Id)
            ?? throw new InvalidOperationException("Der Zeiteintrag wurde nicht gefunden.");
        if (existing.ProjectId != entry.ProjectId)
        {
            throw new InvalidOperationException("Ein Zeiteintrag kann nicht in ein anderes Projekt verschoben werden.");
        }

        return await _database.UpdateAsync(entry);
    }

    public async Task<int> DeleteTimeEntryAsync(TimeEntry entry)
    {
        await InitializeAsync();
        return entry.Id <= 0 ? 0 : await _database.DeleteAsync(entry);
    }

    public async Task<ActiveTimerState?> GetActiveTimerAsync()
    {
        await InitializeAsync();
        return await _database.Table<ActiveTimerState>()
            .Where(timer => !timer.IsPaused)
            .FirstOrDefaultAsync();
    }

    public async Task<ActiveTimerState?> GetTimerForProjectAsync(int projectId)
    {
        await InitializeAsync();
        return await _database.Table<ActiveTimerState>()
            .Where(timer => timer.ProjectId == projectId)
            .FirstOrDefaultAsync();
    }

    public async Task<List<ActiveTimerState>> GetTimerStatesAsync()
    {
        await InitializeAsync();
        return await _database.Table<ActiveTimerState>().ToListAsync();
    }

    public async Task StartTimerAsync(ActiveTimerState state)
    {
        await InitializeAsync();
        state.Note = _timeEntryFactory.NormalizeNote(state.Note);
        await _database.RunInTransactionAsync(connection =>
        {
            if (connection.Find<Project>(state.ProjectId) is null)
            {
                throw new InvalidOperationException("Das Projekt existiert nicht mehr.");
            }

            if (connection.Table<ActiveTimerState>().Any(timer => !timer.IsPaused))
            {
                throw new InvalidOperationException("Es läuft bereits eine Zeiterfassung.");
            }

            if (connection.Table<ActiveTimerState>().Any(timer => timer.ProjectId == state.ProjectId))
            {
                throw new InvalidOperationException("Für dieses Projekt ist bereits eine Zeiterfassung pausiert.");
            }

            connection.Insert(state);
        });
    }

    public async Task PauseTimerAsync(ActiveTimerState expectedState, TimeEntry? pausedEntry, TimeSpan elapsed)
    {
        await InitializeAsync();
        if (pausedEntry is not null)
        {
            _timeEntryFactory.Validate(pausedEntry);
        }

        await _database.RunInTransactionAsync(connection =>
        {
            var current = FindExpectedActiveTimer(connection, expectedState);
            if (current.IsPaused)
            {
                throw new InvalidOperationException("Die Zeiterfassung ist bereits pausiert.");
            }

            RecordCompletedPomodoro(connection, current, current.StartedAtUtc.Add(elapsed));

            if (pausedEntry is not null)
            {
                connection.Insert(pausedEntry);
            }

            current.AccumulatedTicks += Math.Max(0, elapsed.Ticks);
            current.IsPaused = true;
            current.PomodoroPhase = 0;
            connection.Update(current);
        });
    }

    public async Task<ActiveTimerState> SwitchPomodoroAsync(ActiveTimerState expectedState, int targetProjectId, DateTime switchedAtUtc, TimeEntry? completedEntry)
    {
        await InitializeAsync();
        if (completedEntry is not null)
        {
            _timeEntryFactory.Validate(completedEntry);
        }

        ActiveTimerState? switchedTimer = null;
        await _database.RunInTransactionAsync(connection =>
        {
            var current = FindExpectedActiveTimer(connection, expectedState);
            if (current.PomodoroPhase is < 1 or > 2 || current.PomodoroPhase != expectedState.PomodoroPhase
                || current.PomodoroDeadlineUtcTicks != expectedState.PomodoroDeadlineUtcTicks)
            {
                throw new InvalidOperationException("Die Pomodoro-Sitzung wurde zwischenzeitlich geändert.");
            }
            if (targetProjectId == current.ProjectId || connection.Find<Project>(targetProjectId) is null)
            {
                throw new InvalidOperationException("Das Zielprojekt ist ungültig.");
            }
            if (connection.Table<ActiveTimerState>().Any(timer => !timer.IsPaused && timer.Id != current.Id))
            {
                throw new InvalidOperationException("Für ein anderes Projekt läuft bereits eine Zeiterfassung.");
            }

            var target = connection.Table<ActiveTimerState>().FirstOrDefault(timer => timer.ProjectId == targetProjectId);
            if (target is not null && (!target.IsPaused || target.PomodoroPhase != 0))
            {
                throw new InvalidOperationException("Die Zeiterfassung des Zielprojekts kann nicht fortgesetzt werden.");
            }

            RecordCompletedPomodoro(connection, current, switchedAtUtc);
            if (completedEntry is not null)
            {
                connection.Insert(completedEntry);
            }

            if (target is null)
            {
                connection.Insert(new ActiveTimerState
                {
                    ProjectId = current.ProjectId,
                    StartedAtUtcTicks = current.StartedAtUtcTicks,
                    AccumulatedTicks = current.AccumulatedTicks + (current.IsPaused ? 0 : Math.Max(0, (switchedAtUtc - current.StartedAtUtc).Ticks)),
                    IsPaused = true,
                    Note = current.Note
                });
            }
            else
            {
                connection.Delete(target);
            }

            // Keep the Pomodoro timer ID so a completed focus phase is recorded only once across project changes.
            current.ProjectId = targetProjectId;
            current.StartedAtUtc = switchedAtUtc;
            current.AccumulatedTicks = target?.AccumulatedTicks ?? 0;
            current.Note = target?.Note;
            connection.Update(current);
            switchedTimer = current;
        });
        return switchedTimer ?? throw new InvalidOperationException("Das Projekt konnte nicht gewechselt werden.");
    }

    public async Task<ActiveTimerState> ResumeTimerAsync(int projectId, DateTime resumedAtUtc)
    {
        await InitializeAsync();
        ActiveTimerState? resumedTimer = null;
        await _database.RunInTransactionAsync(connection =>
        {
            var current = connection.Table<ActiveTimerState>()
                .FirstOrDefault(timer => timer.ProjectId == projectId)
                ?? throw new InvalidOperationException("Es läuft keine Zeiterfassung.");
            if (current.ProjectId != projectId)
            {
                throw new InvalidOperationException("Die pausierte Zeiterfassung gehört zu einem anderen Projekt.");
            }

            if (!current.IsPaused)
            {
                throw new InvalidOperationException("Die Zeiterfassung läuft bereits.");
            }

            if (connection.Table<ActiveTimerState>().Any(timer => !timer.IsPaused))
            {
                throw new InvalidOperationException("Für ein anderes Projekt läuft bereits eine Zeiterfassung.");
            }

            current.StartedAtUtc = resumedAtUtc;
            current.IsPaused = false;
            current.PomodoroPhase = 0;
            connection.Update(current);
            resumedTimer = current;
        });
        return resumedTimer ?? throw new InvalidOperationException("Die Zeiterfassung konnte nicht fortgesetzt werden.");
    }

    public async Task<ActiveTimerState> AdvancePomodoroAsync(ActiveTimerState expectedState, DateTime nowUtc, TimeEntry? completedEntry, bool longBreak = false, int longBreakMinutes = 0)
    {
        await InitializeAsync();
        if (completedEntry is not null)
        {
            _timeEntryFactory.Validate(completedEntry);
        }

        ActiveTimerState? updated = null;
        await _database.RunInTransactionAsync(connection =>
        {
            var current = FindExpectedActiveTimer(connection, expectedState);
            if (current.PomodoroPhase != expectedState.PomodoroPhase || current.PomodoroPhase is < 1 or > 2)
            {
                throw new InvalidOperationException("Die Pomodoro-Phase wurde zwischenzeitlich geändert.");
            }

            if (current.PomodoroPhase == 1)
            {
                if (current.IsPaused)
                {
                    throw new InvalidOperationException("Die Zeiterfassung ist pausiert.");
                }
                RecordCompletedPomodoro(connection, current, nowUtc);
                if (!current.PomodoroCountBreaks)
                {
                    if (completedEntry is not null)
                    {
                        connection.Insert(completedEntry);
                    }
                    current.AccumulatedTicks += Math.Max(0, (nowUtc - current.StartedAtUtc).Ticks);
                    current.IsPaused = true;
                }
                current.PomodoroPhase = 2;
                current.PomodoroIsLongBreak = longBreak;
                current.PomodoroCurrentBreakMinutes = longBreak ? longBreakMinutes : current.PomodoroBreakMinutes;
                if (longBreak)
                {
                    var group = Guid.NewGuid().ToString("N");
                    var pending = connection.Table<PomodoroSession>()
                        .Where(session => session.CycleEligible && session.ForestGroup == null)
                        .ToList()
                        .Where(session => session.IsPendingOn(nowUtc));
                    foreach (var session in pending)
                    {
                        connection.Execute("UPDATE PomodoroSessions SET ForestGroup = ? WHERE Id = ?", group, session.Id);
                    }
                }
                current.PomodoroDeadlineUtcTicks = nowUtc.AddMinutes(current.PomodoroCurrentBreakMinutes).Ticks;
            }
            else
            {
                if (current.IsPaused)
                {
                    if (connection.Table<ActiveTimerState>().Any(timer => !timer.IsPaused))
                    {
                        throw new InvalidOperationException("Für ein anderes Projekt läuft bereits eine Zeiterfassung.");
                    }
                    current.StartedAtUtc = nowUtc;
                    current.IsPaused = false;
                }
                current.PomodoroPhase = 1;
                current.PomodoroIsLongBreak = false;
                current.PomodoroCurrentBreakMinutes = 0;
                current.PomodoroDeadlineUtcTicks = nowUtc.AddMinutes(current.PomodoroFocusMinutes).Ticks;
            }
            connection.Update(current);
            updated = current;
        });
        return updated ?? throw new InvalidOperationException("Die Pomodoro-Phase konnte nicht gewechselt werden.");
    }

    public async Task<ActiveTimerState> UpdateTimerNoteAsync(ActiveTimerState expectedState, string? note)
    {
        await InitializeAsync();
        ActiveTimerState? updatedTimer = null;
        var normalizedNote = _timeEntryFactory.NormalizeNote(note);
        await _database.RunInTransactionAsync(connection =>
        {
            var current = FindExpectedActiveTimer(connection, expectedState);
            current.Note = normalizedNote;
            connection.Update(current);
            updatedTimer = current;
        });

        return updatedTimer ?? throw new InvalidOperationException("Der Kommentar konnte nicht gespeichert werden.");
    }

    public async Task CompleteTimerAsync(ActiveTimerState expectedState, TimeEntry? completedEntry, DateTime? completedAtUtc = null)
    {
        await InitializeAsync();
        if (completedEntry is not null)
        {
            _timeEntryFactory.Validate(completedEntry);
        }

        await _database.RunInTransactionAsync(connection =>
        {
            var current = FindExpectedActiveTimer(connection, expectedState);
            RecordCompletedPomodoro(connection, current, completedAtUtc ?? DateTime.UtcNow);
            if (current.IsPaused && completedEntry is not null)
            {
                throw new InvalidOperationException("Eine pausierte Zeiterfassung kann nicht weiterlaufen.");
            }

            if (connection.Find<Project>(current.ProjectId) is null)
            {
                throw new InvalidOperationException("Das zugehörige Projekt existiert nicht mehr.");
            }

            if (completedEntry is not null)
            {
                connection.Insert(completedEntry);
            }
            connection.Delete(current);
        });
    }

    private static ActiveTimerState FindExpectedActiveTimer(SQLiteConnection connection, ActiveTimerState expectedState)
    {
        var current = connection.Find<ActiveTimerState>(expectedState.Id)
            ?? throw new InvalidOperationException("Es läuft keine Zeiterfassung.");
        if (current.ProjectId != expectedState.ProjectId
            || current.StartedAtUtcTicks != expectedState.StartedAtUtcTicks
            || current.AccumulatedTicks != expectedState.AccumulatedTicks
            || current.IsPaused != expectedState.IsPaused
            || current.Note != expectedState.Note)
        {
            throw new InvalidOperationException("Der laufende Timer wurde zwischenzeitlich geändert.");
        }

        return current;
    }

    private sealed class DatabaseColumn
    {
        public string Name { get; set; } = string.Empty;
    }
}
