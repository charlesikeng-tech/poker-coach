using System.IO.Compression;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;
using PokerCoach.Application.Import;
using PokerCoach.Domain.Poker;
using PokerCoach.Domain.Tournaments;
using PokerCoach.HandHistories;
using PokerCoach.Infrastructure.Persistence;
using PokerCoach.Infrastructure.Poker;

namespace PokerCoach.Infrastructure.Import;

/// <summary>
/// Writes use hand-written SQL: insert-or-get (<c>ON CONFLICT</c>) and queue claims
/// (<c>FOR UPDATE SKIP LOCKED</c>) have no EF Core equivalent, and they are what makes the import
/// idempotent and safe with several workers. Reads stay LINQ projections. Scoped: one instance per
/// processed file or HTTP request.
/// </summary>
internal sealed class ImportStore(PokerCoachDbContext db, TimeProvider time) : IImportStore
{
    /// <summary>A worker that holds a file longer than this is presumed dead and the file is claimed again.</summary>
    internal static readonly TimeSpan ClaimDuration = TimeSpan.FromMinutes(10);

    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Commands per <see cref="NpgsqlBatch"/>. Larger batches mean fewer round-trips; 2 000 keeps the
    /// parameter count well under PostgreSQL's 65 535 limit even for the widest INSERT (22 params × 2 000 = 44 000).
    /// </summary>
    private const int BatchChunkSize = 2_000;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private NpgsqlTransaction? transaction;

    public async Task<IReadOnlyList<QueuedFile>> EnqueueAsync(Guid userId, Guid batchId, IReadOnlyList<FileToImport> files, CancellationToken cancellationToken)
    {
        var results = new List<QueuedFile>(files.Count);
        foreach (var file in files)
        {
            var gzip = Compress(file.Content);
            results.Add(await EnqueueOneAsync(userId, batchId, file, gzip, cancellationToken));
        }

        return results;
    }

