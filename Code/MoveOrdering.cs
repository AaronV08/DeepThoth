using Codes;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public static unsafe class MoveOrdering
{
    static MoveOrdering()
    {
        PromotionBonuses[Pieces.Knight] = 100000;
        PromotionBonuses[Pieces.Bishop] = 110000;
        PromotionBonuses[Pieces.Rook] = 130000;
        PromotionBonuses[Pieces.Queen] = 900000;

        PieceValues[Pieces.King] = 10000;
        PieceValues[Pieces.Pawn] = 100;
        PieceValues[Pieces.Knight] = 300;
        PieceValues[Pieces.Bishop] = 300;
        PieceValues[Pieces.Rook] = 500;
        PieceValues[Pieces.Queen] = 900;

        for (int victim = 1; victim <= 7; victim++) {
            if (victim == 3) continue;

            for (int aggressor = 1; aggressor <= 7; aggressor++) {
                if (aggressor == 3) continue;

                MvvLvaTbl[victim << 3 | aggressor] = (PieceValues[victim] * 10) - PieceValues[aggressor];
            }
        }
    }

    #region Data

    private static readonly int* MvvLvaTbl = (int*) NativeMemory.AllocZeroed(8 * 8, sizeof(int));

    public static readonly int* PieceValues = (int*) NativeMemory.AllocZeroed(8, sizeof(int));
    private static readonly int* PromotionBonuses = (int*) NativeMemory.AllocZeroed(8, sizeof(int));
    private static readonly int[] PieceOrder = [
        Pieces.Pawn, Pieces.Knight, Pieces.Bishop, Pieces.Rook, Pieces.Queen, Pieces.King
    ];

    private static readonly Move* counterMoves = (Move*) NativeMemory.AllocZeroed(2 * 64 * 64, (nuint) sizeof(Move));
    private static readonly Move* killerMoves = (Move*) NativeMemory.AllocZeroed(256 * 2, (nuint) sizeof(Move));
    private static readonly int* historyTable = (int*) NativeMemory.AllocZeroed(2 * 64 * 64, sizeof(int));
    private static readonly int* captureHistoryTable = (int*) NativeMemory.AllocZeroed(24 * 64 * 8, sizeof(int));

    private const int ConthistSize = 24 * 64 * 24 * 64;
    private static readonly int* continuationHistoryTable = (int*) NativeMemory.AllocZeroed(ConthistSize, sizeof(int));
    private static readonly int* stackPiece = (int*) NativeMemory.AllocZeroed(Search.MaxDepth, sizeof(int));
    private static readonly int* stackTarget = (int*) NativeMemory.AllocZeroed(Search.MaxDepth, sizeof(int));

    #endregion

    #region Counter Moves

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ClearCounterMoves()
    {
        NativeMemory.Clear(counterMoves, 2 * 64 * 64 * (nuint) sizeof(Move));
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void RecordCounterMove(Move prevMove, Move counterMove)
    {
        if (prevMove != Move.Nullmove) {
            counterMoves[(Board.SideToMove << 12) | (prevMove.Origin() << 6) | prevMove.Target()] = counterMove;
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Move GetCounterMove(Move prevMove)
    {
        if (prevMove == Move.Nullmove) return Move.Nullmove;
        return counterMoves[(Board.SideToMove << 12) | (prevMove.Origin() << 6) | prevMove.Target()];
    }

    #endregion

    #region Killer Moves

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ClearKillerMoves() => NativeMemory.Clear(killerMoves, 256 * 2 * (nuint) sizeof(Move));
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void RecordKillerMove(int ply, Move move)
    {
        if (killerMoves[(ply << 1) | 0] == move) return;

        killerMoves[(ply << 1) | 1] = killerMoves[(ply << 1) | 0];
        killerMoves[(ply << 1) | 0] = move;
    }

    #endregion

    #region History Table

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ClearHistoryTable() => NativeMemory.Clear(historyTable, 2 * 64 * 64 * sizeof(int));
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int* GetHistoryTable(int side, int origin, int target)
    {
        return &historyTable[(side << 12) | (origin << 6) | target];
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void AgeHistoryTable()
    {
        int size = 2 * 64 * 64;
        for (int i = 0; i < size; i++) {
            *(historyTable + i) >>= 1;
        }
    }

    #endregion

    #region Capture History Table

    public static void ClearCaptureHistoryTable()
    {
        NativeMemory.Clear(captureHistoryTable, 24 * 64 * 8 * sizeof(int));
    }
    public static int* GetCaptureHistoryTable(int movingPiece, int target, int capturedPiece)
    {
        return &captureHistoryTable[(movingPiece << 9) | (target << 3) | capturedPiece];
    }
    public static void AgeCaptureHistoryTable()
    {
        int size = 24 * 64 * 8;
        for (int i = 0; i < size; i++) {
            *(captureHistoryTable + i) >>= 1;
        }
    }

    #endregion

    #region Continuation History Table

    public static void ClearContinuationHistoryTable()
    {
        NativeMemory.Clear(continuationHistoryTable, ConthistSize * sizeof(int));
    }
    public static void AgeContinuationHistoryTable()
    {
        for (int i = 0; i < ConthistSize; i++) {
            *(continuationHistoryTable + i) >>= 1;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SetSearchStack(int ply, int piece, int target)
    {
        stackPiece[ply] = piece;
        stackTarget[ply] = target;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int* GetConthistEntry(int prevPiece, int prevTo, int currPiece, int currTo)
    {
        int prevIdx = (prevPiece << 6) | prevTo;
        int currIdx = (currPiece << 6) | currTo;
        return &continuationHistoryTable[prevIdx * 1536 + currIdx];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetContinuationScore(int piece, int target, int ply)
    {
        int score = 0;

        if (ply >= 1 && stackPiece[ply - 1] != 0) {
            score += *GetConthistEntry(stackPiece[ply - 1], stackTarget[ply - 1], piece, target);
        }
        if (ply >= 2 && stackPiece[ply - 2] != 0) {
            score += *GetConthistEntry(stackPiece[ply - 2], stackTarget[ply - 2], piece, target);
        }

        return score;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void UpdateContinuationHistory(int piece, int target, int ply, int bonus)
    {
        if (ply >= 1 && stackPiece[ply - 1] != 0) {
            int* entry = GetConthistEntry(stackPiece[ply - 1], stackTarget[ply - 1], piece, target);
            *entry = Math.Clamp(*entry + bonus, -16384, 16384);
        }
        if (ply >= 2 && stackPiece[ply - 2] != 0) {
            int* entry = GetConthistEntry(stackPiece[ply - 2], stackTarget[ply - 2], piece, target);
            *entry = Math.Clamp(*entry + bonus, -16384, 16384);
        }
    }

    #endregion

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetQuietHistoryScore(int side, int piece, int origin, int target, int ply)
    {
        return *GetHistoryTable(side, origin, target)
            + GetContinuationScore(piece, target, ply);
    }

    #region SEE

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong GetAttackers(int to, ulong occupancy)
    {
        ulong knights = Board.Bitboards[Colors.White | Pieces.Knight] | Board.Bitboards[Colors.Black | Pieces.Knight];
        ulong bishops = Board.Bitboards[Colors.White | Pieces.Bishop] | Board.Bitboards[Colors.Black | Pieces.Bishop];
        ulong rooks = Board.Bitboards[Colors.White | Pieces.Rook] | Board.Bitboards[Colors.Black | Pieces.Rook];
        ulong queens = Board.Bitboards[Colors.White | Pieces.Queen] | Board.Bitboards[Colors.Black | Pieces.Queen];
        ulong kings = Board.Bitboards[Colors.White | Pieces.King] | Board.Bitboards[Colors.Black | Pieces.King];

        ulong pawnAttackers =
            (MoveGeneration.Database.PawnMap(to, Colors.BlackSide) & Board.Bitboards[Colors.White | Pieces.Pawn]) |
            (MoveGeneration.Database.PawnMap(to, Colors.WhiteSide) & Board.Bitboards[Colors.Black | Pieces.Pawn]);

        return pawnAttackers
            | (MoveGeneration.Database.KnightMap(to) & knights)
            | (MoveGeneration.Database.KingMap(to) & kings)

            | (MoveGeneration.Database.BishopMap(occupancy, to) & (bishops | queens))
            | (MoveGeneration.Database.RookMap(occupancy, to) & (rooks | queens));
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int GetLeastValuableAttacker(ulong sideAttackers, out ulong fromBitboard)
    {
        foreach (int pieceType in PieceOrder) {
            ulong typeBitboard = Board.Bitboards[Colors.White | pieceType] | Board.Bitboards[Colors.Black | pieceType];
            ulong subset = sideAttackers & typeBitboard;

            if (subset != 0) {
                fromBitboard = subset & (0ul - subset);
                return pieceType;
            }
        }

        fromBitboard = 0;
        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool SEE_GE(int from, int to, int threshold)
    {
        int attackerPiece = Pieces.GetType(Board.Mailbox[from]);
        int targetPiece = Pieces.GetType(Board.Mailbox[to]);

        // Can we reach threshold on a free capture?
        int swap = PieceValues[targetPiece] - threshold;
        if (swap < 0) return false;

        // Do we still reacht threshold if opponent captures our piece for free?
        swap = PieceValues[attackerPiece] - swap;
        if (swap <= 0) return true;

        int colorToMove = Board.ColorToMove;
        ulong occupancy = Board.Occupied ^ (1ul << from);
        ulong attackers = GetAttackers(to, occupancy);
            
        ulong queens = Board.Bitboards[Colors.White | Pieces.Queen] | Board.Bitboards[Colors.Black | Pieces.Queen];
        ulong diagSliders = Board.Bitboards[Colors.White | Pieces.Bishop] | Board.Bitboards[Colors.Black | Pieces.Bishop] | queens;
        ulong orthoSliders = Board.Bitboards[Colors.White | Pieces.Rook] | Board.Bitboards[Colors.Black | Pieces.Rook] | queens;

        int res = 1;

        while (true) {
            colorToMove ^= 0b11_000;
            attackers &= occupancy;

            ulong sideAttackers = attackers & Board.Bitboards[colorToMove];
            if (sideAttackers == 0) break;

            if ((sideAttackers & Board.Bitboards[colorToMove | Pieces.King]) == sideAttackers
                && (attackers & Board.Bitboards[colorToMove ^ 0b11_000]) != 0) {
                break;
            }

            res ^= 1;

            attackerPiece = GetLeastValuableAttacker(sideAttackers, out ulong fromBitboard);
            swap = PieceValues[attackerPiece] - swap;

            if (swap < res) break;

            occupancy ^= fromBitboard;
            attackers |= ((MoveGeneration.Database.BishopMap(occupancy, to) & diagSliders)
                        | (MoveGeneration.Database.RookMap(occupancy, to) & orthoSliders)) & occupancy;
        }

        return res != 0;
    }

    #endregion

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Age()
    {
        AgeHistoryTable();
        AgeCaptureHistoryTable();
        AgeContinuationHistoryTable();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ScoreCapture(Move move)
    {
        if (move.IsQuiet()) return 0;

        int victim = Pieces.GetType(Board.Mailbox[move.Target()]);
        int aggressor = Pieces.GetType(Board.Mailbox[move.Origin()]);

        if (move.Flag() == Flags.EnPassant) {
            return MvvLvaTbl[Pieces.Pawn << 3 | Pieces.Pawn];
        }

        if (move.IsPromotion(out byte promoType)) {
            return 100000 + PromotionBonuses[promoType] + MvvLvaTbl[victim << 3 | aggressor];
        }

        return MvvLvaTbl[victim << 3 | aggressor];
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ScoreMove(Move move, Move ttMove, Move counterMove, int ply)
    {
        // 1. TT Move
        if (move == ttMove) return 10_000_000;

        int origin = move.Origin();
        int target = move.Target();

        int capturedPiece = (move.Flag() == Flags.EnPassant) ? Pieces.Pawn : Pieces.GetType(Board.Mailbox[target]);
        int movingPiece = Pieces.GetType(Board.Mailbox[origin]);

        // 2. Captures
        if (capturedPiece != Pieces.None) {
            bool isWinningOrEqual;
                
            if (move.Flag() == Flags.EnPassant || move.IsPromotion()) {
                isWinningOrEqual = true;
            }
            else if (PieceValues[movingPiece] <= PieceValues[capturedPiece]) {
                isWinningOrEqual = true;
            }
            else {
                isWinningOrEqual = SEE_GE(origin, target, 0);
            }

            int baseCaptureScore = isWinningOrEqual ? 2_000_000 : 100_000;
            int capHist = Math.Clamp(captureHistoryTable[(Board.Mailbox[origin] << 9) | (target << 3) | capturedPiece] >> 5, -500, 500);

            if (move.IsPromotion(out byte promoType)) {
                return baseCaptureScore + PromotionBonuses[promoType] + MvvLvaTbl[capturedPiece << 3 | movingPiece] + capHist;
            }
            return baseCaptureScore + MvvLvaTbl[capturedPiece << 3 | movingPiece] + capHist;
        }

        // Quiet Promotions
        if (move.IsPromotion(out byte pType)) {
            return 1_500_000 + PromotionBonuses[pType];
        }

        // 3. Quiet Moves: Check Killers
        if (move == killerMoves[ply << 1]) return 900_000;
        if (move == killerMoves[ply << 1 | 1]) return 800_000;

        // 4. Quiet Moves: Check Counters
        if (counterMove != Move.Nullmove && move == counterMove) return 650_000;

        int historyScore = GetQuietHistoryScore(Board.SideToMove, Board.Mailbox[origin], origin, target, ply);
        int clampedHistory = Math.Clamp(historyScore, -500_000, 500_000);
        return 100_000 + clampedHistory;
    }
}
