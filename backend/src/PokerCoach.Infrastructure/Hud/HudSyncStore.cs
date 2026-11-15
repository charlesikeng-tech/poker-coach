using Microsoft.EntityFrameworkCore;
using Npgsql;
using PokerCoach.Application.Hud;
using PokerCoach.Infrastructure.Persistence;

namespace PokerCoach.Infrastructure.Hud;

internal sealed class HudSyncStore(PokerCoachDbContext db, TimeProvider time) : IHudSyncStore
{
    /// <summary>
    /// Snapshot replacement: INSERT new rows, UPDATE existing ones with the new cumulative totals.
    /// Not additive — the HUD sends absolute counters and the backend overwrites them.
    /// </summary>
    private const string UpsertSql = """
        INSERT INTO poker.hud_opponent_stats
            (id, user_id, opponent_name, room, hands, vpip, pfr,
             rfi_opportunity, rfi, steal_opportunity, steal,
             three_bet_opportunity, three_bet, fold_to_three_bet_opportunity, fold_to_three_bet,
             saw_flop, cbet_flop_opportunity, cbet_flop, fold_to_cbet_flop_opportunity, fold_to_cbet_flop,
             went_to_showdown, won_at_showdown, postflop_aggressive, postflop_decisions,
             squeeze_opportunity, squeeze,
             cbet_turn_opportunity, cbet_turn, fold_to_cbet_turn_opportunity, fold_to_cbet_turn,
             check_raise_flop_opportunity, check_raise_flop, donk_bet_flop_opportunity, donk_bet_flop,
             probe_bet_turn_opportunity, probe_bet_turn,
             predominant_max_seats, synced_at)
        VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14, $15,
                $16, $17, $18, $19, $20, $21, $22, $23, $24, $25, $26,
                $27, $28, $29, $30, $31, $32, $33, $34, $35, $36,
                $37, $38)
        ON CONFLICT (user_id, opponent_name, room) DO UPDATE SET
            hands = excluded.hands,
            vpip = excluded.vpip,
            pfr = excluded.pfr,
            rfi_opportunity = excluded.rfi_opportunity,
            rfi = excluded.rfi,
            steal_opportunity = excluded.steal_opportunity,
            steal = excluded.steal,
            three_bet_opportunity = excluded.three_bet_opportunity,
            three_bet = excluded.three_bet,
            fold_to_three_bet_opportunity = excluded.fold_to_three_bet_opportunity,
            fold_to_three_bet = excluded.fold_to_three_bet,
            saw_flop = excluded.saw_flop,
            cbet_flop_opportunity = excluded.cbet_flop_opportunity,
            cbet_flop = excluded.cbet_flop,
            fold_to_cbet_flop_opportunity = excluded.fold_to_cbet_flop_opportunity,
            fold_to_cbet_flop = excluded.fold_to_cbet_flop,
            went_to_showdown = excluded.went_to_showdown,
            won_at_showdown = excluded.won_at_showdown,
            postflop_aggressive = excluded.postflop_aggressive,
            postflop_decisions = excluded.postflop_decisions,
            squeeze_opportunity = excluded.squeeze_opportunity,
            squeeze = excluded.squeeze,
            cbet_turn_opportunity = excluded.cbet_turn_opportunity,
            cbet_turn = excluded.cbet_turn,
            fold_to_cbet_turn_opportunity = excluded.fold_to_cbet_turn_opportunity,
            fold_to_cbet_turn = excluded.fold_to_cbet_turn,
            check_raise_flop_opportunity = excluded.check_raise_flop_opportunity,
            check_raise_flop = excluded.check_raise_flop,
            donk_bet_flop_opportunity = excluded.donk_bet_flop_opportunity,
            donk_bet_flop = excluded.donk_bet_flop,
            probe_bet_turn_opportunity = excluded.probe_bet_turn_opportunity,
            probe_bet_turn = excluded.probe_bet_turn,
            predominant_max_seats = excluded.predominant_max_seats,
            synced_at = excluded.synced_at
        """;

