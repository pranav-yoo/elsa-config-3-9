using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Persistence;

/// <summary>
/// One row per rotation key. A single atomic upsert hands out the next turn, so two tickets created at the same
/// moment always get different turns, across application instances too.
/// </summary>
public sealed class RoundRobinCursor(ApplicationDbContext db) : IRoundRobinCursor
{
    // ToListAsync runs the statement as written; SingleAsync would make EF wrap it in a SELECT, which is invalid for an INSERT.
    public async Task<long> NextTurnAsync(string rotationKey, CancellationToken ct) =>
        (await db.Database.SqlQuery<long>($"""
            INSERT INTO "Application"."RoundRobinCursors" ("Key", "NextTurn") VALUES ({rotationKey}, 1)
            ON CONFLICT ("Key") DO UPDATE SET "NextTurn" = "RoundRobinCursors"."NextTurn" + 1
            RETURNING "NextTurn" - 1 AS "Value"
            """).ToListAsync(ct)).Single();
}
