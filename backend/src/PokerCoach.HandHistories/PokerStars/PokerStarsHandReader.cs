using PokerCoach.Domain.Poker;

namespace PokerCoach.HandHistories.PokerStars;

internal readonly record struct SourceLine(int Number, string Text);

/// <summary>
/// Reads one PokerStars tournament hand block (header to last summary line). Single use: create one per hand.
/// Strict: a hand is accepted only when every line is understood and the chips balance.
/// </summary>
internal sealed class PokerStarsHandReader(IReadOnlyList<SourceLine> block)
{
    private const int MaxLineLength = 1_000;

    private enum Section
    {
        Table,
        Seats,
        ForcedBets,
        Game,
        Summary,
    }

    private readonly List<ParsedSeat> seats = [];
    private readonly List<ParsedAction> actions = [];
    private readonly List<Card> board = [];
    private readonly List<ParsedShownCards> shownCards = [];
    private readonly List<ParsedPotCollection> collections = [];
    private readonly List<ParsedElimination> eliminations = [];
    private readonly Dictionary<string, long> streetContributions = new(StringComparer.Ordinal);

    private List<string> playerNamesLongestFirst = [];
    private Section section = Section.Table;
    private Street street = Street.Preflop;
    private long currentBet;

    private string? handId;
    private string? heroName;
    private List<Card> heroCards = [];
    private List<Card>? summaryBoard;
    private long? summaryTotalPot;
    private ParseError? error;

    // Parsed from header.
    private string? externalHandId;
    private string? externalTournamentId;
    private string? tournamentName;
    private HandBuyIn? buyIn;
    private int level;
    private long? ante;
    private long smallBlind;
    private long bigBlind;
    private DateTimeOffset startedAt;

    // Parsed from table line.
    private string? tableName;
    private int maxSeats;
    private int buttonSeat;

    public (ParsedHand? Hand, ParseError? Error) Read()
    {
        if (block.Count == 0)
        {
            return (null, new ParseError(ParseErrorCodes.EmptyFile, 1, null));
        }

        if (!ReadHeader(block[0]))
        {
            return (null, error);
        }

        for (var i = 1; i < block.Count; i++)
        {
            if (!ReadLine(block[i]))
            {
                return (null, error);
            }
        }

        if (section != Section.Summary || summaryTotalPot is null)
        {
            Fail(ParseErrorCodes.IncompleteHand, block[^1]);
            return (null, error);
        }

        return ValidateAndBuild();
    }

    private bool ReadHeader(SourceLine line)
    {
        if (line.Text.Length > MaxLineLength)
        {
            return Fail(ParseErrorCodes.LineTooLong, line);
        }

        var match = PokerStarsPatterns.HandHeader().Match(line.Text);
        if (!match.Success)
        {
            return Fail(ParseErrorCodes.UnrecognizedFormat, line);
        }

        externalHandId = match.Groups["id"].Value;
        handId = externalHandId;
        externalTournamentId = match.Groups["tourneyId"].Value;

        var buyInMatch = PokerStarsPatterns.BuyIn().Match(match.Groups["buyIn"].Value);
        if (!buyInMatch.Success)
        {
            return Fail(ParseErrorCodes.UnsupportedBuyIn, line);
        }

        if (!PokerStarsValues.TryParseDecimal(buyInMatch.Groups["amount"].Value, out var amount)
            || !PokerStarsValues.TryParseDecimal(buyInMatch.Groups["fee"].Value, out var fee))
        {
            return Fail(ParseErrorCodes.InvalidNumber, line);
        }

        buyIn = new HandBuyIn(amount, fee, buyInMatch.Groups["currency"].Value);

        if (!PokerStarsValues.TryParseRomanNumeral(match.Groups["level"].Value, out level)
            || !PokerStarsValues.TryParseChips(match.Groups["sb"].Value, out smallBlind)
            || !PokerStarsValues.TryParseChips(match.Groups["bb"].Value, out bigBlind)
            || !PokerStarsValues.TryParseDateTime(match.Groups["date"].Value, match.Groups["tz"].Value, out startedAt))
        {
            return Fail(ParseErrorCodes.InvalidNumber, line);
        }

        // Derive tournament name from table name in the header (e.g. "4045247136 32" → will be read on table line).
        return true;
    }

