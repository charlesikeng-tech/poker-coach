using System.Globalization;
using System.Text.RegularExpressions;
using PokerCoach.Domain.Poker;

namespace PokerCoach.HandHistories.Unibet;

internal sealed class UnibetHandReader(IReadOnlyList<string> lines, int startLine)
{
    internal const int MaxLineLength = 1_000;

    private enum Section
    {
        Header,
        SeatedPlayers,
        BlindsAndButton,
        HoleCards,
        Actions,
        Showdown,
        Summary,
    }

    private readonly List<ParsedSeat> seats = [];
    private readonly List<ParsedAction> actions = [];
    private readonly List<Card> board = [];
    private readonly List<ParsedShownCards> shownCards = [];
    private readonly List<ParsedPotCollection> collections = [];
    private readonly List<ParsedElimination> eliminations = [];
    private readonly Dictionary<string, long> streetContributions = new(StringComparer.Ordinal);

    private Section section = Section.Header;
    private Street street = Street.Preflop;
    private long currentBet;

    private string? handId;
    private string? tournamentId;
    private string? tableId;
    private int maxSeats;
    private long smallBlind;
    private long bigBlind;
    private decimal buyInAmount;
    private decimal fee;
    private decimal totalPrize;
    private DateTimeOffset startedAt;
    private long declaredPot;
    private long? ante;

    private string? heroName;
    private List<Card> heroCards = [];
    private int buttonSeat;
    private ParseError? error;

    public (ParsedHand? Hand, ParseError? Error) Read()
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var text = UnibetValues.NormalizePlayerName(lines[i]);
            if (text.Length > MaxLineLength)
            {
                Fail(ParseErrorCodes.LineTooLong, i);
                return (null, error);
            }