    public async Task SyncAsync(Guid userId, IReadOnlyList<HudPlayerSnapshot> players, CancellationToken cancellationToken)
    {
        if (players.Count == 0) return;

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
        }

        var now = time.GetUtcNow();

        await using var batch = new NpgsqlBatch(connection);
        foreach (var p in players)
        {
            var cmd = new NpgsqlBatchCommand(UpsertSql);
            cmd.Parameters.AddWithValue(Guid.CreateVersion7(now));   // $1 id
            cmd.Parameters.AddWithValue(userId);                      // $2 user_id
            cmd.Parameters.AddWithValue(p.OpponentName);              // $3
            cmd.Parameters.AddWithValue(p.Room);                      // $4
            cmd.Parameters.AddWithValue(p.Hands);                     // $5
            cmd.Parameters.AddWithValue(p.Vpip);                      // $6
            cmd.Parameters.AddWithValue(p.Pfr);                       // $7
            cmd.Parameters.AddWithValue(p.RfiOpportunity);            // $8
            cmd.Parameters.AddWithValue(p.Rfi);                       // $9
            cmd.Parameters.AddWithValue(p.StealOpportunity);          // $10
            cmd.Parameters.AddWithValue(p.Steal);                     // $11
            cmd.Parameters.AddWithValue(p.ThreeBetOpportunity);       // $12
            cmd.Parameters.AddWithValue(p.ThreeBet);                  // $13
            cmd.Parameters.AddWithValue(p.FoldToThreeBetOpportunity); // $14
            cmd.Parameters.AddWithValue(p.FoldToThreeBet);            // $15
            cmd.Parameters.AddWithValue(p.SawFlop);                   // $16
            cmd.Parameters.AddWithValue(p.CbetFlopOpportunity);       // $17
            cmd.Parameters.AddWithValue(p.CbetFlop);                  // $18
            cmd.Parameters.AddWithValue(p.FoldToCbetFlopOpportunity); // $19
            cmd.Parameters.AddWithValue(p.FoldToCbetFlop);            // $20
            cmd.Parameters.AddWithValue(p.WentToShowdown);            // $21
            cmd.Parameters.AddWithValue(p.WonAtShowdown);             // $22
            cmd.Parameters.AddWithValue(p.PostflopAggressive);        // $23
            cmd.Parameters.AddWithValue(p.PostflopDecisions);         // $24
            cmd.Parameters.AddWithValue(p.SqueezeOpportunity);        // $25
            cmd.Parameters.AddWithValue(p.Squeeze);                   // $26
            cmd.Parameters.AddWithValue(p.CbetTurnOpportunity);       // $27
            cmd.Parameters.AddWithValue(p.CbetTurn);                  // $28
            cmd.Parameters.AddWithValue(p.FoldToCbetTurnOpportunity); // $29
            cmd.Parameters.AddWithValue(p.FoldToCbetTurn);            // $30
            cmd.Parameters.AddWithValue(p.CheckRaiseFlopOpportunity); // $31
            cmd.Parameters.AddWithValue(p.CheckRaiseFlop);            // $32
            cmd.Parameters.AddWithValue(p.DonkBetFlopOpportunity);    // $33
            cmd.Parameters.AddWithValue(p.DonkBetFlop);               // $34
            cmd.Parameters.AddWithValue(p.ProbeBetTurnOpportunity);   // $35
            cmd.Parameters.AddWithValue(p.ProbeBetTurn);              // $36
            cmd.Parameters.AddWithValue(p.PredominantMaxSeats);       // $37
            cmd.Parameters.AddWithValue(now);                         // $38 synced_at
            batch.BatchCommands.Add(cmd);
        }

        await batch.ExecuteNonQueryAsync(cancellationToken);
    }
}