    private bool ReadLine(SourceLine line)
    {
        var text = line.Text;
        if (text.Length == 0)
        {
            return true;
        }

        if (text.Length > MaxLineLength)
        {
            return Fail(ParseErrorCodes.LineTooLong, line);
        }

        return section switch
        {
            Section.Table => ReadTableLine(line),
            Section.Seats => ReadSeatOrTransition(line),
            Section.ForcedBets => ReadForcedBetOrHoleCards(line),
            Section.Game => ReadGameLine(line),
            Section.Summary => ReadSummaryLine(line),
            _ => Fail(ParseErrorCodes.UnrecognizedLine, line),
        };
    }

    // ── Table ──

    private bool ReadTableLine(SourceLine line)
    {
        var match = PokerStarsPatterns.TableLine().Match(line.Text);
        if (!match.Success)
        {
            return Fail(ParseErrorCodes.UnrecognizedLine, line);
        }

        if (!PokerStarsValues.TryParseInt(match.Groups["maxSeats"].Value, out maxSeats)
            || !PokerStarsValues.TryParseInt(match.Groups["button"].Value, out buttonSeat))
        {
            return Fail(ParseErrorCodes.InvalidNumber, line);
        }

        tableName = match.Groups["table"].Value;
        section = Section.Seats;
        return true;
    }

    // ── Seats ──

    private bool ReadSeatOrTransition(SourceLine line)
    {
        var seatMatch = PokerStarsPatterns.SeatLine().Match(line.Text);
        if (seatMatch.Success)
        {
            return ReadSeat(seatMatch, line);
        }

        // Transition out of seats: first non-seat line starts forced bets.
        if (seats.Count == 0)
        {
            return Fail(ParseErrorCodes.MissingSeats, line);
        }

        playerNamesLongestFirst = seats.Select(s => s.PlayerName).OrderByDescending(n => n.Length).ToList();
        section = Section.ForcedBets;
        return ReadForcedBetOrHoleCards(line);
    }

    private bool ReadSeat(System.Text.RegularExpressions.Match match, SourceLine line)
    {
        if (!PokerStarsValues.TryParseInt(match.Groups["seat"].Value, out var seatNumber)
            || !PokerStarsValues.TryParseChips(match.Groups["stack"].Value, out var stack))
        {
            return Fail(ParseErrorCodes.InvalidNumber, line);
        }

        var name = match.Groups["name"].Value;
        if (streetContributions.ContainsKey(name) || seats.Exists(s => s.SeatNumber == seatNumber))
        {
            return Fail(ParseErrorCodes.DuplicatePlayer, line);
        }

        seats.Add(new ParsedSeat(seatNumber, name, stack, Bounty: null));
        streetContributions[name] = 0;
        return true;
    }

    // ── Forced bets (antes + blinds + *** HOLE CARDS ***) ──

    private bool ReadForcedBetOrHoleCards(SourceLine line)
    {
        if (line.Text == "*** HOLE CARDS ***")
        {
            section = Section.Game;
            return true;
        }

        var (player, remainder) = SplitPlayerWithColon(line.Text);
        if (player is null)
        {
            // No colon: may be a noise line like "<name> will be allowed to play after the button".
            var (noColonPlayer, _) = SplitPlayerNoColon(line.Text);
            return noColonPlayer is not null || Fail(ParseErrorCodes.UnrecognizedLine, line);
        }

        var post = PokerStarsPatterns.Post().Match(remainder);
        if (!post.Success)
        {
            return Fail(ParseErrorCodes.UnrecognizedLine, line);
        }

        if (!PokerStarsValues.TryParseChips(post.Groups["amount"].Value, out var amount))
        {
            return Fail(ParseErrorCodes.InvalidNumber, line);
        }

        var type = post.Groups["kind"].Value switch
        {
            "ante" => ParsedActionType.PostAnte,
            "small blind" => ParsedActionType.PostSmallBlind,
            _ => ParsedActionType.PostBigBlind,
        };

        if (type == ParsedActionType.PostAnte)
        {
            ante ??= amount;
        }
        else
        {
            AddToStreet(player, amount);
        }

        AddAction(player, type, amount, raiseTo: null, isAllIn: false);
        return true;
    }