            if (!ReadLine(text, i))
            {
                return (null, error);
            }
        }

        if (section != Section.Summary || handId is null)
        {
            Fail(ParseErrorCodes.IncompleteHand, lines.Count - 1);
            return (null, error);
        }

        if (seats.Count == 0)
        {
            Fail(ParseErrorCodes.MissingSeats, lines.Count - 1);
            return (null, error);
        }

        // TotalPot = sum of all action amounts = sum of all collections.
        long invested = 0;
        foreach (var a in actions) invested += a.Amount;
        long collected = 0;
        foreach (var c in collections) collected += c.Amount;

        if (invested != collected)
        {
            Fail(ParseErrorCodes.PotMismatch, lines.Count - 1);
            return (null, error);
        }

        UpgradeSingleToMainWhenSidePotsExist();

        var hand = new ParsedHand
        {
            Room = PokerRoom.Unibet,
            GameType = GameType.Tournament,
            ExternalHandId = handId!,
            TournamentName = totalPrize > 0
                ? $"Spin €{buyInAmount + fee:0.##}"
                : buyInAmount > 0
                    ? $"Tournament €{buyInAmount + fee:0.##}"
                    : "Freeroll",
            ExternalTournamentId = tournamentId,
            BuyIn = new HandBuyIn(buyInAmount, fee, UnibetValues.Currency),
            TableName = tableId ?? string.Empty,
            MaxSeats = maxSeats,
            IsRealMoney = true,
            Level = 0,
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
            Rake = null,
            Stakes = null,
            TournamentPrizePool = totalPrize > 0 ? totalPrize : null,
            Eliminations = eliminations,
            BountyAwards = [],
            LineNumber = startLine + 1,
        };
        return (hand, null);
    }

    private bool ReadLine(string text, int index)
    {
        if (text.Length == 0) return true;

        // Section markers.
        if (text == UnibetValues.SeatedPlayersMarker) return Enter(Section.SeatedPlayers);
        if (text == UnibetValues.BlindsAndButtonMarker) return Enter(Section.BlindsAndButton);
        if (text == UnibetValues.HoleCardsMarker) return Enter(Section.HoleCards);
        if (text == UnibetValues.PreflopMarker) return Enter(Section.Actions);
        if (text == UnibetValues.ShowdownMarker) return Enter(Section.Showdown);
        if (text == UnibetValues.SummaryMarker) return Enter(Section.Summary);

        return section switch
        {
            Section.Header => ReadHeader(text, index),
            Section.SeatedPlayers => ReadSeat(text, index),
            Section.BlindsAndButton => ReadBlindsAndButton(text, index),
            Section.HoleCards => ReadHoleCards(text, index),
            Section.Actions => ReadAction(text, index),
            Section.Showdown => ReadShowdownOrBoard(text, index),
            Section.Summary => ReadSummary(text, index),
            _ => false,
        };
    }

    private bool ReadHeader(string text, int index)
    {
        var header = UnibetPatterns.HandHeader().Match(text);
        if (header.Success)
        {
            handId = header.Groups["handId"].Value;
            tournamentId = header.Groups["tournamentId"].Value;
            if (!decimal.TryParse(header.Groups["buyIn"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out buyInAmount))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            if (!decimal.TryParse(header.Groups["fee"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out fee))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            if (!UnibetValues.TryParseChips(header.Groups["sb"].Value, out smallBlind))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            if (!UnibetValues.TryParseChips(header.Groups["bb"].Value, out bigBlind))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            if (header.Groups["prize"].Success)
            {
                if (!decimal.TryParse(header.Groups["prize"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out totalPrize))
                    return Fail(ParseErrorCodes.InvalidNumber, index);
            }

            var dateStr = header.Groups["date"].Value + " " + header.Groups["time"].Value;
            if (!DateTimeOffset.TryParseExact(dateStr, "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out startedAt))
                return Fail(ParseErrorCodes.InvalidNumber, index);

            return true;
        }

        var table = UnibetPatterns.TableLine().Match(text);
        if (table.Success)
        {
            tableId = table.Groups["tableId"].Value;
            if (!int.TryParse(table.Groups["maxSeats"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out maxSeats))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            return true;
        }

        return Fail(ParseErrorCodes.UnrecognizedLine, index);
    }

    private bool ReadSeat(string text, int index)
    {
        var match = UnibetPatterns.SeatLine().Match(text);
        if (!match.Success) return Fail(ParseErrorCodes.UnrecognizedLine, index);

        if (!int.TryParse(match.Groups["seat"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seatNumber))
            return Fail(ParseErrorCodes.InvalidNumber, index);
        if (!UnibetValues.TryParseChips(match.Groups["stack"].Value, out var stack))
            return Fail(ParseErrorCodes.InvalidNumber, index);

        var name = match.Groups["name"].Value;
        seats.Add(new ParsedSeat(seatNumber, name, stack, null));
        streetContributions[name] = 0;
        return true;
    }

    private bool ReadBlindsAndButton(string text, int index)
    {
        var button = UnibetPatterns.ButtonLine().Match(text);
        if (button.Success)
        {
            var btnName = button.Groups["name"].Value;
            var btnSeat = seats.Find(s => s.PlayerName == btnName);
            if (btnSeat is null) return Fail(ParseErrorCodes.UnknownPlayer, index);
            buttonSeat = btnSeat.SeatNumber;
            return true;
        }

        var postAnte = UnibetPatterns.PostAnte().Match(text);
        if (postAnte.Success)
        {
            var name = postAnte.Groups["name"].Value;
            if (!UnibetValues.TryParseChips(postAnte.Groups["amount"].Value, out var amount))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            ante ??= amount;
            var anteAllIn = text.EndsWith("all-in", StringComparison.Ordinal);
            AddAction(name, ParsedActionType.PostAnte, amount, null, anteAllIn);
            return true;
        }

        var post = UnibetPatterns.PostBlind().Match(text);
        if (post.Success)
        {
            var name = post.Groups["name"].Value;
            if (!UnibetValues.TryParseChips(post.Groups["amount"].Value, out var amount))
                return Fail(ParseErrorCodes.InvalidNumber, index);

            var type = post.Groups["kind"].Value == "small blind"
                ? ParsedActionType.PostSmallBlind
                : ParsedActionType.PostBigBlind;
            var isAllIn = text.EndsWith("all-in", StringComparison.Ordinal);

            streetContributions[name] = (streetContributions.GetValueOrDefault(name)) + amount;
            currentBet = Math.Max(currentBet, streetContributions[name]);
            AddAction(name, type, amount, null, isAllIn);
            return true;
        }

        return Fail(ParseErrorCodes.UnrecognizedLine, index);
    }

    private bool ReadHoleCards(string text, int index)
    {
        var dealt = UnibetPatterns.DealtTo().Match(text);
        if (dealt.Success)
        {
            var name = dealt.Groups["name"].Value;
            if (!TryParseCards(dealt.Groups["cards"].Value, out var cards) || cards.Count != 2)
                return Fail(ParseErrorCodes.InvalidHoleCards, index);

            // After normalization, the hero's name is their bare Unibet ID (e.g. "Unibet_97afc7739ac4638e").
            if (name.StartsWith("Unibet_", StringComparison.Ordinal))
            {
                heroName = name;
                heroCards = cards;
            }

            return true;
        }

        // "Dealt in PlayerName" — opponent without visible cards.
        var dealtIn = UnibetPatterns.DealtIn().Match(text);
        if (dealtIn.Success) return true;

        return Fail(ParseErrorCodes.UnrecognizedLine, index);
    }

    private bool ReadAction(string text, int index)
    {
        // Street markers can appear during actions.
        var streetMatch = UnibetPatterns.StreetLine().Match(text);
        if (streetMatch.Success) return ReadStreet(streetMatch, index);

        // Noise lines.
        if (text.EndsWith(" is disconnected", StringComparison.Ordinal)
            || text.EndsWith(" is reconnected", StringComparison.Ordinal))
        {
            return true;
        }

        // Uncalled bet (can appear during actions before showdown).
        var uncalled = UnibetPatterns.UncalledBet().Match(text);
        if (uncalled.Success) return ReadUncalledBet(uncalled, index);

        var fold = UnibetPatterns.Fold().Match(text);
        if (fold.Success)
        {
            AddAction(fold.Groups["name"].Value, ParsedActionType.Fold, 0, null, false);
            return true;
        }

        var check = UnibetPatterns.Check().Match(text);
        if (check.Success)
        {
            AddAction(check.Groups["name"].Value, ParsedActionType.Check, 0, null, false);
            return true;
        }

        var call = UnibetPatterns.Call().Match(text);
        if (call.Success)
        {
            if (!UnibetValues.TryParseChips(call.Groups["amount"].Value, out var amount))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            var name = call.Groups["name"].Value;
            streetContributions[name] = streetContributions.GetValueOrDefault(name) + amount;
            AddAction(name, ParsedActionType.Call, amount, null, text.EndsWith("all-in", StringComparison.Ordinal));
            return true;
        }

        var bet = UnibetPatterns.Bet().Match(text);
        if (bet.Success)
        {
            if (!UnibetValues.TryParseChips(bet.Groups["amount"].Value, out var amount))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            var name = bet.Groups["name"].Value;
            streetContributions[name] = streetContributions.GetValueOrDefault(name) + amount;
            currentBet = Math.Max(currentBet, streetContributions[name]);
            AddAction(name, ParsedActionType.Bet, amount, null, text.EndsWith("all-in", StringComparison.Ordinal));
            return true;
        }

        var raise = UnibetPatterns.Raise().Match(text);
        if (raise.Success)
        {
            if (!UnibetValues.TryParseChips(raise.Groups["increment"].Value, out var increment))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            if (!UnibetValues.TryParseChips(raise.Groups["to"].Value, out var raiseTo))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            var name = raise.Groups["name"].Value;
            streetContributions[name] = streetContributions.GetValueOrDefault(name) + increment;
            currentBet = Math.Max(currentBet, streetContributions[name]);
            AddAction(name, ParsedActionType.Raise, increment, raiseTo, text.EndsWith("all-in", StringComparison.Ordinal));
            return true;
        }

        // Wins can appear in actions section when everyone folds (no showdown).
        return ReadWinsOrFinished(text, index);
    }

    private bool ReadShowdownOrBoard(string text, int index)
    {
        // In all-in situations, board cards appear after *** Showdown ***.
        var streetMatch = UnibetPatterns.StreetLine().Match(text);
        if (streetMatch.Success) return ReadStreet(streetMatch, index);

        // Shows lines.
        var shows = UnibetPatterns.Shows().Match(text);
        if (shows.Success)
        {
            var name = shows.Groups["name"].Value;
            if (!TryParseCards(shows.Groups["cards"].Value, out var cards) || cards.Count != 2)
                return Fail(ParseErrorCodes.InvalidHoleCards, index);
            shownCards.Add(new ParsedShownCards(name, cards, shows.Groups["description"].Value));
            return true;
        }

        // Wins and finished lines.
        return ReadWinsOrFinished(text, index);
    }

    private bool ReadSummary(string text, int index)
    {
        // "Total pot 170" — we read but don't use it directly (we derive from actions).
        if (text.StartsWith("Total pot ", StringComparison.Ordinal))
        {
            if (UnibetValues.TryParseChips(text["Total pot ".Length..], out var pot))
                declaredPot = pot;
            return true;
        }

        // "Seat N: Name: bet X and won Y, net result: Z" — validation info, not used for parsing.
        if (text.StartsWith("Seat ", StringComparison.Ordinal))
            return true;

        return Fail(ParseErrorCodes.UnrecognizedLine, index);
    }

    private bool ReadWinsOrFinished(string text, int index)
    {
        // Uncalled bet return.
        var uncalled = UnibetPatterns.UncalledBet().Match(text);
        if (uncalled.Success) return ReadUncalledBet(uncalled, index);

        // "Name wins side pot #N, amount"
        var sidePot = UnibetPatterns.WinsSidePot().Match(text);
        if (sidePot.Success)
        {
            if (!UnibetValues.TryParseChips(sidePot.Groups["amount"].Value, out var amount))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            if (!int.TryParse(sidePot.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            collections.Add(new ParsedPotCollection(sidePot.Groups["name"].Value, amount, PotKind.Side, number));
            return true;
        }

        // "Name wins main pot, amount"
        var mainPot = UnibetPatterns.WinsMainPot().Match(text);
        if (mainPot.Success)
        {
            if (!UnibetValues.TryParseChips(mainPot.Groups["amount"].Value, out var amount))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            collections.Add(new ParsedPotCollection(mainPot.Groups["name"].Value, amount, PotKind.Main, null));
            return true;
        }

        // "Name wins amount from main pot" (split pot)
        var mainSplit = UnibetPatterns.WinsMainSplit().Match(text);
        if (mainSplit.Success)
        {
            if (!UnibetValues.TryParseChips(mainSplit.Groups["amount"].Value, out var amount))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            collections.Add(new ParsedPotCollection(mainSplit.Groups["name"].Value, amount, PotKind.Main, null));
            return true;
        }

        // "Name wins amount" (single pot, no qualifiers)
        var single = UnibetPatterns.WinsSingle().Match(text);
        if (single.Success)
        {
            if (!UnibetValues.TryParseChips(single.Groups["amount"].Value, out var amount))
                return Fail(ParseErrorCodes.InvalidNumber, index);
            collections.Add(new ParsedPotCollection(single.Groups["name"].Value, amount, PotKind.Single, null));
            return true;
        }

        // "Name finished the tournament in Nth place, and won €X"
        var finished = UnibetPatterns.FinishedLine().Match(text);
        if (finished.Success)
        {
            if (int.TryParse(finished.Groups["position"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var position))
            {
                decimal? prize = null;
                if (finished.Groups["prize"].Success
                    && decimal.TryParse(finished.Groups["prize"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var p))
                {
                    prize = p;
                }

                eliminations.Add(new ParsedElimination(finished.Groups["name"].Value, position, prize));
            }

            return true;
        }

        // Noise lines (disconnected/reconnected can leak into showdown).
        if (text.EndsWith(" is disconnected", StringComparison.Ordinal)
            || text.EndsWith(" is reconnected", StringComparison.Ordinal))
        {
            return true;
        }

        return Fail(ParseErrorCodes.UnrecognizedLine, index);
    }

    private bool ReadUncalledBet(Match uncalled, int index)
    {
        if (!UnibetValues.TryParseChips(uncalled.Groups["amount"].Value, out var amount))
            return Fail(ParseErrorCodes.InvalidNumber, index);
        collections.Add(new ParsedPotCollection(uncalled.Groups["name"].Value, amount, PotKind.Single, null));
        return true;
    }

    private bool ReadStreet(Match match, int index)
    {
        var streetName = match.Groups["street"].Value;
        var cardsText = match.Groups["cards"].Value;

        if (!TryParseCards(cardsText, out var newCards))
            return Fail(ParseErrorCodes.InvalidCard, index);

        var (nextStreet, expectedNew) = streetName switch
        {
            "Flop" => (Street.Flop, 3),
            "Turn" => (Street.Turn, 1),
            _ => (Street.River, 1),
        };

        if (newCards.Count != expectedNew)
            return Fail(ParseErrorCodes.InvalidBoard, index);

        board.AddRange(newCards);
        street = nextStreet;
        currentBet = 0;
        foreach (var name in streetContributions.Keys)
            streetContributions[name] = 0;

        return true;
    }

    private void UpgradeSingleToMainWhenSidePotsExist()
    {
        if (!collections.Exists(c => c.Kind == PotKind.Side))
            return;

        for (var i = 0; i < collections.Count; i++)
        {
            if (collections[i].Kind == PotKind.Single)
                collections[i] = collections[i] with { Kind = PotKind.Main };
        }
    }

    private void AddAction(string player, ParsedActionType type, long amount, long? raiseTo, bool isAllIn) =>
        actions.Add(new ParsedAction(actions.Count + 1, street, player, type, amount, raiseTo, isAllIn));

    private static bool TryParseCards(string text, out List<Card> cards)
    {
        cards = [];
        foreach (var token in text.Split(' '))
        {
            if (!Card.TryParse(token, out var card))
                return false;
            cards.Add(card);
        }

        return cards.Count > 0;
    }

    private bool Enter(Section next)
    {
        section = next;
        return true;
    }

    private bool Fail(string code, int relativeIndex)
    {
        error ??= new ParseError(code, startLine + relativeIndex + 1, handId);
        return false;
    }

    // Implicit conversion so Fail(...) can be used in bool-returning methods.
    private bool Fail(string code, int relativeIndex, out bool _)
    {
        _ = false;
        Fail(code, relativeIndex);
        return false;
    }
}
