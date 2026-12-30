using Codes;
using System.Diagnostics;
using System.Runtime.CompilerServices;

public static unsafe class UCI
{
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void MainInputLoop()
    {
        string? input;
        while (true) {
            input = Console.ReadLine();
            if (string.IsNullOrEmpty(input)) continue;

            string[] tokens = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) continue;

            switch (tokens[0]) {
                case "stop": Stop(); break;
                case "ponderhit": PonderHit(); break;

                case "uci": Uci(); break;
                case "isready": IsReady(); break;
                case "setoption": SetOption(input); break;
                case "ucinewgame": UciNewGame(); break;
                case "position": Position(input); break;
                case "go": Go(input); break;
                case "debug": Debug(input); break;
                case "quit": return;
                    
                case "d": PrintBoard(); break;
                case "eval": PrintEval(); break;
                case "flip": Flip(); break;
                case "repetition": PrintRepetitionTable(); break;
                default: break;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void IsReady() => Console.Out.WriteLine("readyok");

    #region Custom Commands

    public static void PrintBoard()
    {
        static char GetPiece(int pos) => Board.Mailbox[pos] switch {
            Colors.White | Pieces.King => 'K',
            Colors.White | Pieces.Pawn => 'P',
            Colors.White | Pieces.Knight => 'N',
            Colors.White | Pieces.Bishop => 'B',
            Colors.White | Pieces.Rook => 'R',
            Colors.White | Pieces.Queen => 'Q',

            Colors.Black | Pieces.King => 'k',
            Colors.Black | Pieces.Pawn => 'p',
            Colors.Black | Pieces.Knight => 'n',
            Colors.Black | Pieces.Bishop => 'b',
            Colors.Black | Pieces.Rook => 'r',
            Colors.Black | Pieces.Queen => 'q',

            _ => ' '
        };

        Console.WriteLine("\n" +
            $" +---+---+---+---+---+---+---+---+\n" +
            $" | {GetPiece(56)} | {GetPiece(57)} | {GetPiece(58)} | {GetPiece(59)} | {GetPiece(60)} | {GetPiece(61)} | {GetPiece(62)} | {GetPiece(63)} | 8\n" +
            $" +---+---+---+---+---+---+---+---+\n" +
            $" | {GetPiece(48)} | {GetPiece(49)} | {GetPiece(50)} | {GetPiece(51)} | {GetPiece(52)} | {GetPiece(53)} | {GetPiece(54)} | {GetPiece(55)} | 7\n" +
            $" +---+---+---+---+---+---+---+---+\n" +
            $" | {GetPiece(40)} | {GetPiece(41)} | {GetPiece(42)} | {GetPiece(43)} | {GetPiece(44)} | {GetPiece(45)} | {GetPiece(46)} | {GetPiece(47)} | 6\n" +
            $" +---+---+---+---+---+---+---+---+\n" +
            $" | {GetPiece(32)} | {GetPiece(33)} | {GetPiece(34)} | {GetPiece(35)} | {GetPiece(36)} | {GetPiece(37)} | {GetPiece(38)} | {GetPiece(39)} | 5\n" +
            $" +---+---+---+---+---+---+---+---+\n" +
            $" | {GetPiece(24)} | {GetPiece(25)} | {GetPiece(26)} | {GetPiece(27)} | {GetPiece(28)} | {GetPiece(29)} | {GetPiece(30)} | {GetPiece(31)} | 4\n" +
            $" +---+---+---+---+---+---+---+---+\n" +
            $" | {GetPiece(16)} | {GetPiece(17)} | {GetPiece(18)} | {GetPiece(19)} | {GetPiece(20)} | {GetPiece(21)} | {GetPiece(22)} | {GetPiece(23)} | 3\n" +
            $" +---+---+---+---+---+---+---+---+\n" +
            $" | {GetPiece(08)} | {GetPiece(09)} | {GetPiece(10)} | {GetPiece(11)} | {GetPiece(12)} | {GetPiece(13)} | {GetPiece(14)} | {GetPiece(15)} | 2\n" +
            $" +---+---+---+---+---+---+---+---+\n" +
            $" | {GetPiece(00)} | {GetPiece(01)} | {GetPiece(02)} | {GetPiece(03)} | {GetPiece(04)} | {GetPiece(05)} | {GetPiece(06)} | {GetPiece(07)} | 1\n" +
            $" +---+---+---+---+---+---+---+---+\n" +
            $"   a   b   c   d   e   f   g   h  \n" +
            $"\n" +
            $"Fen: {Board.GetFEN()}\n" +
            $"Key: {Board.HashKey:X16}\n");
    }
    public static void PrintEval()
    {
        int eval = Evaluation.Evaluate(out Score white, out Score black);
        if (Board.ColorToMove == Colors.Black) eval = -eval; // always in white's perspective

        Score score = white - black;

        Console.WriteLine($"Phase: {Evaluation.Phase}/{Evaluation.TotalPhase}");
        Console.Out.WriteLine($"MG: {score.MG / 100.0:0.00} cp ({white.MG / 100.0:0.00} - {black.MG / 100.0:0.00})");
        Console.Out.WriteLine($"EG: {score.EG / 100.0:0.00} cp ({white.EG / 100.0:0.00} - {black.EG / 100.0:0.00})");
        Console.WriteLine($"Tapered (final) eval: {eval / 100.0:0.00} cp");
    }

    private static void Flip()
    {
        Board.ColorToMove ^= 0b11_000;
        Board.ColorToWait ^= 0b11_000;
        Board.SideToMove ^= 1;
        Board.SideToWait ^= 1;
        Board.HashKey ^= Board.SideToMoveKey;
    }
    private static void PrintRepetitionTable()
    {
        for (int i = 0; i < Board.Ply; i++) {
            Console.WriteLine($"{Board.RepetitionHistory[i]:X16}");
        }
    }

    private static void GoPerft(string input)
    {
        string[] parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        TranspositionTable.Clear();

        if (parts.Length < 2) return;
        if (!int.TryParse(parts[2], out int depth)) return;
        if (depth == 0) { Console.WriteLine("\nTotal Nodes: 1\n"); return; }
        Board.ResetStackCount();

        long totalNodes = 0;

        Stopwatch timer = new();
        timer.Restart();

        bool isInCheck = MoveGeneration.IsKingInCheck(Board.ColorToMove);
        MoveGeneration.GenerateMoves(depth);
        int moveCount = MoveGeneration.GetMoveCount(depth);
        Move* moves = MoveGeneration.GetMoves(depth);
            
        for (int i = 0; i < moveCount; i++) {
            Move move = moves[i];

            if (depth == 1) {
                Console.WriteLine($"{move}: 1");
                totalNodes += 1;
                continue;
            }

            Board.MakeMove(move);
            if (!isInCheck && MoveGeneration.IsKingInCheck(Board.ColorToWait)) {
                Board.UnmakeMove(move);
                continue;
            }

            long nodeCount = Perft(depth - 1);
            Board.UnmakeMove(move);
            
            Console.WriteLine($"{move}: {nodeCount}");
            totalNodes += nodeCount;
        }

        double time = timer.Elapsed.TotalMilliseconds;

        Console.WriteLine($"\nTotal Nodes: {totalNodes:0,0} ({totalNodes / (time * 1000):0.000} Mnps)\n");
    }
    private static long Perft(int depth)
    {
        if (depth == 0) return 1;

        bool isInCheck = MoveGeneration.IsKingInCheck(Board.ColorToMove);
        MoveGeneration.GenerateMoves(depth);
        int moveCount = MoveGeneration.GetMoveCount(depth);
        Move* moves = MoveGeneration.GetMoves(depth);

        long totalNodes = 0;
        for (int i = 0; i < moveCount; i++) {
            Move move = moves[i];

            Board.MakeMove(move);
            if (!isInCheck && MoveGeneration.IsKingInCheck(Board.ColorToWait)) {
                Board.UnmakeMove(move);
                continue;
            }

            totalNodes += Perft(depth - 1);
            Board.UnmakeMove(move);
        }

        return totalNodes;
    }

    #endregion

    #region Initialization Commands

    private static void ClearHash()
    {
        TranspositionTable.Clear();

        MoveOrdering.ClearCounterMoves();
        MoveOrdering.ClearKillerMoves();
        MoveOrdering.ClearHistoryTable();
        MoveOrdering.ClearCaptureHistoryTable();
        MoveOrdering.ClearContinuationHistoryTable();
    }

    public static void SetOptionDefault()
    {
        Options.DebugModeEnabled = false;

        Options.HashSize = 16;
        Options.Ponder = false;
        Options.MoveOverhead = 10;
        Options.MultiPV = 1;
    }
    public static void Uci()
    {
        Console.Out.WriteLine($"id name {Options.EngineName}");
        Console.Out.WriteLine($"id author {Options.EngineAuthor}");

        SetOptionDefault();
        Console.Out.WriteLine($"option name Hash type spin default {Options.HashSize} min 1 max 33554432");
        Console.Out.WriteLine($"option name Clear Hash type button");
        Console.Out.WriteLine($"option name Ponder type check default {Options.Ponder.ToString().ToLower()}");
        Console.Out.WriteLine($"option name Move Overhead type spin default {Options.MoveOverhead} min 0 max 5000");
        Console.Out.WriteLine($"option name MultiPV type spin default {Options.MultiPV} min 1 max 256");

        UciNewGame();
        Console.Out.WriteLine("uciok");
        Console.Out.Flush();
    }
    private static void SetOption(string input)
    {
        int nameIndex = input.IndexOf(" name ", StringComparison.OrdinalIgnoreCase);
        int valueIndex = input.IndexOf(" value ", StringComparison.OrdinalIgnoreCase);
        if (nameIndex == -1) return;

        string name = ((valueIndex == -1) ? input[(nameIndex + 6)..] : input[(nameIndex + 6)..valueIndex]).Trim().ToLowerInvariant();
        string value = valueIndex == -1 ? string.Empty : input[(valueIndex + 7)..].Trim().ToLowerInvariant();

        if (name == "hash" && int.TryParse(value, out int mb)) Options.HashSize = mb;
        else if (name == "clear hash") ClearHash();
        else if (name == "ponder") _ = bool.TryParse(value, out Options.Ponder);
        else if (name == "move overhead") _ = int.TryParse(value, out Options.MoveOverhead);
        else if (name == "multipv") _ = int.TryParse(value, out Options.MultiPV);
    }
    private static void Debug(string input)
    {
        string[] parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 1) return;

        Options.DebugModeEnabled = parts[1].Equals("on", StringComparison.OrdinalIgnoreCase);
        Console.WriteLine($"info string debug mode {(Options.DebugModeEnabled ? "enabled" : "disabled")}");
    }

    public static void WarmUpEngine()
    {
        const int searchDepth = 10;
        const int numIterations = 3;

        // Redirect data stream so nothing prints
        TextWriter originConsole = Console.Out;
        Console.SetOut(TextWriter.Null);

        SetOptionDefault();
        UciNewGame();

        Search.DepthLimit = searchDepth;
        Search.NodeLimit = long.MaxValue;

        Search.SoftTimeLimit = int.MaxValue;
        Search.HardTimeLimit = int.MaxValue;

        for (int i = 0; i < numIterations; i++) {
            StartSearch(false, true);
                
            SetOptionDefault();
            UciNewGame();
        }

        // Reset data stream
        Console.SetOut(originConsole);
    }

    #endregion

    #region Game Commands

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void UciNewGame()
    {
        Stop();

        ClearHash();
        Board.LoadStartPos();
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Position(string input)
    {
        Stop();

        // Load position
        string[] parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 2) return;
        string[] moveSplit = input.Split(" moves ");

        if (parts[1] == "startpos") Board.LoadStartPos();
        else if (parts[1] == "fen") Board.LoadFEN(moveSplit[0].Split(" fen ")[1]);
        else return;

        // Play moves
        if (moveSplit.Length < 2) return;
        string[] moves = moveSplit[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);

        foreach (string move in moves) {
            Move.StringToMoveData(move, out int origin, out int target, out int flag);
            Board.MakeMove(new(origin, target, flag));
        }
    }

    #region Time Control Parameters

    public static int MovesLeftBuffer = 1;
    public static int OpeningPlyMargin = 13;
    public static int EndgamePlyMargin = 45;
    public static int OpeningMoveCount = 27;
    public static int MiddleGameMoveCount = 20;
    public static int EndgameMoveCount = 20;
    public static int IncrementMultiplier = 121;
    public static int HardTimeMultiplier = 5;
    public static int MaxTimeDivisor = 2;

    #endregion

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CalculateTime(int movetime, int wtime, int btime, int winc, int binc, int movestogo, bool isPondering, bool isInfinite)
    {
        if (isInfinite) movetime = int.MaxValue; // always falls back into the next block
        if (movetime != 0) {
            Search.HardTimeLimit = movetime;
            Search.SoftTimeLimit = movetime;
            return;
        }

        int myTime = (Board.ColorToMove == Colors.White) ? wtime : btime;
        int myInc = (Board.ColorToMove == Colors.White) ? winc : binc;

        int movesLeft = MovesLeftBuffer + ((movestogo > 0)
            ? movestogo
            : ((Board.Ply < OpeningPlyMargin )
                ? OpeningMoveCount 
                : ((Board.Ply < EndgamePlyMargin)
                    ? MiddleGameMoveCount 
                    : EndgameMoveCount)));

        int softTime = (myTime / movesLeft) + (int) (myInc * IncrementMultiplier / 100.0);
        int hardTime = softTime * HardTimeMultiplier;

        int maxTime = myTime / MaxTimeDivisor;
        int safeCeiling = Math.Max(1, myTime - Options.MoveOverhead - 30);
        int emergencyHardCap = Math.Max(1, Math.Min(safeCeiling, myTime / 2));

        Search.SoftTimeLimit = Math.Clamp(Math.Min(softTime, maxTime) - Options.MoveOverhead, 1, emergencyHardCap);
        Search.HardTimeLimit = Math.Clamp(Math.Min(hardTime, maxTime) - Options.MoveOverhead, 1, emergencyHardCap);

        if (Options.DebugModeEnabled) {
            Console.WriteLine($"info string allocated time: {Search.SoftTimeLimit}-{Search.HardTimeLimit} ms");
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ParseMoves(string input)
    {
        MoveGeneration.GenerateMoves(0);
        int index = input.IndexOf("searchmoves", StringComparison.OrdinalIgnoreCase);
        if (index == -1) { 
            Search.HasSearchMoves = false;
            return; 
        }

        string[] moveStrings = input[(index + 12)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            
        HashSet<string> filterMoves = [];
        foreach (string m in moveStrings) {
            if (!Move.IsStringMove(m)) break;

            filterMoves.Add(m);
        }

        if (filterMoves.Count == 0) {
            Search.HasSearchMoves = false;
            return;
        }

        Search.HasSearchMoves = true;
        Move* moves = MoveGeneration.GetMoves(0);
        int moveCount = MoveGeneration.GetMoveCount(0);
        int filterCount = 0;

        for (int i = 0; i < moveCount; i++) {
            if (filterMoves.Contains(moves[i].ToString())) {
                moves[filterCount++] = moves[i];
            }
        }

        MoveGeneration.SetMoveCount(0, filterCount);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ParseGo(string input, out bool ponder, out bool infinite, out int depth, out long nodes)
    {
        int movetime = 0;
        int wtime = 0; int btime = 0;
        int winc = 0; int binc = 0;
        int movestogo = 0;

        depth = int.MaxValue;
        nodes = long.MaxValue;
        ponder = false;

        string[] parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int length = parts.Length - 1;

        bool hasTimeControl = false;
        infinite = false;
                
        for (int i = 1; i <= length; i++) {
            switch (parts[i]) {
                case "wtime":       if (i < length) _ = int.TryParse(parts[++i], out wtime); hasTimeControl = true; break;
                case "btime":       if (i < length) _ = int.TryParse(parts[++i], out btime); hasTimeControl = true; break;
                case "winc":        if (i < length) _ = int.TryParse(parts[++i], out winc);      break;
                case "binc":        if (i < length) _ = int.TryParse(parts[++i], out binc);      break;
                case "movestogo":   if (i < length) _ = int.TryParse(parts[++i], out movestogo); break;

                case "movetime":    if (i < length) _ = int.TryParse(parts[++i], out movetime); hasTimeControl = true; break;
                case "depth":       if (i < length) _ = int.TryParse(parts[++i], out depth);     break;
                case "nodes":       if (i < length) _ = long.TryParse(parts[++i], out nodes);    break;
                    
                case "ponder":      ponder = true; break;
                case "infinite":    infinite = true; break;

                case "searchmoves": i = length; break;
                default: break;
            }
        }

        if (!hasTimeControl) infinite = true;

        ParseMoves(input);

        CalculateTime(movetime, wtime, btime, winc, binc, movestogo, ponder, infinite);
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Go(string input)
    {
        Stop();

        if (input.Contains("perft")) { GoPerft(input); return; }

        ParseGo(input, out bool ponder, out bool infinite, out int depth, out long nodes);

        Search.DepthLimit = depth;
        Search.NodeLimit = nodes;

        Task.Run(() => {
            StartSearch(ponder, infinite);
        });
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StartSearch(bool isPondering, bool isInfinite)
    {
        Search.GoSearch(isPondering, isInfinite, out string bestMove, out string ponderMove);

        Console.Out.Write($"bestmove {bestMove}");
        if (ponderMove != "0000") {
            Console.Out.WriteLine($" ponder {ponderMove}");
        }
        else Console.Out.WriteLine();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Stop() => Search.Stop();
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PonderHit() => Search.PonderHit();

    #endregion
}