    // ── Game (actions, streets, showdown, collections, uncalled bets) ──

    private bool ReadGameLine(SourceLine line)
    {
        var text = line.Text;

        // Section markers.
        if (text == "*** SHOW DOWN ***")
        {
            return true; // Informational only, no state change needed.
        }

        if (text == "*** SUMMARY ***")
        {
            section = Section.Summary;
            return true;
        }

        // Street marker.
        var streetMatch = PokerStarsPatterns.StreetMarker().Match(text);
        if (streetMatch.Success)
        {
            return ReadStreet(streetMatch, line);
        }

        // Dealt to hero.
        if (text.StartsWith("Dealt to ", StringComparison.Ordinal))
        {
            return ReadDealtTo(line);
        }

        // Uncalled bet (no colon, special prefix).
        var uncalled = PokerStarsPatterns.UncalledBet().Match(text);
        if (uncalled.Success)
        {
            return ReadUncalledBet(uncalled, line);
        }

        // Lines starting with a known player name + colon.
        var (colonPlayer, colonRemainder) = SplitPlayerWithColon(text);
        if (colonPlayer is not null)
        {
            return ReadPlayerLine(colonPlayer, colonRemainder, line);
        }

        // Lines starting with a known player name (no colon): collections, eliminations, noise.
        var (player, remainder) = SplitPlayerNoColon(text);
        if (player is not null)
        {
            return ReadPlayerLineNoColon(player, remainder, line);
        }

        // Skip known noise lines that don't start with player names.
        return true;
    }

    private bool ReadStreet(System.Text.RegularExpressions.Match match, SourceLine line)
    {
        var (nextStreet, expectedNew, expectedBefore) = match.Groups["street"].Value switch
        {
            "FLOP" => (Street.Flop, 3, 0),
            "TURN" => (Street.Turn, 1, 3),
            _ => (Street.River, 1, 4),
        };

        if (!PokerStarsValues.TryParseCards(match.Groups["cards"].Value, out var cards))
        {
            return Fail(ParseErrorCodes.InvalidCard, line);
        }

        if (cards.Count != expectedNew || board.Count != expectedBefore)
        {
            return Fail(ParseErrorCodes.InvalidBoard, line);
        }

        board.AddRange(cards);
        street = nextStreet;
        currentBet = 0;
        foreach (var name in playerNamesLongestFirst)
        {
            streetContributions[name] = 0;
        }

        return true;
    }

    private bool ReadDealtTo(SourceLine line)
    {
        var rest = line.Text["Dealt to ".Length..];
        foreach (var name in playerNamesLongestFirst)
        {
            if (rest.Length > name.Length + 3
                && rest.StartsWith(name, StringComparison.Ordinal)
                && rest[name.Length] == ' '
                && rest[name.Length + 1] == '['
                && rest[^1] == ']')
            {
                if (heroName is not null)
                {
                    return Fail(ParseErrorCodes.InvalidHoleCards, line);
                }

                if (!PokerStarsValues.TryParseCards(rest[(name.Length + 2)..^1], out var cards) || cards.Count != 2)
                {
                    return Fail(ParseErrorCodes.InvalidCard, line);
                }

                heroName = name;
                heroCards = cards;
                return true;
            }
        }

        return Fail(ParseErrorCodes.UnknownPlayer, line);
    }

    private bool ReadUncalledBet(System.Text.RegularExpressions.Match match, SourceLine line)
    {
        if (!PokerStarsValues.TryParseChips(match.Groups["amount"].Value, out var amount))
        {
            return Fail(ParseErrorCodes.InvalidNumber, line);
        }

        var playerName = match.Groups["player"].Value;
        if (!streetContributions.ContainsKey(playerName))
        {
            return Fail(ParseErrorCodes.UnknownPlayer, line);
        }

        // Treat the uncalled return as a collection so TotalPot = invested = collected (same as Winamax convention).
        collections.Add(new ParsedPotCollection(playerName, amount, PotKind.Single, null));
        return true;
    }

