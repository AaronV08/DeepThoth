using Codes;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public static  unsafe class Search
{
    static Search()
    {
        InitTables();

        int curIndex = 0;
        for (int ply = 0; ply < MaxDepth; ply++) {
            pvStart[ply] = curIndex;
            curIndex += MaxDepth - ply;
        }

        pvTable = (Move*) NativeMemory.Alloc((nuint) curIndex, (nuint) sizeof(Move));
    }
        
    public static void InitTables()
    {
        for (int d = 1; d < 64; d++) {
            LmpThreshold[d] = LmpBase + d * d;

            for (int m = 1; m < 64; m++) {
                double baseReduction = (LmrBase / 100.0) + Math.Log(d) * Math.Log(m) / (LmrDivisor / 100.0);
                LmrReductions[d << 6 | m] = (int) Math.Floor(baseReduction);
            }
        }

        for (int d = 0; d < 4; d++) {
            futilityPruningMargins[d] = FutilityBase + FutilityMargin * d;
        }
    }

    #region Search Constants for SPSA

    public static int RfpImprovingMargin = 62;
    public static int RfpNormalMargin = 117;
    public static int RazoringMargin = 344;
    public static int HistoryPruningMargin = 1567;
    public static int SeeCaptureMargin = 97;
    public static int SeeQuietMargin = 20;
    public static int LmrBase = 27;
    public static int LmrDivisor = 155;
    public static int LmpBase = 10;
    public static int SingularMargin = 3;
    public static int FutilityBase = 34;
    public static int FutilityMargin = 79;
    public static int NmpBaseReduction = 3;
    public static int NmpDepthDivisor = 4;
    public static int AspirationWindow = 18;
    public static int DoubleExtensionMargin = 6;
    public static int QSearchSeeMargin = 38;
    public static int HistoryLmrDivisor = 3623;

    public static int InstableDepth = 5;
    public static int InstableScoreMargin = 30;
    public static int StableDepth = 6;
    public static int StabilityCountThreshold = 4;
    public static int StableScoreMargin = 15;
    public static int InstableMultiplier = 140;
    public static int StableResultMultiplier = 70;
    public static int StableScoreMultiplier = 50;

    #endregion

    #region Data

    private struct MultiPvLine
    {
        public int Score;
        public int SelDepth;
        public long Nodes;
        public long Time;
        public string BestMove;
        public string PonderMove;
        public string Pv;
    }

    public const int MaxDepth = 128;
    public const int MaxExtensions = 8;

    public static readonly int* LmrReductions = (int*) NativeMemory.AllocZeroed(64 * 64, sizeof(int));
    public static readonly int* LmpThreshold = (int*) NativeMemory.AllocZeroed(64, sizeof(int));

    private static readonly int* futilityPruningMargins = (int*) NativeMemory.AllocZeroed(4, sizeof(int));

    private static readonly int* staticEval = (int*) NativeMemory.AllocZeroed(MaxDepth, sizeof(int));

    private static readonly Move* pvTable;
    private static readonly int* pvLength = (int*) NativeMemory.AllocZeroed(MaxDepth, sizeof(int));
    private static readonly int* pvStart = (int*) NativeMemory.AllocZeroed(MaxDepth, sizeof(int));

    private static readonly Move* multiPvExcluded = (Move*) NativeMemory.AllocZeroed(256, (nuint) sizeof(Move));
    private static int multiPvExcludedCount;

    public static int HardTimeLimit;
    public static int SoftTimeLimit;
    public static int DepthLimit;
    public static long NodeLimit;

    private static volatile bool ponderSearch;
    private static volatile bool stopSearch;
    private static volatile bool isSearching;
    public static bool HasSearchMoves;

    private static readonly Stopwatch infoTimer = new();
    private static readonly Stopwatch timer = new();
    private static volatile int nodeInterval;

    private static long nodes;
    private static int searchDepth;
    private static int selDepth;

    #endregion

    #region Search

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Stop()
    {
        stopSearch = true;
        nodeInterval = 0;

        while (isSearching) {
            Thread.Sleep(1);
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void PonderHit()
    {
        if (searchDepth > 5 && timer.ElapsedMilliseconds > SoftTimeLimit) {
            SoftTimeLimit = Math.Max(5, SoftTimeLimit / 2);
        }

        timer.Restart();
        ponderSearch = false;
    }

    #region PVS Helper functions

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ShouldStop()
    {
        nodes++;

        if (stopSearch && searchDepth > 1) return true;
        if ((nodes & nodeInterval) != 0) return false;
        if (ponderSearch) return false;

        long time = timer.ElapsedMilliseconds;
        if (time >= HardTimeLimit || nodes >= NodeLimit) {
            stopSearch = true;
            nodeInterval = 0;
            return searchDepth > 1;
        }

        nodeInterval = (HardTimeLimit - time < 50) ? 0xFF : 0xFFF;
        return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsTerminationNode(int ply, out int value)
    {
        if (Board.IsDrawByFiftyMoveRule() || Board.IsDrawByInsufficientMaterial() || Board.IsDrawByReptition(ply)) {
            if (MoveGeneration.IsKingInCheck(Board.ColorToMove)) {
                MoveGeneration.GenerateMoves(ply); // generate only legal moves
                if (MoveGeneration.GetMoveCount(ply) == 0) {
                    value = -Scores.mate + ply;
                    return true;
                }
            }

            value = Scores.draw;
            return true;
        }

        value = 0;
        return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ReadTT(TranspositionTable.Cluster* ttPtr, bool isPvNode, bool hasExcludedMove, int depth, int ply, ref int alfa, ref int beta, out Move hashMove, out int ttScore, out int ttDepth, out int ttBound)
    {
        if (TranspositionTable.Probe(ttPtr, Board.HashKey, out hashMove, out int entryScore, out ttDepth, out ttBound)) {
            ttScore = TranspositionTable.DecompressScore(entryScore, ply);
                
            if (!hasExcludedMove && ply != 0 && !isPvNode && !HasSearchMoves && ttDepth >= depth) {
                if (ttBound == NodeBounds.Exact) {
                    return true;
                }

                if (ttBound == NodeBounds.Upper) {
                    if (ttScore <= alfa) return true;
                    if (ttScore < beta) beta = ttScore;
                }
                else if (ttBound == NodeBounds.Lower) {
                    if (ttScore >= beta) return true;
                    if (ttScore > alfa) alfa = ttScore;
                }

                if (alfa >= beta) {
                    return true;
                }
            }
        }

        ttScore = 0;
        ttDepth = 0;
        ttBound = NodeBounds.None;
        return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool MateDistancePruning(int ply, int alfa, int beta, out int value)
    {
        int matedValue = ply - Scores.mate;
        if (alfa < matedValue && matedValue >= beta) {
            value = matedValue;
            return true;
        }

        int mateValue = Scores.mate - ply;
        if (beta > mateValue && mateValue <= alfa) {
            value = mateValue;
            return true;
        }

        value = 0;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateNode(int ply, bool inCheck, out int eval, out bool improving)
    {
        eval = Evaluation.Evaluate();
        staticEval[ply] = inCheck ? Scores.negInf : eval;

        improving = !inCheck
            && ply >= 2
            && staticEval[ply - 2] != Scores.negInf
            && eval > staticEval[ply - 2];
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool GenerateMoves(int ply, bool inCheck, out int moveCount, out Move* moves, out int score)
    {
        if (ply > 0) MoveGeneration.GenerateMoves(ply);
        moveCount = MoveGeneration.GetMoveCount(ply);
        if (moveCount == 0) {
            moves = null;

            score = inCheck
                ? -Scores.mate + ply
                : Scores.draw;
            return true;
        }
        moves = MoveGeneration.GetMoves(ply);
        score = 0;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool CanPrune(int ply, bool isPvNode, bool inCheck)
    {
        return ply != 0 && !isPvNode && !inCheck && !Evaluation.IsAbsoluteEndgame();
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool RFP(int depth, int eval, int beta, bool improving, out int val)
    {
        if (depth <= 3 && !Scores.IsMate(beta)) {
            int margin = improving
                ? RfpImprovingMargin * depth
                : RfpNormalMargin * depth;

            if (eval - margin >= beta) {
                val = eval;
                return true;
            }
        }

        val = 0;
        return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool NMP(bool allowNullMoves, int depth, int ply, int eval, int beta, bool cutNode, out int val)
    {
        if (allowNullMoves && depth >= 3 && eval >= beta) {
            int reduction = NmpBaseReduction + depth / NmpDepthDivisor;

            MoveOrdering.SetSearchStack(ply, 0, 0);

            Board.MakeNullMove();
            int score = -PVS(-beta, -(beta - 1), depth - reduction, ply + 1, 0, Move.Nullmove, Move.Nullmove, false, false, !cutNode);
            Board.UnmakeNullMove();

            if (score >= beta) {
                val = Scores.IsMate(score) ? beta : score;
                return true;
            }
        }

        val = 0;
        return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void FutilityPruning(int depth, int eval, int alfa, ref bool isFutile)
    {
        if (depth <= 3 && !Scores.IsMate(alfa) && eval + futilityPruningMargins[depth] < alfa) {
            isFutile = true;
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Razoring(int depth, int ply, int alfa, int beta, int eval, out int val) 
    {
        if (depth <= 2 && !Scores.IsMate(alfa) && eval + RazoringMargin * depth < alfa) {
            int qScore = QSearch(alfa, beta, ply);
            if (qScore <= alfa) {
                val = qScore;
                return true;
            }
        }

        val = default;
        return false;
    }

    #endregion

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetFallbackMove(out string bestMove)
    {
        if (Options.DebugModeEnabled) Console.Out.WriteLine("info string search returned nullmove");

        // Try get from TT
        var ptr = TranspositionTable.GetTT(Board.HashKey);
        TranspositionTable.Probe(ptr, Board.HashKey, out Move ttMove, out _, out int depth, out int bound);
        if (bound != NodeBounds.None && ttMove != Move.Nullmove && depth != 0) {
            bestMove = ttMove.ToString();
            return;
        }

        // Get best scored move by move-ordering
        int moveCount = MoveGeneration.GetMoveCount(0);
        Move* moves = MoveGeneration.GetMoves(0);

        int bestScore = int.MinValue;
        int bestIndex = 0;

        for (int i = 0; i < moveCount; i++) {
            int moveScore = MoveOrdering.ScoreMove(moves[i], ttMove, Move.Nullmove, 0);

            if (moveScore > bestScore) {
                bestScore = moveScore;
                bestIndex = i;
            }
        }

        bestMove = moves[bestIndex].ToString();
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void GoSearch(bool isPonder, bool isInfiniteSearch, out string bestMove, out string ponderMove)
    {           
        Board.ResetStackCount();
        MoveOrdering.Age();

        nodes = 0;
        searchDepth = 0;
        selDepth = 0;

        ponderSearch = isPonder;
        stopSearch = false;

        infoTimer.Restart();
        timer.Restart();

        nodeInterval = (HardTimeLimit < 50) ? 0xFF : 0xFFF;

        isSearching = true;
        GoPV(isInfiniteSearch, out bestMove, out ponderMove);
        isSearching = false;

        if (bestMove == "0000") GetFallbackMove(out bestMove);
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void GoPV(bool isInfiniteSearch, out string bestMove, out string ponderMove)
    {
        bestMove = "0000"; ponderMove = "0000";

        string prevBestMove = "0000";
        int prevScore = 0;
        int stabilityCount = 0;

        int rootMoveCount = MoveGeneration.GetMoveCount(0);
        int multiPvCount = Math.Clamp(Options.MultiPV, 1, Math.Max(1, rootMoveCount));

        Span<int> multiPvScores = stackalloc int[multiPvCount];
        MultiPvLine[] pvLines = new MultiPvLine[multiPvCount];

        searchDepth = 0;
        while (searchDepth < MaxDepth && (ponderSearch || searchDepth < DepthLimit)) {
            searchDepth += 1;
            multiPvExcludedCount = 0;

            int completedLines = 0;

            for (int pvIdx = 1; pvIdx <= multiPvCount; pvIdx++) {
                int lastScore = multiPvScores[pvIdx - 1];
                int radius = AspirationWindow;
                int alfa = (searchDepth > 3) ? Math.Max(Scores.negInf, lastScore - radius) : Scores.negInf;
                int beta = (searchDepth > 3) ? Math.Min(Scores.posInf, lastScore + radius) : Scores.posInf;

                int aspirationScore = 0;
                int score = 0;

                // Aspiration Window Search
                while (true) {
                    aspirationScore = PVS(alfa, beta, searchDepth, ply: 0, numExtensions: 0, prevMove: Move.Nullmove, excludedMove: Move.Nullmove, allowNullMoves: false, isPvNode: true, cutNode: false);
                    if (searchDepth > 1 && stopSearch) break;

                    if (aspirationScore <= alfa) { // fail low                
                        beta = (alfa + beta) / 2;
                        alfa = Scores.IsMate(aspirationScore)
                            ? Scores.negInf
                            : Math.Max(Scores.negInf, aspirationScore - radius);

                        radius *= 2;
                        continue;
                    }

                    if (aspirationScore >= beta) { // fail high
                        alfa = (alfa + beta) / 2;
                        beta = Scores.IsMate(aspirationScore)
                            ? Scores.posInf
                            : Math.Min(Scores.posInf, aspirationScore + radius);

                        radius *= 2;
                        continue;
                    }

                    score = aspirationScore;
                    break;
                }

                if (searchDepth > 1 && stopSearch) break;

                int rootPvLen = pvLength[0];
                Move* rootPvPtr = pvTable + pvStart[0];

                if (rootPvLen > 0) {
                    multiPvExcluded[multiPvExcludedCount++] = rootPvPtr[0];
                }

                string currentBest = rootPvLen > 0 ? rootPvPtr[0].ToString() : "0000";
                string currentPonder = rootPvLen > 1 ? rootPvPtr[1].ToString() : "0000";

                string pvLine = "";
                for (int i = 0; i < rootPvLen; i++) {
                    pvLine += rootPvPtr[i].ToString() + " ";
                }
                pvLine = pvLine.TrimEnd();

                pvLines[completedLines++] = new MultiPvLine {
                    Score = score,
                    SelDepth = selDepth,
                    Nodes = nodes,
                    Time = infoTimer.ElapsedMilliseconds,
                    BestMove = currentBest,
                    PonderMove = currentPonder,
                    Pv = pvLine
                };
            }

            if (searchDepth > 1 && stopSearch) break;
            if (completedLines == 0) break;

            for (int i = 0; i < completedLines - 1; i++) {
                int maxIdx = i;
                for (int j = i + 1; j < completedLines; j++) {
                    if (pvLines[j].Score > pvLines[maxIdx].Score) {
                        maxIdx = j;
                    }
                }
                if (maxIdx != i) {
                    (pvLines[i], pvLines[maxIdx]) = (pvLines[maxIdx], pvLines[i]);
                }
            }

            int hashfull = TranspositionTable.GetHashfull();
            for (int i = 0; i < completedLines; i++) {
                multiPvScores[i] = pvLines[i].Score;

                int displayScore = pvLines[i].Score;
                bool hasForcedMate = Scores.IsMate(displayScore);
                if (hasForcedMate) { 
                    int mateInPlies = Scores.mate - Math.Abs(displayScore);
                    int mateInMoves = (mateInPlies + 1) / 2;
                    displayScore = Math.Sign(displayScore) * mateInMoves;
                }

                long lineNodes = pvLines[i].Nodes;
                long lineTime = pvLines[i].Time;
                long nps = (lineTime == 0) ? 0 : (1000 * lineNodes / lineTime);

                Console.Out.WriteLine($"info depth {searchDepth} seldepth {pvLines[i].SelDepth} multipv {i + 1} {(hasForcedMate ? "score mate" : "score cp")} {displayScore} hashfull {hashfull} nodes {lineNodes} time {lineTime} nps {nps} pv {pvLines[i].Pv}");
            }

            int primaryScore = pvLines[0].Score;
            if (pvLines[0].BestMove != "0000") {
                bestMove = pvLines[0].BestMove;
                ponderMove = pvLines[0].PonderMove;
            }

            if (!ponderSearch) {
                // Return early if only one move possible
                if (!isInfiniteSearch && rootMoveCount == 1 && multiPvCount == 1) {
                    return;
                }

                long t = timer.ElapsedMilliseconds;

                if (bestMove == prevBestMove) stabilityCount++;
                else stabilityCount = 0;

                int adjustedSoftLimit = SoftTimeLimit;
                if (searchDepth >= InstableDepth && Math.Abs(primaryScore - prevScore) > InstableScoreMargin) { // think more if result instable
                    adjustedSoftLimit = Math.Min(HardTimeLimit, (int) (adjustedSoftLimit * (InstableMultiplier / 100.0)));
                }
                else if (searchDepth >= StableDepth && stabilityCount >= StabilityCountThreshold) { // think less if result stable
                    adjustedSoftLimit = (int) (adjustedSoftLimit * (StableResultMultiplier / 100.0));

                    if (Math.Abs(primaryScore - prevScore) < StableScoreMargin) { // think even less if score is also stable
                        adjustedSoftLimit = (int) (adjustedSoftLimit * (StableScoreMultiplier / 100f));
                    }
                }

                prevBestMove = bestMove;
                prevScore = primaryScore;

                if (t >= adjustedSoftLimit || nodes >= NodeLimit) return;

                nodeInterval = (HardTimeLimit - t < 50) ? 0xFF : 0xFFF;
            }
        }
    }
        
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int PVS(int alfa, int beta, int depth, int ply, int numExtensions, Move prevMove, Move excludedMove, bool allowNullMoves, bool isPvNode, bool cutNode)
    {
        var ttPtr = TranspositionTable.GetTT(Board.HashKey);
        if (ShouldStop()) return 0;

        if (ply > selDepth) selDepth = ply; // Update selDepth 
        pvLength[ply] = 0; // Reset pv table

        bool hasExcludedMove = excludedMove != Move.Nullmove;

        if (IsTerminationNode(ply, out int val)) return val;
            
        if (ReadTT(ttPtr, isPvNode, hasExcludedMove, depth, ply, ref alfa, ref beta, out Move hashMove, out int ttScore, out int ttDepth, out int ttBound)) return ttScore;

        #region Internal Iterative Reductions (IIR)

        if (!isPvNode && depth >= 4 && hashMove == Move.Nullmove && !hasExcludedMove) {
            depth--; 
        }

        #endregion

        bool inCheck = MoveGeneration.IsKingInCheck(Board.ColorToMove);

        if (depth <= 0 && !(inCheck && numExtensions < MaxExtensions)) return QSearch(alfa, beta, ply);
        if (MateDistancePruning(ply, alfa, beta, out val)) return val;
            
        depth = Math.Max(depth, 0);

        EvaluateNode(ply, inCheck, out int eval, out bool improving);

        #region Pruning

        bool isFutile = false;
        if (!hasExcludedMove && CanPrune(ply, isPvNode, inCheck)) {
            if (RFP(depth, eval, beta, improving, out val)) return val;
            if (NMP(allowNullMoves, depth, ply, eval, beta, cutNode, out val)) return val;
            if (Razoring(depth, ply, alfa, beta, eval, out val)) return val;

            FutilityPruning(depth, eval, alfa, ref isFutile);
        }

        #endregion

        if (GenerateMoves(ply, inCheck, out int moveCount, out Move* moves, out int terminationScore)) return terminationScore;
        #region Score Moves

        int* scores = stackalloc int[moveCount];

        Move counterMove = MoveOrdering.GetCounterMove(prevMove);
        for (int i = 0; i < moveCount; i++) {
            scores[i] = MoveOrdering.ScoreMove(moves[i], hashMove, counterMove, ply);
        }

        #endregion

        Move bestMove = Move.Nullmove;
        byte nodeBound = NodeBounds.Upper;
        int bestScore = Scores.negInf;

        // Loop over all moves
        for (int i = 0; i < moveCount; i++) {
            #region Sort Moves

            int bestIndex = i;

            for (int j = i + 1; j < moveCount; j++) {
                if (scores[j] > scores[bestIndex]) {
                    bestIndex = j;
                }
            }

            if (i != bestIndex) {
                (scores[i], scores[bestIndex]) = (scores[bestIndex], scores[i]);
                (moves[i], moves[bestIndex]) = (moves[bestIndex], moves[i]);
            }

            #endregion

            Move move = moves[i];

            // Skip exluded moves
            if (move == excludedMove) continue;
            if (ply == 0 && multiPvExcludedCount > 0) {
                bool alreadySearched = false;
                for (int k = 0; k < multiPvExcludedCount; k++) {
                    if (multiPvExcluded[k] == move) {
                        alreadySearched = true;
                        break;
                    }
                }
                if (alreadySearched) continue;
            }

            #region SEE Pruning

            if (ply != 0 && !isPvNode && !inCheck && i > 0 && depth <= 4
                && move.Flag() != Flags.EnPassant && !move.IsPromotion()) {
                bool isCapture = move.IsCapture();
                int threshold = isCapture ? -SeeCaptureMargin * depth : -SeeQuietMargin * depth * depth;

                if (!MoveOrdering.SEE_GE(move.Origin(), move.Target(), threshold)) {
                    continue;
                }
            }

            #endregion

            #region Extensions

            // When in check
            int extension = (numExtensions < MaxExtensions && inCheck) ? 1 : 0;

            #region Singular Extension

            if (ply != 0
                && !hasExcludedMove
                && move == hashMove
                && depth >= 8
                && numExtensions + extension < MaxExtensions
                && ttDepth >= depth - 3
                && (ttBound == NodeBounds.Lower || ttBound == NodeBounds.Exact)
                && !Scores.IsMate(ttScore)) 
            {
                int singularBeta = ttScore - SingularMargin * depth;
                int singularDepth = (depth - 1) >> 1;

                int singularScore = PVS(singularBeta - 1, singularBeta, singularDepth, ply, numExtensions, prevMove, move, false, false, cutNode);

                if (singularScore < singularBeta) {
                    extension += (singularScore < singularBeta - DoubleExtensionMargin) ? 2 : 1;
                }
                else if (singularScore >= beta) {
                    return singularScore; // Multicut, another move also beats beta at reduced depth
                }
                else if (ttScore >= beta) {
                    extension -= 1; // Negative extension: TT move wasn't singular, and other move is close to beta
                }
            }

            extension = Math.Min(extension, MaxExtensions - numExtensions);

            #endregion

            #endregion

            int movedPiece = Board.Mailbox[move.Origin()];
            MoveOrdering.SetSearchStack(ply, movedPiece, move.Target());

            Board.MakeMove(move);

            bool isCheck = MoveGeneration.IsKingInCheck(Board.ColorToMove);
            bool isQuiet = move.IsQuiet();

            int histScore = !isQuiet ? 0
                : MoveOrdering.GetQuietHistoryScore(Board.SideToWait, movedPiece, move.Origin(), move.Target(), ply);
                    
            #region Late Move Pruning, Futility Pruning & History Pruning

            if (!isPvNode && !inCheck && !isCheck && isQuiet) {
                // LMP & Futility Pruning
                int lmpLimit = improving 
                    ? LmpThreshold[depth]
                    : (LmpThreshold[depth] >> 1);
                if ((depth <= 3 && i >= lmpLimit) || isFutile) {
                    Board.UnmakeMove(move);
                    continue;
                }

                // History Pruning
                if (depth <= 2 && i > 0 && histScore < -HistoryPruningMargin * depth) {
                    Board.UnmakeMove(move);
                    continue;
                }
            }

            #endregion

            #region PV Search & Late Move Reductions

            int newDepth = depth - 1 + extension;
            int newNumExtensions = numExtensions + extension;

            int score;
            if (i == 0) {
                bool childCutNode = !isPvNode && !cutNode;
                score = -PVS(-beta, -alfa, newDepth, ply + 1, newNumExtensions, move, Move.Nullmove, true, isPvNode, childCutNode);
            }
            else {
                bool LMR = depth >= 3
                    && i >= 3
                    && isQuiet
                    && !inCheck
                    && !isCheck;
                if (LMR) {
                    int d = Math.Clamp(depth, 1, 63);
                    int m = Math.Clamp(i, 1, 63);
                    int reduction = LmrReductions[d << 6 | m];

                    if (isPvNode) reduction--;
                    if (!improving) reduction++;
                    if (cutNode) reduction++;
                    reduction -= Math.Clamp(histScore / HistoryLmrDivisor, -2, 2);

                    int reducedDepth = Math.Clamp(newDepth - reduction, 1, newDepth);

                    score = -PVS(-(alfa + 1), -alfa, reducedDepth, ply + 1, newNumExtensions, move, Move.Nullmove, true, false, true);

                    if (score > alfa) {
                        score = -PVS(-(alfa + 1), -alfa, newDepth, ply + 1, newNumExtensions, move, Move.Nullmove, true, false, !cutNode);
                    }
                }
                else score = -PVS(-(alfa + 1), -alfa, newDepth, ply + 1, newNumExtensions, move, Move.Nullmove, true, false, true);

                if (score > alfa && beta - alfa > 1) {
                    score = -PVS(-beta, -alfa, newDepth, ply + 1, newNumExtensions, move, Move.Nullmove, true, true, false);
                }
            }

            #endregion

            Board.UnmakeMove(move);

            if (score > bestScore) {
                bestScore = score;
            }
            if (score >= beta) {
                #region Record Killer and History

                int bonus = Math.Min(depth * 32, 1024);

                for (int j = 0; j < i; j++) {
                    if (moves[j].IsCapture()) {
                        int mOrigin = moves[j].Origin();
                        int mTarget = moves[j].Target();
                        int capType = (moves[j].Flag() == Flags.EnPassant) ? Pieces.Pawn : Pieces.GetType(Board.Mailbox[mTarget]);

                        int* losingCapHist = MoveOrdering.GetCaptureHistoryTable(Board.Mailbox[mOrigin], mTarget, capType);
                        *losingCapHist = Math.Clamp(*losingCapHist - bonus, -32_768, 32_768);
                    }
                }

                if (move.IsQuiet()) {
                    MoveOrdering.RecordCounterMove(prevMove, move);
                    MoveOrdering.RecordKillerMove(ply, move);

                    for (int j = 0; j < i; j++) {
                        if (moves[j].IsQuiet()) {
                            int mOrigin = moves[j].Origin();
                            int mTarget = moves[j].Target();

                            int* losingHistory = MoveOrdering.GetHistoryTable(Board.SideToMove, mOrigin, mTarget);
                            *losingHistory = Math.Clamp(*losingHistory - bonus, -16384, 16384);
                        }
                    }

                    int* winningHistory = MoveOrdering.GetHistoryTable(Board.SideToMove, move.Origin(), move.Target());
                    *winningHistory = Math.Clamp(*winningHistory + bonus, -16384, 16384);

                    MoveOrdering.UpdateContinuationHistory(movedPiece, move.Target(), ply, bonus);
                }
                else if (move.IsCapture()) {
                    int mOrigin = move.Origin();
                    int mTarget = move.Target();
                    int capType = (move.Flag() == Flags.EnPassant) ? Pieces.Pawn : Pieces.GetType(Board.Mailbox[mTarget]);

                    int* winningCapHist = MoveOrdering.GetCaptureHistoryTable(Board.Mailbox[mOrigin], mTarget, capType);
                    *winningCapHist = Math.Clamp(*winningCapHist + bonus, -32_768, 32_768);
                }

                #endregion

                nodeBound = NodeBounds.Lower;
                bestMove = move;

                break;
            }
            if (score > alfa) {
                alfa = score;

                nodeBound = NodeBounds.Exact;
                bestMove = move;

                #region Update PV

                int myStart = pvStart[ply];
                int nextStart = pvStart[ply + 1];
                int nextLength = pvLength[ply + 1];

                pvTable[myStart] = bestMove;

                Move* dest = pvTable + myStart + 1;
                Move* src = pvTable + nextStart;

                for (int k = 0; k < nextLength; k++) {
                    dest[k] = src[k];
                }

                pvLength[ply] = nextLength + 1;

                #endregion
            }
        }

        #region Store Transpostion Table

        if (!hasExcludedMove && ((!HasSearchMoves && multiPvExcludedCount == 0) || ply > 0) && (searchDepth == 1 || !stopSearch)) {
            int scoreToStore = (nodeBound == NodeBounds.Upper) ? alfa : bestScore;

            scoreToStore = TranspositionTable.CompressScore(scoreToStore, ply);
            TranspositionTable.Store(ttPtr, Board.HashKey, bestMove, scoreToStore, depth, nodeBound, Board.Age);
        }

        #endregion

        return bestScore;
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int QSearch(int alfa, int beta, int ply)
    {
        if (ShouldStop()) return 0;

        if (ply > selDepth) selDepth = ply;
        if (ply >= MaxDepth - 1) return Evaluation.Evaluate();
            
        bool inCheck = MoveGeneration.IsKingInCheck(Board.ColorToMove);
            
        int bestScore = Scores.negInf;
        int moveCount;
        Move* moves;

        int eval = 0;
        if (!inCheck) {
            #region Stand Pat & Delta Pruning

            eval = Evaluation.Evaluate();
            bestScore = eval;
                
            if (eval >= beta) return eval;
                
            const int bigDelta = 975;
            if (eval + bigDelta < alfa) return alfa;
                
            if (eval > alfa) alfa = eval;
                
            #endregion
                
            #region Generate Captures
                
            MoveGeneration.GenerateCaptures(ply);
            moveCount = MoveGeneration.GetMoveCount(ply);
            if (moveCount == 0) return eval;
            moves = MoveGeneration.GetMoves(ply);
                
            #endregion
        }
        else {
            #region Generate Moves

            MoveGeneration.GenerateMoves(ply);
            moveCount = MoveGeneration.GetMoveCount(ply);
            moves = MoveGeneration.GetMoves(ply);

            #endregion

            if (moveCount == 0) {
                return -Scores.mate + ply;
            }
        }

        #region Score Moves

        int* scores = stackalloc int[moveCount];
        for (int i = 0; i < moveCount; i++) {
            scores[i] = MoveOrdering.ScoreCapture(moves[i]);
        }

        #endregion

        for (int i = 0; i < moveCount; i++) {
            #region Sort Moves

            int bestIndex = i;
            for (int j = i + 1; j < moveCount; j++) {
                if (scores[j] > scores[bestIndex]) {
                    bestIndex = j;
                }
            }

            if (i != bestIndex) {
                (scores[i], scores[bestIndex]) = (scores[bestIndex], scores[i]);
                (moves[i], moves[bestIndex]) = (moves[bestIndex], moves[i]);
            }


            #endregion

            Move move = moves[i];

            #region SEE Pruning

            if (!inCheck && move.Flag() != Flags.EnPassant && !move.IsPromotion()) {
                int origin = move.Origin();
                int target = move.Target();

                int aggressor = Pieces.GetType(Board.Mailbox[origin]);
                int victim = Pieces.GetType(Board.Mailbox[target]);

                if (MoveOrdering.PieceValues[aggressor] > MoveOrdering.PieceValues[victim] && !MoveOrdering.SEE_GE(origin, target, QSearchSeeMargin)) {
                    continue;
                }
            }

            #endregion

            Board.MakeMove(move);
            int score = -QSearch(-beta, -alfa, ply + 1);
            Board.UnmakeMove(move);

            if (score > bestScore) bestScore = score;

            if (score >= beta) return score;
            if (score > alfa) alfa = score;
        }

        return bestScore;
    }

    #endregion
}