    private async Task<QueuedFile> EnqueueOneAsync(Guid userId, Guid batchId, FileToImport file, byte[] gzip, CancellationToken cancellationToken)
    {
        // A file that failed before is queued again (the parser may have been fixed since); any other
        // known file is reported as already imported.
        const string Sql = """
            INSERT INTO import.imported_files
                (id, user_id, batch_id, file_name, content_sha256, content_gzip, size_bytes, status, attempts, created_at)
            VALUES (@id, @user_id, @batch_id, @file_name, @sha, @gzip, @size, 'pending', 0, @now)
            ON CONFLICT (user_id, content_sha256) DO UPDATE
                SET status = 'pending', attempts = 0, locked_until = NULL, error_code = NULL, kind = NULL,
                    hands_imported = NULL, hands_already_present = NULL, hands_rejected = NULL, rejections = NULL,
                    completed_at = NULL, batch_id = EXCLUDED.batch_id, file_name = EXCLUDED.file_name
                WHERE imported_files.status = 'failed'
            RETURNING id
            """;

        // Two attempts: the existing row may be deleted (account removal) between the insert and the read.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using (var insert = await CommandAsync(Sql, cancellationToken))
            {
                Add(insert, "id", NpgsqlDbType.Uuid, Guid.CreateVersion7(time.GetUtcNow()));
                Add(insert, "user_id", NpgsqlDbType.Uuid, userId);
                Add(insert, "batch_id", NpgsqlDbType.Uuid, batchId);
                Add(insert, "file_name", NpgsqlDbType.Text, file.FileName);
                Add(insert, "sha", NpgsqlDbType.Char, file.ContentSha256);
                Add(insert, "gzip", NpgsqlDbType.Bytea, gzip);
                Add(insert, "size", NpgsqlDbType.Bigint, (long)file.Content.Length);
                Add(insert, "now", NpgsqlDbType.TimestampTz, time.GetUtcNow());
                if (await insert.ExecuteScalarAsync(cancellationToken) is Guid queuedId)
                {
                    return new QueuedFile(queuedId, file.FileName, ImportFileStatus.Pending, AlreadyImported: false);
                }
            }

            await using var select = await CommandAsync(
                "SELECT id, status FROM import.imported_files WHERE user_id = @user_id AND content_sha256 = @sha",
                cancellationToken);
            Add(select, "user_id", NpgsqlDbType.Uuid, userId);
            Add(select, "sha", NpgsqlDbType.Char, file.ContentSha256);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                return new QueuedFile(reader.GetGuid(0), file.FileName, ImportStatusText.ToStatus(reader.GetString(1)), AlreadyImported: true);
            }
        }

        throw new InvalidOperationException("The imported file disappeared while being queued twice in a row.");
    }

    public async Task<IReadOnlyList<ImportBatchSummary>> GetRecentBatchesAsync(Guid userId, int limit, CancellationToken cancellationToken)
    {
        var batches = await (
            from file in db.Set<ImportedFileRecord>().AsNoTracking()
            where file.UserId == userId
            group file by file.BatchId into g
            orderby g.Max(f => f.CreatedAt) descending
            select new
            {
                BatchId = g.Key,
                CreatedAt = g.Max(f => f.CreatedAt),
                TotalFiles = g.Count(),
                TotalHands = g.Sum(f => (int?)f.HandsImported ?? 0),
                TotalTournaments = g.Count(f => f.Kind == ImportStatusText.TournamentSummary && f.Status == ImportStatusText.Completed),
                HasPending = g.Any(f => f.Status == ImportStatusText.Pending || f.Status == ImportStatusText.Processing),
                HasFailed = g.Any(f => f.Status == ImportStatusText.Failed),
            })
            .Take(limit)
            .ToListAsync(cancellationToken);

        return batches.Select(b => new ImportBatchSummary(
            b.BatchId,
            b.CreatedAt,
            b.TotalFiles,
            b.TotalHands,
            b.TotalTournaments,
            b.HasPending ? ImportBatchStatus.InProgress
                : b.HasFailed ? ImportBatchStatus.Failed
                : ImportBatchStatus.Completed))
            .ToList();
    }

    public async Task<IReadOnlyList<ImportedFileView>> GetBatchAsync(Guid userId, Guid batchId, CancellationToken cancellationToken)
    {
        var rows = await (
            from file in db.Set<ImportedFileRecord>().AsNoTracking()
            join account in db.Set<PokerAccountRecord>() on file.PokerAccountId equals (Guid?)account.Id into accounts
            from account in accounts.DefaultIfEmpty()
            where file.UserId == userId && file.BatchId == batchId
            orderby file.FileName
            select new
            {
                file.Id,
                file.FileName,
                file.Status,
                file.Kind,
                file.ErrorCode,
                ScreenName = account == null ? null : account.ScreenName,
                file.HandsImported,
                file.HandsAlreadyPresent,
                file.HandsRejected,
                file.CreatedAt,
                file.CompletedAt,
            }).ToListAsync(cancellationToken);

        return rows.Select(r => new ImportedFileView(
                r.Id,
                r.FileName,
                ImportStatusText.ToStatus(r.Status),
                ImportStatusText.ToKind(r.Kind),
                r.ErrorCode,
                r.ScreenName,
                r.HandsImported,
                r.HandsAlreadyPresent,
                r.HandsRejected,
                r.CreatedAt,
                r.CompletedAt))
            .ToList();
    }

    public async Task<ClaimedFile?> ClaimNextAsync(int maxAttempts, CancellationToken cancellationToken)
    {
        // Claims abandoned by crashed workers too many times: give up on those files.
        const string ExhaustSql = """
            UPDATE import.imported_files
            SET status = 'failed', error_code = @error_code, locked_until = NULL, completed_at = @now
            WHERE status = 'processing' AND locked_until < @now AND attempts >= @max_attempts
            """;

        // SKIP LOCKED: concurrent workers each take a different file instead of waiting on the same one.
        const string ClaimSql = """
            UPDATE import.imported_files AS f
            SET status = 'processing', attempts = f.attempts + 1, locked_until = @claim_until
            FROM (
                SELECT id FROM import.imported_files
                WHERE status IN ('pending', 'processing')
                  AND (locked_until IS NULL OR locked_until < @now)
                  AND attempts < @max_attempts
                ORDER BY created_at
                LIMIT 1
                FOR UPDATE SKIP LOCKED
            ) AS next
            WHERE f.id = next.id
            RETURNING f.id, f.user_id, f.file_name, f.content_gzip, f.attempts
            """;

        var now = time.GetUtcNow();
        await using (var exhaust = await CommandAsync(ExhaustSql, cancellationToken))
        {
            Add(exhaust, "error_code", NpgsqlDbType.Text, ImportErrorCodes.ProcessingFailed);
            Add(exhaust, "now", NpgsqlDbType.TimestampTz, now);
            Add(exhaust, "max_attempts", NpgsqlDbType.Integer, maxAttempts);
            await exhaust.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var claim = await CommandAsync(ClaimSql, cancellationToken);
        Add(claim, "now", NpgsqlDbType.TimestampTz, now);
        Add(claim, "claim_until", NpgsqlDbType.TimestampTz, now + ClaimDuration);
        Add(claim, "max_attempts", NpgsqlDbType.Integer, maxAttempts);
        await using var reader = await claim.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new ClaimedFile(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            Decompress(reader.GetFieldValue<byte[]>(3)),
            reader.GetInt32(4));
    }

    public async Task CompleteAsync(Guid fileId, FileOutcome outcome, CancellationToken cancellationToken)
    {
        const string Sql = """
            UPDATE import.imported_files
            SET status = @status, kind = @kind, error_code = @error_code, poker_account_id = @poker_account_id,
                hands_imported = @hands_imported, hands_already_present = @hands_already_present,
                hands_rejected = @hands_rejected, rejections = @rejections, locked_until = NULL, completed_at = @now
            WHERE id = @id
            """;

        await using var command = await CommandAsync(Sql, cancellationToken);
        Add(command, "id", NpgsqlDbType.Uuid, fileId);
        Add(command, "status", NpgsqlDbType.Text, ImportStatusText.From(outcome.Status));
        Add(command, "kind", NpgsqlDbType.Text, ImportStatusText.From(outcome.Kind));
        Add(command, "error_code", NpgsqlDbType.Text, outcome.ErrorCode);
        Add(command, "poker_account_id", NpgsqlDbType.Uuid, outcome.PokerAccountId);
        Add(command, "hands_imported", NpgsqlDbType.Integer, outcome.HandsImported);
        Add(command, "hands_already_present", NpgsqlDbType.Integer, outcome.HandsAlreadyPresent);
        Add(command, "hands_rejected", NpgsqlDbType.Integer, outcome.HandsRejected);
        Add(command, "rejections", NpgsqlDbType.Jsonb, outcome.Rejections.Count == 0 ? null : JsonSerializer.Serialize(outcome.Rejections, JsonOptions));
        Add(command, "now", NpgsqlDbType.TimestampTz, time.GetUtcNow());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task ReleaseAfterErrorAsync(Guid fileId, int maxAttempts, CancellationToken cancellationToken)
    {
        const string Sql = """
            UPDATE import.imported_files
            SET status = CASE WHEN attempts >= @max_attempts THEN 'failed' ELSE 'pending' END,
                error_code = CASE WHEN attempts >= @max_attempts THEN @error_code END,
                completed_at = CASE WHEN attempts >= @max_attempts THEN @now END,
                locked_until = CASE WHEN attempts >= @max_attempts THEN NULL ELSE @retry_at END
            WHERE id = @id AND status = 'processing'
            """;

        var now = time.GetUtcNow();
        await using var command = await CommandAsync(Sql, cancellationToken);
        Add(command, "id", NpgsqlDbType.Uuid, fileId);
        Add(command, "max_attempts", NpgsqlDbType.Integer, maxAttempts);
        Add(command, "error_code", NpgsqlDbType.Text, ImportErrorCodes.ProcessingFailed);
        Add(command, "now", NpgsqlDbType.TimestampTz, now);
        Add(command, "retry_at", NpgsqlDbType.TimestampTz, now + RetryDelay);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        if (transaction is not null)
        {
            throw new InvalidOperationException("Nested import transactions are not supported.");
        }

        await using var efTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        transaction = (NpgsqlTransaction)efTransaction.GetDbTransaction();
        try
        {
            var result = await work(cancellationToken);
            await efTransaction.CommitAsync(cancellationToken);
            return result;
        }
        finally
        {
            // Disposing without commit rolls back.
            transaction = null;
        }
    }

    public async Task<Guid> GetOrCreatePokerAccountAsync(Guid userId, PokerRoom room, string screenName, CancellationToken cancellationToken)
    {
        // Two statements on purpose: in one statement (CTE), a row inserted concurrently by another
        // transaction would be invisible to the read part, and the account would come back empty.
        await using (var insert = await CommandAsync(
            """
            INSERT INTO poker.poker_accounts (id, user_id, room, screen_name, created_at)
            VALUES (@id, @user_id, @room, @screen_name, @now)
            ON CONFLICT (user_id, room, screen_name) DO NOTHING
            """,
            cancellationToken))
        {
            Add(insert, "id", NpgsqlDbType.Uuid, Guid.CreateVersion7(time.GetUtcNow()));
            Add(insert, "user_id", NpgsqlDbType.Uuid, userId);
            Add(insert, "room", NpgsqlDbType.Integer, (int)room);
            Add(insert, "screen_name", NpgsqlDbType.Text, screenName);
            Add(insert, "now", NpgsqlDbType.TimestampTz, time.GetUtcNow());
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var select = await CommandAsync(
            "SELECT id FROM poker.poker_accounts WHERE user_id = @user_id AND room = @room AND screen_name = @screen_name",
            cancellationToken);
        Add(select, "user_id", NpgsqlDbType.Uuid, userId);
        Add(select, "room", NpgsqlDbType.Integer, (int)room);
        Add(select, "screen_name", NpgsqlDbType.Text, screenName);
        return (Guid)(await select.ExecuteScalarAsync(cancellationToken)
            ?? throw new InvalidOperationException("Poker account not found right after its creation."));
    }

    public async Task<Guid> EnsureTournamentAsync(Guid pokerAccountId, string externalTournamentId, ParsedHand hand, CancellationToken cancellationToken)
    {
        // DO UPDATE (not DO NOTHING) so that RETURNING always yields the id, and to complete facts a
        // summary imported first could not provide. Values already known are never overwritten.
        const string Sql = """
            INSERT INTO poker.tournaments
                (id, poker_account_id, external_tournament_id, name, currency, buy_in_excluding_fee, fee, first_hand_at, created_at)
            VALUES (@id, @poker_account_id, @external_id, @name, @currency, @buy_in, @fee, @first_hand_at, @now)
            ON CONFLICT (poker_account_id, external_tournament_id) DO UPDATE
                SET currency = COALESCE(tournaments.currency, EXCLUDED.currency),
                    buy_in_excluding_fee = COALESCE(tournaments.buy_in_excluding_fee, EXCLUDED.buy_in_excluding_fee),
                    fee = COALESCE(tournaments.fee, EXCLUDED.fee),
                    first_hand_at = LEAST(tournaments.first_hand_at, EXCLUDED.first_hand_at)
            RETURNING id
            """;

        await using var command = await CommandAsync(Sql, cancellationToken);
        Add(command, "id", NpgsqlDbType.Uuid, Guid.CreateVersion7(time.GetUtcNow()));
        Add(command, "poker_account_id", NpgsqlDbType.Uuid, pokerAccountId);
        Add(command, "external_id", NpgsqlDbType.Text, externalTournamentId);
        Add(command, "name", NpgsqlDbType.Text, hand.TournamentName);
        Add(command, "currency", NpgsqlDbType.Text, hand.BuyIn?.Currency);
        Add(command, "buy_in", NpgsqlDbType.Numeric, hand.BuyIn?.AmountExcludingFee);
        Add(command, "fee", NpgsqlDbType.Numeric, hand.BuyIn?.Fee);
        Add(command, "first_hand_at", NpgsqlDbType.TimestampTz, hand.StartedAt.ToUniversalTime());
        Add(command, "now", NpgsqlDbType.TimestampTz, time.GetUtcNow());
        return (Guid)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private const string EnsureTournamentBatchSql = """
        INSERT INTO poker.tournaments
            (id, poker_account_id, external_tournament_id, name, currency, buy_in_excluding_fee, fee, first_hand_at, created_at)
        VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9)
        ON CONFLICT (poker_account_id, external_tournament_id) DO UPDATE
            SET currency = COALESCE(tournaments.currency, EXCLUDED.currency),
                buy_in_excluding_fee = COALESCE(tournaments.buy_in_excluding_fee, EXCLUDED.buy_in_excluding_fee),
                fee = COALESCE(tournaments.fee, EXCLUDED.fee),
                first_hand_at = LEAST(tournaments.first_hand_at, EXCLUDED.first_hand_at)
        RETURNING id
        """;

    public async Task<IReadOnlyDictionary<(Guid AccountId, string ExternalId), Guid>> EnsureTournamentsAsync(
        IReadOnlyList<TournamentToEnsure> tournaments, CancellationToken cancellationToken)
    {
        if (tournaments.Count == 0)
            return new Dictionary<(Guid, string), Guid>();

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            await db.Database.OpenConnectionAsync(cancellationToken);

        var now = time.GetUtcNow();
        var result = new Dictionary<(Guid, string), Guid>(tournaments.Count);

        const int ChunkSize = BatchChunkSize;
        for (var offset = 0; offset < tournaments.Count; offset += ChunkSize)
        {
            var end = Math.Min(offset + ChunkSize, tournaments.Count);
            using var batch = new NpgsqlBatch(connection, transaction);

            for (var i = offset; i < end; i++)
            {
                var t = tournaments[i];
                var cmd = new NpgsqlBatchCommand(EnsureTournamentBatchSql);
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = Guid.CreateVersion7(now) });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = t.PokerAccountId });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = t.ExternalTournamentId });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)t.Hand.TournamentName ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)t.Hand.BuyIn?.Currency ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)t.Hand.BuyIn?.AmountExcludingFee ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)t.Hand.BuyIn?.Fee ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = t.Hand.StartedAt.ToUniversalTime() });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = now });
                batch.BatchCommands.Add(cmd);
            }

            await using var reader = await batch.ExecuteReaderAsync(cancellationToken);
            var idx = offset;
            do
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    var t = tournaments[idx];
                    result[(t.PokerAccountId, t.ExternalTournamentId)] = reader.GetGuid(0);
                }

                idx++;
            } while (await reader.NextResultAsync(cancellationToken));
        }

        return result;
    }

    public async Task UpsertTournamentSummaryAsync(Guid pokerAccountId, ParsedTournamentSummary summary, CancellationToken cancellationToken)
    {
        // The summary is the authoritative record of the tournament: its values replace earlier ones.
        // The tournament row lock taken here also serializes concurrent imports of the same summary.
        const string TournamentSql = """
            INSERT INTO poker.tournaments
                (id, poker_account_id, external_tournament_id, name, currency, fee, prize_pool_buy_in, bounty_buy_in,
                 rebuy_cost, addon_cost, registered_players, mode, sub_format, tournament_type, speed, flight_id, prize_pool,
                 started_at, summary_imported_at, created_at)
            VALUES (@id, @poker_account_id, @external_id, @name, @currency, @fee, @prize_pool_buy_in, @bounty_buy_in,
                 @rebuy_cost, @addon_cost, @registered_players, @mode, @sub_format, @tournament_type, @speed, @flight_id,
                 @prize_pool, @started_at, @now, @now)
            ON CONFLICT (poker_account_id, external_tournament_id) DO UPDATE
                SET name = EXCLUDED.name, currency = EXCLUDED.currency, fee = EXCLUDED.fee,
                    prize_pool_buy_in = EXCLUDED.prize_pool_buy_in, bounty_buy_in = EXCLUDED.bounty_buy_in,
                    rebuy_cost = EXCLUDED.rebuy_cost, addon_cost = EXCLUDED.addon_cost,
                    registered_players = EXCLUDED.registered_players, mode = EXCLUDED.mode,
                    sub_format = EXCLUDED.sub_format,
                    tournament_type = EXCLUDED.tournament_type, speed = EXCLUDED.speed, flight_id = EXCLUDED.flight_id,
                    prize_pool = EXCLUDED.prize_pool, started_at = EXCLUDED.started_at,
                    summary_imported_at = EXCLUDED.summary_imported_at
            RETURNING id
            """;

        // A summary file grows with each re-entry: the newest file lists every entry, so entries are
        // replaced as a whole rather than merged.
        const string EntrySql = """
            INSERT INTO poker.tournament_entries
                (id, tournament_id, entry_number, late_registration, played_duration, finish_position, prize_winnings,
                 bounty_winnings, rebuys, addons)
            VALUES (@id, @tournament_id, @entry_number, @late_registration, @played_duration, @finish_position,
                 @prize_winnings, @bounty_winnings, @rebuys, @addons)
            """;

        Guid tournamentId;
        await using (var command = await CommandAsync(TournamentSql, cancellationToken))
        {
            Add(command, "id", NpgsqlDbType.Uuid, Guid.CreateVersion7(time.GetUtcNow()));
            Add(command, "poker_account_id", NpgsqlDbType.Uuid, pokerAccountId);
            Add(command, "external_id", NpgsqlDbType.Text, summary.ExternalTournamentId);
            Add(command, "name", NpgsqlDbType.Text, summary.TournamentName);
            Add(command, "currency", NpgsqlDbType.Text, summary.Currency);
            Add(command, "fee", NpgsqlDbType.Numeric, summary.Fee);
            Add(command, "prize_pool_buy_in", NpgsqlDbType.Numeric, summary.PrizePoolBuyIn);
            Add(command, "bounty_buy_in", NpgsqlDbType.Numeric, summary.BountyBuyIn);
            Add(command, "rebuy_cost", NpgsqlDbType.Numeric, summary.RebuyCost);
            Add(command, "addon_cost", NpgsqlDbType.Numeric, summary.AddonCost);
            Add(command, "registered_players", NpgsqlDbType.Integer, summary.RegisteredPlayers);
            Add(command, "mode", NpgsqlDbType.Text, summary.Mode);
            var subFormatValue = summary.Mode switch
            {
                "spin" => (int?)TournamentSubFormat.Spin,
                "sng" => (int?)TournamentSubFormat.Sng,
                "mtt" => (int?)TournamentSubFormat.RebuyMtt,
                not null => (int?)TournamentSubFormat.Mtt,
                _ => null,
            };
            Add(command, "sub_format", NpgsqlDbType.Integer, subFormatValue);
            Add(command, "tournament_type", NpgsqlDbType.Text, summary.Type);
            Add(command, "speed", NpgsqlDbType.Text, summary.Speed);
            Add(command, "flight_id", NpgsqlDbType.Text, summary.FlightId);
            Add(command, "prize_pool", NpgsqlDbType.Numeric, summary.PrizePool);
            Add(command, "started_at", NpgsqlDbType.TimestampTz, summary.StartedAt.ToUniversalTime());
            Add(command, "now", NpgsqlDbType.TimestampTz, time.GetUtcNow());
            tournamentId = (Guid)(await command.ExecuteScalarAsync(cancellationToken))!;
        }

        await using (var delete = await CommandAsync("DELETE FROM poker.tournament_entries WHERE tournament_id = @tournament_id", cancellationToken))
        {
            Add(delete, "tournament_id", NpgsqlDbType.Uuid, tournamentId);
            await delete.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var entry in summary.Entries)
        {
            await using var insert = await CommandAsync(EntrySql, cancellationToken);
            Add(insert, "id", NpgsqlDbType.Uuid, Guid.CreateVersion7(time.GetUtcNow()));
            Add(insert, "tournament_id", NpgsqlDbType.Uuid, tournamentId);
            Add(insert, "entry_number", NpgsqlDbType.Integer, entry.EntryNumber);
            Add(insert, "late_registration", NpgsqlDbType.Boolean, entry.LateRegistration);
            Add(insert, "played_duration", NpgsqlDbType.Interval, entry.PlayedDuration);
            Add(insert, "finish_position", NpgsqlDbType.Integer, entry.FinishPosition);
            Add(insert, "prize_winnings", NpgsqlDbType.Numeric, entry.PrizeWinnings);
            Add(insert, "bounty_winnings", NpgsqlDbType.Numeric, entry.BountyWinnings);
            Add(insert, "rebuys", NpgsqlDbType.Integer, entry.Rebuys);
            Add(insert, "addons", NpgsqlDbType.Integer, entry.Addons);
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private const string UpsertTournamentSummaryBatchSql = """
        INSERT INTO poker.tournaments
            (id, poker_account_id, external_tournament_id, name, currency, fee, prize_pool_buy_in, bounty_buy_in,
             rebuy_cost, addon_cost, registered_players, mode, sub_format, tournament_type, speed, flight_id, prize_pool,
             started_at, summary_imported_at, created_at)
        VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14, $15, $16, $17, $18, $19, $20)
        ON CONFLICT (poker_account_id, external_tournament_id) DO UPDATE
            SET name = EXCLUDED.name, currency = EXCLUDED.currency, fee = EXCLUDED.fee,
                prize_pool_buy_in = EXCLUDED.prize_pool_buy_in, bounty_buy_in = EXCLUDED.bounty_buy_in,
                rebuy_cost = EXCLUDED.rebuy_cost, addon_cost = EXCLUDED.addon_cost,
                registered_players = EXCLUDED.registered_players, mode = EXCLUDED.mode,
                sub_format = EXCLUDED.sub_format,
                tournament_type = EXCLUDED.tournament_type, speed = EXCLUDED.speed, flight_id = EXCLUDED.flight_id,
                prize_pool = EXCLUDED.prize_pool, started_at = EXCLUDED.started_at,
                summary_imported_at = EXCLUDED.summary_imported_at
        RETURNING id
        """;

    private const string DeleteEntriesBatchSql = "DELETE FROM poker.tournament_entries WHERE tournament_id = $1";

    private const string InsertEntryBatchSql = """
        INSERT INTO poker.tournament_entries
            (id, tournament_id, entry_number, late_registration, played_duration, finish_position, prize_winnings,
             bounty_winnings, rebuys, addons)
        VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10)
        """;

    public async Task UpsertTournamentSummariesAsync(IReadOnlyList<SummaryToUpsert> summaries, CancellationToken cancellationToken)
    {
        if (summaries.Count == 0) return;

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            await db.Database.OpenConnectionAsync(cancellationToken);

        var now = time.GetUtcNow();

        // Step 1: batch-upsert all tournament rows, collecting (index → id).
        var tournamentIds = new Guid[summaries.Count];

        const int ChunkSize = BatchChunkSize;
        for (var offset = 0; offset < summaries.Count; offset += ChunkSize)
        {
            var end = Math.Min(offset + ChunkSize, summaries.Count);
            using var batch = new NpgsqlBatch(connection, transaction);

            for (var i = offset; i < end; i++)
            {
                var s = summaries[i];
                var summary = s.Summary;
                var cmd = new NpgsqlBatchCommand(UpsertTournamentSummaryBatchSql);
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = Guid.CreateVersion7(now) });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = s.PokerAccountId });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = summary.ExternalTournamentId });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)summary.TournamentName ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)summary.Currency ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)summary.Fee ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)summary.PrizePoolBuyIn ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)summary.BountyBuyIn ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)summary.RebuyCost ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)summary.AddonCost ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)summary.RegisteredPlayers ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)summary.Mode ?? DBNull.Value });
                var subFormatValue = summary.Mode switch
                {
                    "spin" => (object)(int)TournamentSubFormat.Spin,
                    "sng" => (object)(int)TournamentSubFormat.Sng,
                    "mtt" => (object)(int)TournamentSubFormat.RebuyMtt,
                    not null => (object)(int)TournamentSubFormat.Mtt,
                    _ => DBNull.Value,
                };
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = subFormatValue });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)summary.Type ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)summary.Speed ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)summary.FlightId ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)summary.PrizePool ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = summary.StartedAt.ToUniversalTime() });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = now }); // summary_imported_at
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = now }); // created_at
                batch.BatchCommands.Add(cmd);
            }

            await using var reader = await batch.ExecuteReaderAsync(cancellationToken);
            var idx = offset;
            do
            {
                while (await reader.ReadAsync(cancellationToken))
                    tournamentIds[idx] = reader.GetGuid(0);
                idx++;
            } while (await reader.NextResultAsync(cancellationToken));
        }

        // Step 2: batch-delete old entries for all tournaments.
        for (var offset = 0; offset < summaries.Count; offset += ChunkSize)
        {
            var end = Math.Min(offset + ChunkSize, summaries.Count);
            using var batch = new NpgsqlBatch(connection, transaction);
            for (var i = offset; i < end; i++)
            {
                var cmd = new NpgsqlBatchCommand(DeleteEntriesBatchSql);
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = tournamentIds[i] });
                batch.BatchCommands.Add(cmd);
            }

            await batch.ExecuteNonQueryAsync(cancellationToken);
        }

        // Step 3: batch-insert all entries.
        var allEntries = new List<(Guid TournamentId, ParsedTournamentEntry Entry)>();
        for (var i = 0; i < summaries.Count; i++)
        {
            foreach (var entry in summaries[i].Summary.Entries)
                allEntries.Add((tournamentIds[i], entry));
        }

        for (var offset = 0; offset < allEntries.Count; offset += ChunkSize)
        {
            var end = Math.Min(offset + ChunkSize, allEntries.Count);
            using var batch = new NpgsqlBatch(connection, transaction);
            for (var i = offset; i < end; i++)
            {
                var (tournamentId, entry) = allEntries[i];
                var cmd = new NpgsqlBatchCommand(InsertEntryBatchSql);
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = Guid.CreateVersion7(now) });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = tournamentId });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)entry.EntryNumber ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Boolean, Value = (object?)entry.LateRegistration ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Interval, Value = (object?)entry.PlayedDuration ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)entry.FinishPosition ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)entry.PrizeWinnings ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Numeric, Value = (object?)entry.BountyWinnings ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)entry.Rebuys ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)entry.Addons ?? DBNull.Value });
                batch.BatchCommands.Add(cmd);
            }

            await batch.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private const string InsertHandSql = """
        INSERT INTO poker.hands
            (id, poker_account_id, tournament_id, imported_file_id, game_type, external_hand_id, started_at, level, small_blind,
             big_blind, ante, table_name, max_seats, button_seat, hero_seat, hero_stack, hero_cards, total_pot, rake, stakes, details, created_at)
        VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14, $15, $16, $17, $18, $19, $20, $21, $22)
        ON CONFLICT (poker_account_id, external_hand_id) DO NOTHING
        RETURNING external_hand_id
        """;

    public async Task<IReadOnlySet<string>> BulkInsertHandsAsync(IReadOnlyList<HandToInsert> hands, CancellationToken cancellationToken)
    {
        if (hands.Count == 0) return new HashSet<string>();

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
        }

        var now = time.GetUtcNow();
        var inserted = new HashSet<string>(StringComparer.Ordinal);

        const int ChunkSize = BatchChunkSize;
        for (var offset = 0; offset < hands.Count; offset += ChunkSize)
        {
            var end = Math.Min(offset + ChunkSize, hands.Count);
            using var batch = new NpgsqlBatch(connection, transaction);
            for (var i = offset; i < end; i++)
            {
                var item = hands[i];
                var cmd = new NpgsqlBatchCommand(InsertHandSql);
                var heroSeat = item.Hand.HeroName is null ? null : item.Hand.Seats.FirstOrDefault(s => s.PlayerName == item.Hand.HeroName);
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = Guid.CreateVersion7(now) });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = item.PokerAccountId });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = (object?)item.TournamentId ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = item.ImportedFileId });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Smallint, Value = (short)item.Hand.GameType });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = item.Hand.ExternalHandId });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = item.Hand.StartedAt.ToUniversalTime() });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = item.Hand.Level });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Bigint, Value = item.Hand.SmallBlind });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Bigint, Value = item.Hand.BigBlind });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Bigint, Value = (object?)item.Hand.Ante ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = item.Hand.TableName });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = item.Hand.MaxSeats });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = item.Hand.ButtonSeat });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = (object?)heroSeat?.SeatNumber ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Bigint, Value = (object?)heroSeat?.Stack ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = item.Hand.HeroCards.Count == 0 ? DBNull.Value : (object)string.Concat(item.Hand.HeroCards) });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Bigint, Value = item.Hand.TotalPot });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Bigint, Value = (object?)item.Hand.Rake ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)item.Hand.Stakes ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Jsonb, Value = HandDetailsDocument.From(item.Hand).ToJson() });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = now });
                batch.BatchCommands.Add(cmd);
            }

            await using var reader = await batch.ExecuteReaderAsync(cancellationToken);
            do
            {
                while (await reader.ReadAsync(cancellationToken))
                    inserted.Add(reader.GetString(0));
            } while (await reader.NextResultAsync(cancellationToken));
        }

        return inserted;
    }

    private const string UpsertOpponentStatsSql = """
        INSERT INTO poker.opponent_stats
            (id, poker_account_id, opponent_name, hands, vpip, pfr,
             rfi_opportunity, rfi, steal_opportunity, steal,
             three_bet_opportunity, three_bet, fold_to_three_bet_opportunity, fold_to_three_bet,
             saw_flop, cbet_flop_opportunity, cbet_flop, fold_to_cbet_flop_opportunity, fold_to_cbet_flop,
             went_to_showdown, won_at_showdown, postflop_aggressive, postflop_decisions,
             squeeze_opportunity, squeeze,
             cbet_turn_opportunity, cbet_turn, fold_to_cbet_turn_opportunity, fold_to_cbet_turn,
             check_raise_flop_opportunity, check_raise_flop, donk_bet_flop_opportunity, donk_bet_flop,
             probe_bet_turn_opportunity, probe_bet_turn,
             predominant_max_seats,
             first_seen_at, last_seen_at, distinct_tournaments, updated_at)
        VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14,
                $15, $16, $17, $18, $19, $20, $21, $22, $23, $24, $25,
                $26, $27, $28, $29, $30, $31, $32, $33, $34, $35,
                $36,
                $37, $38, $39, $40)
        ON CONFLICT (poker_account_id, opponent_name) DO UPDATE SET
            hands = poker.opponent_stats.hands + excluded.hands,
            vpip = poker.opponent_stats.vpip + excluded.vpip,
            pfr = poker.opponent_stats.pfr + excluded.pfr,
            rfi_opportunity = poker.opponent_stats.rfi_opportunity + excluded.rfi_opportunity,
            rfi = poker.opponent_stats.rfi + excluded.rfi,
            steal_opportunity = poker.opponent_stats.steal_opportunity + excluded.steal_opportunity,
            steal = poker.opponent_stats.steal + excluded.steal,
            three_bet_opportunity = poker.opponent_stats.three_bet_opportunity + excluded.three_bet_opportunity,
            three_bet = poker.opponent_stats.three_bet + excluded.three_bet,
            fold_to_three_bet_opportunity = poker.opponent_stats.fold_to_three_bet_opportunity + excluded.fold_to_three_bet_opportunity,
            fold_to_three_bet = poker.opponent_stats.fold_to_three_bet + excluded.fold_to_three_bet,
            saw_flop = poker.opponent_stats.saw_flop + excluded.saw_flop,
            cbet_flop_opportunity = poker.opponent_stats.cbet_flop_opportunity + excluded.cbet_flop_opportunity,
            cbet_flop = poker.opponent_stats.cbet_flop + excluded.cbet_flop,
            fold_to_cbet_flop_opportunity = poker.opponent_stats.fold_to_cbet_flop_opportunity + excluded.fold_to_cbet_flop_opportunity,
            fold_to_cbet_flop = poker.opponent_stats.fold_to_cbet_flop + excluded.fold_to_cbet_flop,
            went_to_showdown = poker.opponent_stats.went_to_showdown + excluded.went_to_showdown,
            won_at_showdown = poker.opponent_stats.won_at_showdown + excluded.won_at_showdown,
            postflop_aggressive = poker.opponent_stats.postflop_aggressive + excluded.postflop_aggressive,
            postflop_decisions = poker.opponent_stats.postflop_decisions + excluded.postflop_decisions,
            squeeze_opportunity = poker.opponent_stats.squeeze_opportunity + excluded.squeeze_opportunity,
            squeeze = poker.opponent_stats.squeeze + excluded.squeeze,
            cbet_turn_opportunity = poker.opponent_stats.cbet_turn_opportunity + excluded.cbet_turn_opportunity,
            cbet_turn = poker.opponent_stats.cbet_turn + excluded.cbet_turn,
            fold_to_cbet_turn_opportunity = poker.opponent_stats.fold_to_cbet_turn_opportunity + excluded.fold_to_cbet_turn_opportunity,
            fold_to_cbet_turn = poker.opponent_stats.fold_to_cbet_turn + excluded.fold_to_cbet_turn,
            check_raise_flop_opportunity = poker.opponent_stats.check_raise_flop_opportunity + excluded.check_raise_flop_opportunity,
            check_raise_flop = poker.opponent_stats.check_raise_flop + excluded.check_raise_flop,
            donk_bet_flop_opportunity = poker.opponent_stats.donk_bet_flop_opportunity + excluded.donk_bet_flop_opportunity,
            donk_bet_flop = poker.opponent_stats.donk_bet_flop + excluded.donk_bet_flop,
            probe_bet_turn_opportunity = poker.opponent_stats.probe_bet_turn_opportunity + excluded.probe_bet_turn_opportunity,
            probe_bet_turn = poker.opponent_stats.probe_bet_turn + excluded.probe_bet_turn,
            predominant_max_seats = CASE
                WHEN excluded.hands >= poker.opponent_stats.hands THEN excluded.predominant_max_seats
                ELSE COALESCE(poker.opponent_stats.predominant_max_seats, excluded.predominant_max_seats)
            END,
            first_seen_at = LEAST(poker.opponent_stats.first_seen_at, excluded.first_seen_at),
            last_seen_at = GREATEST(poker.opponent_stats.last_seen_at, excluded.last_seen_at),
            distinct_tournaments = poker.opponent_stats.distinct_tournaments + excluded.distinct_tournaments,
            updated_at = excluded.updated_at
        """;

    public async Task UpsertOpponentStatsAsync(IReadOnlyList<OpponentStatsToUpsert> stats, CancellationToken cancellationToken)
    {
        if (stats.Count == 0) return;

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
        }

        var now = time.GetUtcNow();

        // Sort by the conflict key so concurrent workers acquire row locks in the same order, preventing deadlocks.
        var sorted = stats.OrderBy(s => s.PokerAccountId).ThenBy(s => s.OpponentName, StringComparer.Ordinal).ToList();

        const int ChunkSize = BatchChunkSize;
        for (var offset = 0; offset < sorted.Count; offset += ChunkSize)
        {
            var end = Math.Min(offset + ChunkSize, sorted.Count);
            using var batch = new NpgsqlBatch(connection, transaction);
            for (var j = offset; j < end; j++)
            {
                var s = sorted[j];
                var cmd = new NpgsqlBatchCommand(UpsertOpponentStatsSql);
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = Guid.CreateVersion7(now) });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = s.PokerAccountId });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = s.OpponentName });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.Hands });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.Vpip });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.Pfr });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.RfiOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.Rfi });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.StealOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.Steal });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.ThreeBetOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.ThreeBet });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.FoldToThreeBetOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.FoldToThreeBet });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.SawFlop });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.CbetFlopOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.CbetFlop });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.FoldToCbetFlopOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.FoldToCbetFlop });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.WentToShowdown });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.WonAtShowdown });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.PostflopAggressive });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.PostflopDecisions });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.SqueezeOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.Squeeze });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.CbetTurnOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.CbetTurn });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.FoldToCbetTurnOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.FoldToCbetTurn });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.CheckRaiseFlopOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.CheckRaiseFlop });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.DonkBetFlopOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.DonkBetFlop });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.ProbeBetTurnOpportunity });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.ProbeBetTurn });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.PredominantMaxSeats });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = s.HandStartedAt });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = s.HandStartedAt });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Integer, Value = s.TournamentExternalId is not null ? 1 : 0 });
                cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = now });
                batch.BatchCommands.Add(cmd);
            }

            await batch.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private async Task<NpgsqlCommand> CommandAsync(string sql, CancellationToken cancellationToken)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            // Closed by EF Core when the scope (and the DbContext) is disposed.
            await db.Database.OpenConnectionAsync(cancellationToken);
        }

        return new NpgsqlCommand(sql, connection, transaction);
    }

    private static void Add(NpgsqlCommand command, string name, NpgsqlDbType type, object? value) =>
        command.Parameters.Add(new NpgsqlParameter(name, type) { Value = value ?? DBNull.Value });

    internal static byte[] Compress(byte[] content)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(content);
        }

        return output.ToArray();
    }

    internal static byte[] Decompress(byte[] gzip)
    {
        using var input = new GZipStream(new MemoryStream(gzip), CompressionMode.Decompress);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }
}