    private bool ReadPlayerLine(string player, string remainder, SourceLine line)
    {
        // Voluntary actions.
        if (remainder == "folds")
        {
            AddAction(player, ParsedActionType.Fold, 0, raiseTo: null, isAllIn: false);
            return true;
        }

        if (remainder == "checks")
        {
            AddAction(player, ParsedActionType.Check, 0, raiseTo: null, isAllIn: false);
            return true;
        }

        var callOrBet = PokerStarsPatterns.CallOrBet().Match(remainder);
        if (callOrBet.Success)
        {
            if (!PokerStarsValues.TryParseChips(callOrBet.Groups["amount"].Value, out var amount))
            {
                return Fail(ParseErrorCodes.InvalidNumber, line);
            }

            var type = callOrBet.Groups["kind"].Value == "calls" ? ParsedActionType.Call : ParsedActionType.Bet;
            AddToStreet(player, amount);
            AddAction(player, type, amount, raiseTo: null, callOrBet.Groups["allIn"].Success);
            return true;
        }

        var raise = PokerStarsPatterns.Raise().Match(remainder);
        if (raise.Success)
        {
            if (!PokerStarsValues.TryParseChips(raise.Groups["by"].Value, out var raiseBy)
                || !PokerStarsValues.TryParseChips(raise.Groups["to"].Value, out var raiseTo))
            {
                return Fail(ParseErrorCodes.InvalidNumber, line);
            }

            var alreadyIn = streetContributions[player];
            if (raiseTo - currentBet != raiseBy || raiseTo <= alreadyIn)
            {
                return Fail(ParseErrorCodes.InconsistentRaise, line);
            }

            AddAction(player, ParsedActionType.Raise, raiseTo - alreadyIn, raiseTo, raise.Groups["allIn"].Success);
            streetContributions[player] = raiseTo;
            currentBet = raiseTo;
            return true;
        }

        // Shows: "shows [8d 8h] (a full house, Eights full of Sixes)"
        var shows = PokerStarsPatterns.Shows().Match(remainder);
        if (shows.Success)
        {
            if (!PokerStarsValues.TryParseCards(shows.Groups["cards"].Value, out var cards) || cards.Count != 2)
            {
                return Fail(ParseErrorCodes.InvalidCard, line);
            }

            shownCards.Add(new ParsedShownCards(player, cards, shows.Groups["description"].Value));
            return true;
        }

        // Noise lines with colon: "doesn't show hand", "mucks hand".
        return true;
    }

    private bool ReadPlayerLineNoColon(string player, string remainder, SourceLine line)
    {
        // Collections: "collected 2085 from side pot"
        var collected = PokerStarsPatterns.Collected().Match(remainder);
        if (collected.Success)
        {
            if (!PokerStarsValues.TryParseChips(collected.Groups["amount"].Value, out var amount))
            {
                return Fail(ParseErrorCodes.InvalidNumber, line);
            }

            var kind = PotKind.Single;
            int? sidePotNumber = null;
            if (collected.Groups["main"].Success)
            {
                kind = PotKind.Main;
            }
            else if (collected.Groups["side"].Success)
            {
                kind = PotKind.Side;
                sidePotNumber = 1;
            }

            collections.Add(new ParsedPotCollection(player, amount, kind, sidePotNumber));
            return true;
        }

        // Elimination: "finished the tournament in 491st place"
        var finished = PokerStarsPatterns.FinishedTournament().Match(remainder);
        if (finished.Success)
        {
            if (!PokerStarsValues.TryParseInt(finished.Groups["position"].Value, out var position))
            {
                return Fail(ParseErrorCodes.InvalidNumber, line);
            }

            eliminations.Add(new ParsedElimination(player, position));
            return true;
        }

        // All other no-colon player lines are noise: "is disconnected", "has returned", "is sitting out",
        // "has timed out", "wins the tournament", "wins an entry to", "will be allowed to play after the button".
        return true;
    }

    // ── Summary ──

    private bool ReadSummaryLine(SourceLine line)
    {
        var totalPot = PokerStarsPatterns.TotalPot().Match(line.Text);
        if (totalPot.Success)
        {
            if (summaryTotalPot is not null)
            {
                return Fail(ParseErrorCodes.UnrecognizedLine, line);
            }

            if (!PokerStarsValues.TryParseChips(totalPot.Groups["amount"].Value, out var amount))
            {
                return Fail(ParseErrorCodes.InvalidNumber, line);
            }

            summaryTotalPot = amount;
            return true;
        }

        var boardMatch = PokerStarsPatterns.SummaryBoard().Match(line.Text);
        if (boardMatch.Success)
        {
            if (summaryBoard is not null)
            {
                return Fail(ParseErrorCodes.UnrecognizedLine, line);
            }

            if (!PokerStarsValues.TryParseCards(boardMatch.Groups["cards"].Value, out var cards))
            {
                return Fail(ParseErrorCodes.InvalidCard, line);
            }

            summaryBoard = cards;
            return true;
        }

        return PokerStarsPatterns.SummarySeat().IsMatch(line.Text) || Fail(ParseErrorCodes.UnrecognizedLine, line);
    }

    // ── Validation and build ──

    private (ParsedHand? Hand, ParseError? Error) ValidateAndBuild()
    {
        var lastLine = block[^1];

        long invested = 0;
        foreach (var action in actions)
        {
            invested += action.Amount;
        }

        long collectedTotal = 0;
        foreach (var collection in collections)
        {
            collectedTotal += collection.Amount;
        }

        if (invested != collectedTotal)
        {
            Fail(ParseErrorCodes.PotMismatch, lastLine);
            return (null, error);
        }

        if (summaryBoard is not null && !summaryBoard.SequenceEqual(board))
        {
            Fail(ParseErrorCodes.BoardMismatch, lastLine);
            return (null, error);
        }

        // Derive tournament name from table name: "4045247136 32" → the table belongs to tournament 4045247136.
        tournamentName = tableName;

        var hand = new ParsedHand
        {
            Room = PokerRoom.PokerStars,
            GameType = GameType.Tournament,
            ExternalHandId = externalHandId!,
            TournamentName = tournamentName,
            ExternalTournamentId = externalTournamentId,
            BuyIn = buyIn,
            TableName = tableName!,
            MaxSeats = maxSeats,
            IsRealMoney = true,
            Level = level,
            Ante = ante,
            SmallBlind = smallBlind,
            BigBlind = bigBlind,
            StartedAt = startedAt,
            ButtonSeat = buttonSeat,
            Seats = seats,
            HeroName = heroName,
            HeroCards = heroCards,
            Actions = actions,
            Board = board,
            ShownCards = shownCards,
            Collections = collections,
            TotalPot = invested,
            Eliminations = eliminations,
            LineNumber = block[0].Number,
        };
        return (hand, null);
    }

    // ── Helpers ──

    private (string? Player, string Remainder) SplitPlayerWithColon(string text)
    {
        foreach (var name in playerNamesLongestFirst)
        {
            if (text.Length > name.Length + 2
                && text[name.Length] == ':'
                && text[name.Length + 1] == ' '
                && text.StartsWith(name, StringComparison.Ordinal))
            {
                return (name, text[(name.Length + 2)..]);
            }
        }

        return (null, string.Empty);
    }

    private (string? Player, string Remainder) SplitPlayerNoColon(string text)
    {
        foreach (var name in playerNamesLongestFirst)
        {
            if (text.Length > name.Length + 1
                && text[name.Length] == ' '
                && text.StartsWith(name, StringComparison.Ordinal))
            {
                return (name, text[(name.Length + 1)..]);
            }
        }

        return (null, string.Empty);
    }

    private void AddToStreet(string player, long amount)
    {
        var total = streetContributions[player] + amount;
        streetContributions[player] = total;
        currentBet = Math.Max(currentBet, total);
    }

    private void AddAction(string player, ParsedActionType type, long amount, long? raiseTo, bool isAllIn) =>
        actions.Add(new ParsedAction(actions.Count + 1, street, player, type, amount, raiseTo, isAllIn));

    private bool Fail(string code, SourceLine line)
    {
        error ??= new ParseError(code, line.Number, handId);
        return false;
    }
}
