using Codes;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public readonly record struct Score(int MG, int EG)
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Score operator +(Score left, Score right) => new(left.MG + right.MG, left.EG + right.EG);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Score operator -(Score left, Score right) => new(left.MG - right.MG, left.EG - right.EG);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Score operator -(Score value) => new(-value.MG, -value.EG);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Score operator *(Score left, Score right) => new(left.MG * right.MG, left.EG * right.EG);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Score operator /(Score left, Score right) => new(left.MG / right.MG, left.EG / right.EG);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Score operator *(Score left, int right) => new(left.MG * right, left.EG * right);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Score operator *(int left, Score right) => new(left * right.MG, left * right.EG);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Score operator /(Score left, int right) => new(left.MG / right, left.EG / right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Score operator >>(Score left, int right) => new(left.MG >> right, left.EG >> right);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Score operator <<(Score left, int right) => new(left.MG << right, left.EG << right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Tapered(Score score)
    {
        int totalPhase = Evaluation.TotalPhase;

        int p = Math.Clamp(Evaluation.Phase, 0, Evaluation.TotalPhase);
        return ((score.MG * p) + (score.EG * (totalPhase - p)) + (totalPhase / 2)) / totalPhase;
    }
}
    
public static unsafe class Evaluation
{        
    static Evaluation()
    {
        IsTexelTuning = false;

        #region Init Lookup Tables

        static void Copy(Score* lookup, int type, in int[] mgArr, in int[] egArr)
        {
            for (int i = 0; i < 64; i++) 
                lookup[(type << 6) | i] = new Score(mgArr[i], egArr[i]);
        }
            
        int[] mgPawnTbl = [
                0,    0,    0,    0,    0,    0,    0,    0, 
                -17,  -16,  -11,  -20,   -5,    8,   16,  -20, 
                -21,  -19,  -14,  -15,   -1,  -12,    3,  -18, 
                -15,  -18,   -9,    2,    5,    2,   -9,  -14, 
                -12,   -7,   -5,   -1,   20,   12,    1,  -11, 
                10,    9,   16,   17,   21,   27,   13,    8, 
                46,   46,   46,   45,   45,   46,   44,   44, 
                0,    0,    0,    0,    0,    0,    0,    0, 
        ];
        int[] mgKnightTbl = [
                -50,  -42,  -31,  -28,  -24,  -23,  -40,  -50, 
                -40,  -22,   -7,   -1,   -1,   -2,  -20,  -25, 
                -34,  -11,   -8,   10,   16,    1,    5,  -23, 
                -19,    0,   10,   17,   17,   14,    4,  -17, 
                -24,    2,   18,   31,   19,   27,    9,  -19, 
                -30,    3,   13,   19,   22,   14,    3,  -28, 
                -40,  -20,    0,    0,    0,    3,  -20,  -40, 
                -56,  -40,  -30,  -30,  -30,  -30,  -40,  -51, 
        ];
        int[] mgBishopTbl = [
                -20,   -1,  -15,  -10,  -10,  -12,  -10,  -18, 
                -4,    1,    9,   -6,    6,    6,   21,   -4, 
                -11,   10,    8,    6,    6,    9,   10,   -3, 
                -10,   -4,    2,   17,   13,   -4,   -2,   -4, 
                -10,    3,    5,   17,   13,    7,    0,  -10, 
                -10,    0,    4,    9,    9,    9,    2,    0, 
                -14,   -6,   -6,   -5,   -5,   -5,   -6,  -12, 
                -20,  -10,  -10,  -10,  -10,  -10,  -10,  -20, 
        ];
        int[] mgRookTbl = [
                -14,   -8,   -3,    4,    7,    4,   -3,  -16, 
                -14,   -6,   -4,   -3,   -4,   -2,    0,   -9, 
                -11,   -6,   -5,   -5,   -3,   -4,    4,   -7, 
                -6,   -2,   -3,   -2,   -3,   -4,    0,   -5, 
                -5,    0,    1,    1,    0,    2,    2,   -3, 
                -5,    2,    1,    0,    4,    4,    4,   -1, 
                4,    9,   11,   13,   12,   14,   12,    9, 
                0,    0,    0,    0,    0,    0,    0,    2, 
        ];
        int[] mgQueenTbl = [
                -19,  -12,   -9,   -2,   -3,  -12,  -10,  -20, 
                -10,   -4,    0,    4,    4,    5,    0,   -8, 
                -12,   -3,    0,   -5,    0,    3,    7,   -6, 
                -9,   -5,   -2,    4,    4,    4,    5,    1, 
                -4,   -2,    2,    1,    7,    9,    8,    7, 
                -9,   -2,    3,    7,    9,   15,   10,   12, 
                -12,   -9,   -2,    0,    2,    4,    0,   -2, 
                -20,  -10,  -10,   -5,   -4,  -10,  -10,  -20, 
        ];
        int[] mgKingTbl = [
                -3,   36,   26,  -22,   -3,  -21,   18,    4, 
                -6,   -8,  -16,  -24,  -26,  -20,   14,    1, 
                -20,  -20,  -32,  -34,  -34,  -34,  -20,  -24, 
                -30,  -30,  -40,  -42,  -44,  -44,  -32,  -32, 
                -40,  -40,  -50,  -50,  -50,  -50,  -40,  -40, 
                -50,  -50,  -60,  -60,  -60,  -60,  -50,  -50, 
                -60,  -60,  -70,  -70,  -70,  -70,  -60,  -60, 
                -70,  -70,  -80,  -80,  -80,  -80,  -70,  -70, 
        ];
        int[] egPawnTbl = [
                0,    0,    0,    0,    0,    0,    0,    0, 
                12,   13,    7,    2,   11,   12,    5,    1, 
                6,    4,    1,    5,    4,    6,    0,   -3, 
                14,   12,    0,   -7,   -7,    0,    6,    3, 
                34,   22,   11,   -6,   -6,    6,   18,   20, 
                56,   54,   42,   27,   30,   39,   50,   50, 
                93,   92,   92,   87,   89,   91,   92,   92, 
                0,    0,    0,    0,    0,    0,    0,    0, 
        ];
        int[] egKnightTbl = [
                -30,  -14,  -10,   -8,   -8,   -9,  -11,  -30, 
                -10,    0,   -1,   -3,   -2,    0,    0,   -6, 
                -10,   -4,    0,   10,   10,   -3,   -2,   -8, 
                -5,    0,   12,   15,   18,   12,    2,   -6, 
                -5,    4,   13,   19,   17,   14,    4,   -4, 
                -8,    0,    6,   12,   10,    5,    0,  -10, 
                -10,    0,    0,    0,   -1,    0,    0,  -10, 
                -32,  -10,  -10,  -10,  -10,  -10,  -10,  -32, 
        ];
        int[] egBishopTbl = [
                -10,   -1,   -5,   -5,   -5,   -3,   -5,  -10, 
                -3,   -5,   -4,    0,    0,    0,   -1,   -5, 
                -5,    2,    5,    6,   10,    5,   -2,   -4, 
                -5,    0,    5,    9,    8,    2,    0,   -5, 
                -3,    2,    5,   12,    6,    5,    0,   -4, 
                -3,    0,    2,    3,    3,    5,    0,   -1, 
                -5,   -1,    0,    0,    0,    0,    0,   -5, 
                -10,   -5,   -5,   -5,   -5,   -5,   -5,  -10, 
        ];
        int[] egRookTbl = [
                3,   -2,    1,   -4,   -7,    1,   -2,   -9, 
                -9,   -4,   -4,   -4,   -6,   -4,   -2,   -9, 
                -5,   -4,   -4,   -4,   -4,   -4,   -2,   -6, 
                -3,    0,    0,    0,    0,    0,    0,   -5, 
                4,    3,    5,    4,    0,    1,    2,   -1, 
                4,    7,    5,    4,    4,    4,    2,   -1, 
                8,   10,   12,    9,    6,    9,    7,    7, 
                2,    4,    2,    2,    1,    2,    2,    2, 
        ];
        int[] egQueenTbl = [
                -20,  -10,  -10,   -4,   -5,  -12,  -10,  -20, 
                -10,   -2,   -4,   -2,    2,    0,    0,  -10, 
                -10,    0,    4,    3,    5,    7,    4,   -8, 
                -5,    0,    3,    7,    7,    5,    4,   -1, 
                -5,    0,    3,    7,    7,    9,    4,    1, 
                -10,    0,    7,    7,    9,   10,    4,   -4, 
                -10,   -2,    2,    2,    4,    4,    0,   -6, 
                -20,  -10,   -8,   -3,   -2,   -8,  -10,  -20, 
        ];
        int[] egKingTbl = [
                -52,  -37,  -30,  -30,  -31,  -25,  -40,  -65, 
                -30,  -10,   -1,    0,    4,    1,  -11,  -32, 
                -30,   -1,   14,   21,   21,   13,   -1,  -27, 
                -30,    0,   26,   36,   35,   26,    3,  -28, 
                -28,    4,   31,   40,   38,   34,    9,  -24, 
                -28,    4,   22,   32,   32,   26,    7,  -26, 
                -30,   -8,    2,    2,    4,    4,   -6,  -29, 
                -50,  -30,  -30,  -30,  -30,  -30,  -30,  -50, 
        ];

        Copy(pieceSquareTables, Pieces.Pawn,   mgPawnTbl,   egPawnTbl);
        Copy(pieceSquareTables, Pieces.Knight, mgKnightTbl, egKnightTbl);
        Copy(pieceSquareTables, Pieces.Bishop, mgBishopTbl, egBishopTbl);
        Copy(pieceSquareTables, Pieces.Rook,   mgRookTbl,   egRookTbl);
        Copy(pieceSquareTables, Pieces.Queen,  mgQueenTbl,  egQueenTbl);
        Copy(pieceSquareTables, Pieces.King,   mgKingTbl,   egKingTbl);

        #endregion

        #region Init Manhattan Distance

        int[] centerManhattan = [
                6, 5, 4, 3, 3, 4, 5, 6,
                5, 4, 3, 2, 2, 3, 4, 5,
                4, 3, 2, 1, 1, 2, 3, 4,
                3, 2, 1, 0, 0, 1, 2, 3,
                3, 2, 1, 0, 0, 1, 2, 3,
                4, 3, 2, 1, 1, 2, 3, 4,
                5, 4, 3, 2, 2, 3, 4, 5,
                6, 5, 4, 3, 3, 4, 5, 6
            ];
        for (int i = 0; i < 64; i++) {
            centerManhattanDistance[i] = centerManhattan[i];

            for (int j = 0; j < 64; j++) {
                int file1 = i & 7;
                int file2 = j & 7;
                int rank1 = i >> 3;
                int rank2 = j >> 3;

                int rankDist = Math.Abs(rank2 - rank1);
                int fileDist = Math.Abs(file2 - file1);

                int manhattan = rankDist + fileDist;
                manhattanDistance[i << 6 | j] = manhattan;
            }
        }

        #endregion

        #region Init Piece Values

        pieceValues[Pieces.King] = new Score(0, 0);
        pieceValues[Pieces.Pawn] = new Score(100, 100);
        pieceValues[Pieces.Knight] = new Score(334, 321);
        pieceValues[Pieces.Bishop] = new Score(339, 328);
        pieceValues[Pieces.Rook] = new Score(479, 564);
        pieceValues[Pieces.Queen] = new Score(942, 961);

        #endregion

        #region Init Phase Values

        phaseValues[Pieces.King] = 0; 
        phaseValues[Pieces.Pawn] = 0; 
        phaseValues[Pieces.Knight] = 1; // knight
        phaseValues[Pieces.Bishop] = 1; // bishop
        phaseValues[Pieces.Rook] = 2; // rook
        phaseValues[Pieces.Queen] = 4; // queen

        #endregion

        #region Init Pawn Structure Masks

        ulong fileMask = 0x0101010101010101ul;
        ulong rankMask = 0x00000000000000FFul;
        for (int i = 0; i < 8; i++) {
            fileMasks[i] = fileMask << i;

            adjacentFileMasks[i] = 0ul;
            if (i != 0) adjacentFileMasks[i] |= fileMask << (i - 1);
            if (i != 7) adjacentFileMasks[i] |= fileMask << (i + 1);
        }
        for (int i = 8; i < 56; i++) {
            // for both white and black!

            int file = i & 7;
            int rank = i >> 3;

            ulong upperRanks = 0ul;
            for (int r = rank + 1; r < 8; r++) {
                upperRanks |= rankMask << (r * 8);
            }
            ulong lowerRanks = 0ul;
            for (int r = 0; r < rank; r++) {
                lowerRanks |= rankMask << (r * 8);
            }

            ulong wPassedPawnMask = upperRanks & (fileMasks[file] | adjacentFileMasks[file]);
            ulong bPassedPawnMask = lowerRanks & (fileMasks[file] | adjacentFileMasks[file]);

            passedPawnMasks[Colors.WhiteSide << 6 | i] = wPassedPawnMask;
            passedPawnMasks[Colors.BlackSide << 6 | i] = bPassedPawnMask;
        }

        #endregion

        #region Init Pawn Bonusses

        passedPawnBonus[0] = new Score(0, 0);
        passedPawnBonus[1] = new Score(-8, 6);
        passedPawnBonus[2] = new Score(-7, 12);
        passedPawnBonus[3] = new Score(-8, 30);
        passedPawnBonus[4] = new Score(12, 48);
        passedPawnBonus[5] = new Score(30, 84);
        passedPawnBonus[6] = new Score(65, 142);
        passedPawnBonus[7] = new Score(0, 0);
        nonBlockedPassedPawnBonus[0] = new Score(0, 0);
        nonBlockedPassedPawnBonus[1] = new Score(-5, 4);
        nonBlockedPassedPawnBonus[2] = new Score(-12, 0);
        nonBlockedPassedPawnBonus[3] = new Score(-11, 10);
        nonBlockedPassedPawnBonus[4] = new Score(-4, 16);
        nonBlockedPassedPawnBonus[5] = new Score(-4, 24);
        nonBlockedPassedPawnBonus[6] = new Score(-5, 10);
        nonBlockedPassedPawnBonus[7] = new Score(0, 0);
        connectedPawnBonus[0] = new Score(0, 0);
        connectedPawnBonus[1] = new Score(1, -1);
        connectedPawnBonus[2] = new Score(10, 7);
        connectedPawnBonus[3] = new Score(9, 6);
        connectedPawnBonus[4] = new Score(11, 12);
        connectedPawnBonus[5] = new Score(21, 29);
        connectedPawnBonus[6] = new Score(35, 50);
        connectedPawnBonus[7] = new Score(0, 0);
        pawnStormPenalty[0] = new Score(0, 0);
        pawnStormPenalty[1] = new Score(2, -9);
        pawnStormPenalty[2] = new Score(7, -5);
        pawnStormPenalty[3] = new Score(-1, 2);
        pawnStormPenalty[4] = new Score(-10, -2);
        pawnStormPenalty[5] = new Score(-23, -10);
        pawnStormPenalty[6] = new Score(-6, -3);
        pawnStormPenalty[7] = new Score(0, 0);

        #endregion

        #region Misc Bonusses

        miscBonuses[0] = new Score(31, 56);
        miscBonuses[1] = new Score(-7, -7);
        miscBonuses[2] = new Score(-11, -22);
        miscBonuses[3] = new Score(37, 11);
        miscBonuses[4] = new Score(17, 21);
        miscBonuses[5] = new Score(31, 28);
        miscBonuses[6] = new Score(7, 6);
        miscBonuses[7] = new Score(7, 5);
        miscBonuses[8] = new Score(1, 6);
        miscBonuses[9] = new Score(1, 12);
        miscBonuses[10] = new Score(3, 10);
        miscBonuses[11] = new Score(2, 6);
        miscBonuses[12] = new Score(5, 8);
        miscBonuses[13] = new Score(1, 7);
        miscBonuses[14] = new Score(-10, -17);
        miscBonuses[15] = new Score(-43, -11);
        miscBonuses[16] = new Score(-17, 0);
        miscBonuses[17] = new Score(46, 27);
        miscBonuses[18] = new Score(45, 34);
        miscBonuses[19] = new Score(54, 44);
        miscBonuses[20] = new Score(36, 20);
        miscBonuses[21] = new Score(43, 30);
        miscBonuses[22] = new Score(35, 21);
        miscBonuses[23] = new Score(15, 32);

        #endregion
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SyncIncrementalFromBoard()
    {
        IncrementedScores[0] = default;
        IncrementedScores[1] = default;
        Phase = 0;

        int[] colors = [Colors.White, Colors.Black];
        int[] types = [Pieces.Pawn, Pieces.Knight, Pieces.Bishop, Pieces.Rook, Pieces.Queen, Pieces.King];

        foreach (int color in colors) {
            foreach (int type in types) {
                ulong bb = Board.Bitboards[color | type];
                while (bb != 0) {
                    int sq = BitOperations.TrailingZeroCount(bb);
                    bb &= bb - 1;
                    AddPiece(color | type, sq);
                }
            }
        }
    }

    #region Pawn Hash Table

    private struct PawnEntry
    {
        public ulong Key;
        public ulong PassedPawns;
        public Score White;
        public Score Black;
    }

    private const int PawnTableSize = 16384;
    private const int PawnTableMask = PawnTableSize - 1;
    private static readonly PawnEntry* pawnTable = (PawnEntry*) NativeMemory.AllocZeroed(PawnTableSize, (nuint) sizeof(PawnEntry));

    #endregion

    #region Evaluation Data

    internal static bool IsTexelTuning = false;

    #region Phase

    private static readonly int* phaseValues = (int*) NativeMemory.AllocZeroed(8, sizeof(int));
    public const int TotalPhase = 24;
    public static int Phase;

    #endregion

    #region Manhattan Distance

    private static readonly int* centerManhattanDistance = (int*) NativeMemory.AllocZeroed(64, sizeof(int));
    private static readonly int* manhattanDistance = (int*) NativeMemory.AllocZeroed(64 *64, sizeof(int));

    #endregion

    #region Masks

    private const ulong LightSquares = 0x55AA55AA55AA55AAul;
    private const ulong DarkSquares = 0xAA55AA55AA55AA55ul;

    private static readonly ulong* fileMasks = (ulong*) NativeMemory.AllocZeroed(8, sizeof(ulong));
    private static readonly ulong* adjacentFileMasks = (ulong*) NativeMemory.AllocZeroed(8, sizeof(ulong));
    private static readonly ulong* passedPawnMasks = (ulong*) NativeMemory.AllocZeroed(2 * 64, sizeof(ulong));

    #endregion

    #region Scores

    public static int MiscBonusCount = 24;
    internal static Score* miscBonuses = (Score*) NativeMemory.AllocZeroed((nuint) MiscBonusCount, (nuint) sizeof(Score));

    internal static Score bishopPairBonus           { get => miscBonuses[0]; set => miscBonuses[0] = value; }
    internal static Score isolatedPawnPenalty       { get => miscBonuses[1]; set => miscBonuses[1] = value; }
    internal static Score doubledPawnPenalty        { get => miscBonuses[2]; set => miscBonuses[2] = value; }
    internal static Score openFileRookBonus         { get => miscBonuses[3]; set => miscBonuses[3] = value; }
    internal static Score semiOpenFileRookBonus     { get => miscBonuses[4]; set => miscBonuses[4] = value; }
    internal static Score tempoBonus                { get => miscBonuses[5]; set => miscBonuses[5] = value; }
        
    internal static Score knightMobilityBonus       { get => miscBonuses[6]; set => miscBonuses[6] = value; }
    internal static Score bishopMobilityBonus       { get => miscBonuses[7]; set => miscBonuses[7] = value; }
    internal static Score rookMobilityBonus         { get => miscBonuses[8]; set => miscBonuses[8] = value; }
    internal static Score queenMobilityBonus        { get => miscBonuses[9]; set => miscBonuses[9] = value; }

    internal static Score knightAttackWeight        { get => miscBonuses[10]; set => miscBonuses[10] = value; }
    internal static Score bishopAttackWeight        { get => miscBonuses[11]; set => miscBonuses[11] = value; }
    internal static Score rookAttackWeight          { get => miscBonuses[12]; set => miscBonuses[12] = value; }
    internal static Score queenAttackWeight         { get => miscBonuses[13]; set => miscBonuses[13] = value; }

    internal static Score missingShieldPenalty      { get => miscBonuses[14]; set => miscBonuses[14] = value; }
    internal static Score kingOpenFilePenalty       { get => miscBonuses[15]; set => miscBonuses[15] = value; }
    internal static Score kingSemiOpenFilePenalty   { get => miscBonuses[16]; set => miscBonuses[16] = value; }

    internal static Score pawnThreatMinorBonus      { get => miscBonuses[17]; set => miscBonuses[17] = value; }
    internal static Score pawnThreatRookBonus       { get => miscBonuses[18]; set => miscBonuses[18] = value; }
    internal static Score pawnThreatQueenBonus      { get => miscBonuses[19]; set => miscBonuses[19] = value; }
    internal static Score minorThreatRookBonus      { get => miscBonuses[20]; set => miscBonuses[20] = value; }
    internal static Score minorThreatQueenBonus     { get => miscBonuses[21]; set => miscBonuses[21] = value; }
    internal static Score rookThreatQueenBonus      { get => miscBonuses[22]; set => miscBonuses[22] = value; }
    internal static Score hangingPieceBonus         { get => miscBonuses[23]; set => miscBonuses[23] = value; }



    public static readonly Score* IncrementedScores = (Score*) NativeMemory.AllocZeroed(2, (nuint) sizeof(Score));

    internal static Score* pieceValues = (Score*) NativeMemory.AllocZeroed(8, (nuint) sizeof(Score));
    internal static Score* pieceSquareTables = (Score*) NativeMemory.AllocZeroed(8 * 64, (nuint) sizeof(Score));

    internal static Score* passedPawnBonus = (Score*) NativeMemory.AllocZeroed(8, (nuint) sizeof(Score));
    internal static Score* nonBlockedPassedPawnBonus = (Score*) NativeMemory.AllocZeroed(8, (nuint) sizeof(Score));
    internal static Score* connectedPawnBonus = (Score*) NativeMemory.AllocZeroed(8, (nuint) sizeof(Score));
    internal static Score* pawnStormPenalty = (Score*) NativeMemory.AllocZeroed(8, (nuint) sizeof(Score));

    #endregion

    #endregion

    #region Incremental Score Updates

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void AddPiece(int piece, int pos)
    {
        Pieces.Parse(piece, out int color, out int type);

        if (color == Colors.Black) pos ^= 56;
        int side = color >> 4;

        IncrementedScores[side] += pieceValues[type];
        IncrementedScores[side] += pieceSquareTables[type << 6 | pos];
        Phase += phaseValues[type];
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void RemovePiece(int piece, int pos)
    {
        Pieces.Parse(piece, out int color, out int type);

        if (color == Colors.Black) pos ^= 56;
        int side = color >> 4;

        IncrementedScores[side] -= pieceValues[type];
        IncrementedScores[side] -= pieceSquareTables[type << 6 | pos];
        Phase -= phaseValues[type];
    }

    #endregion

    #region Evaluation

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Evaluate() => Evaluate(out _, out _);
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static int Evaluate(out Score white, out Score black)
    {
        white = IncrementedScores[Colors.WhiteSide];
        black = IncrementedScores[Colors.BlackSide];

        ApplyBishopPair(ref white, ref black);
        ApplyPawnStructure(ref white, ref black);
        ApplyRookFiles(ref white, ref black);
        ApplyMobility(ref white, ref black, out ulong wAttacks, out ulong bAttacks, out ulong wPawnAttacks, out ulong bPawnAttacks);
        ApplyThreats(ref white, ref black, wAttacks, bAttacks, wPawnAttacks, bPawnAttacks);
        ApplyKingSafety(ref white, ref black);
        ApplyTempo(ref white, ref black);

        int score = Score.Tapered(white - black);
        ApplyMopUpScore(ref score);

        return (Board.ColorToMove == Colors.White) ? score : -score;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyMopUpScore(ref int score)
    {
        ulong pawns = Board.Bitboards[Colors.White | Pieces.Pawn] | Board.Bitboards[Colors.Black | Pieces.Pawn];
        if (pawns == 0 && Math.Abs(score) > 200) {
            int wKing = BitOperations.TrailingZeroCount(Board.Bitboards[Colors.White | Pieces.King]);
            int bKing = BitOperations.TrailingZeroCount(Board.Bitboards[Colors.Black | Pieces.King]);

            bool isWhiteWinning = score > 0;
            int losingKing = isWhiteWinning ? bKing : wKing;

            int cmd = centerManhattanDistance[losingKing];
            int md = manhattanDistance[wKing << 6 | bKing];
            int mopUpScore = 5 * cmd + 2 * (14 - md);

            if (isWhiteWinning) score += mopUpScore;
            else score -= mopUpScore;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyTempo(ref Score white, ref Score black)
    {
        if (Board.ColorToMove == Colors.White) white += tempoBonus;
        else black += tempoBonus;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyBishopPair(ref Score white, ref Score black)
    {
        ulong wBishops = Board.Bitboards[Colors.White | Pieces.Bishop];
        ulong bBishops = Board.Bitboards[Colors.Black | Pieces.Bishop];

        if ((wBishops & LightSquares) != 0 && (wBishops & DarkSquares) != 0) {
            white += bishopPairBonus;
        }
        if ((bBishops & LightSquares) != 0 && (bBishops & DarkSquares) != 0) {
            black += bishopPairBonus;
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyPawnStructure(ref Score white, ref Score black)
    {
        ulong wPawns = Board.Bitboards[Colors.White | Pieces.Pawn];
        ulong bPawns = Board.Bitboards[Colors.Black | Pieces.Pawn];
        if ((wPawns | bPawns) == 0) return;

        ulong key = Board.PawnHashKey;
        ref PawnEntry entry = ref pawnTable[(int) (key & PawnTableMask)];

        Score pawnWhite;
        Score pawnBlack;
        ulong passedPawns;

        if (!IsTexelTuning && entry.Key == key) {
            pawnWhite = entry.White;
            pawnBlack = entry.Black;
            passedPawns = entry.PassedPawns;
        }
        else {
            pawnWhite = default;
            pawnBlack = default;
            passedPawns = 0ul;

            ulong wDefended = ((wPawns & ~fileMasks[0]) << 7) | ((wPawns & ~fileMasks[7]) << 9);
            ulong wPhalanx = ((wPawns & ~fileMasks[0]) >> 1) | ((wPawns & ~fileMasks[7]) << 1);
            ulong wConnected = wPawns & (wDefended | wPhalanx);

            ulong bDefended = ((bPawns & ~fileMasks[0]) >> 9) | ((bPawns & ~fileMasks[7]) >> 7);
            ulong bPhalanx  = ((bPawns & ~fileMasks[0]) >> 1) | ((bPawns & ~fileMasks[7]) << 1);
            ulong bConnected = bPawns & (bDefended | bPhalanx);

            ulong wp = wPawns;
            while (wp != 0) {
                int sq = BitOperations.TrailingZeroCount(wp);
                wp &= wp - 1;

                int file = sq & 7;
                int rank = sq >> 3;

                ulong passed = passedPawnMasks[Colors.WhiteSide << 6 | sq];
                ulong front = passed & fileMasks[file];

                // Passed pawns
                if ((bPawns & passed) == 0 && (wPawns & front) == 0) {
                    pawnWhite += passedPawnBonus[rank];
                    passedPawns |= 1ul << sq;
                }

                // Isolated pawns
                ulong adjacent = adjacentFileMasks[file];
                if ((wPawns & adjacent) == 0) {
                    pawnWhite += isolatedPawnPenalty;
                }

                // Doubled pawns
                int blockingPawns = BitOperations.PopCount(wPawns & front);
                pawnWhite += doubledPawnPenalty * blockingPawns;

                // Connected & Phalanx pawns
                if ((wConnected & (1ul << sq)) != 0) {
                    pawnWhite += connectedPawnBonus[rank];
                }
            }

            ulong bp = bPawns;
            while (bp != 0) {
                int sq = BitOperations.TrailingZeroCount(bp);
                bp &= bp - 1;

                int file = sq & 7;
                int rank = sq >> 3;
                int relRank = 7 - rank;

                // Passed Pawns
                ulong passed = passedPawnMasks[Colors.BlackSide << 6 | sq];
                ulong front = passed & fileMasks[file];

                if ((wPawns & passed) == 0 && (bPawns & front) == 0) {
                    pawnBlack += passedPawnBonus[relRank];
                    passedPawns |= 1ul << sq;
                }

                // Isolated pawns
                ulong adjacent = adjacentFileMasks[file];
                if ((bPawns & adjacent) == 0) {
                    pawnBlack += isolatedPawnPenalty;
                }

                // Doubled pawns
                int blockingPawns = BitOperations.PopCount(bPawns & front);
                pawnBlack += doubledPawnPenalty * blockingPawns;

                // Connected & Phalanx pawns
                if ((bConnected & (1ul << sq)) != 0) {
                    pawnBlack += connectedPawnBonus[relRank];
                }
            }

            entry.Key = key;
            entry.PassedPawns = passedPawns;
            entry.White = pawnWhite;
            entry.Black = pawnBlack;
        }

        white += pawnWhite;
        black += pawnBlack;

        ulong wPassed = passedPawns & wPawns;
        while (wPassed != 0) {
            int sq = BitOperations.TrailingZeroCount(wPassed);
            wPassed &= wPassed - 1;

            if ((Board.Occupied & (1ul << (sq + 8))) == 0) {
                white += nonBlockedPassedPawnBonus[sq >> 3];
            }
        }

        ulong bPassed = passedPawns & bPawns;
        while (bPassed != 0) {
            int sq = BitOperations.TrailingZeroCount(bPassed);
            bPassed &= bPassed - 1;

            if ((Board.Occupied & (1ul << (sq - 8))) == 0) {
                black += nonBlockedPassedPawnBonus[7 - (sq >> 3)];
            }
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyRookFiles(ref Score white, ref Score black)
    {
        ulong wPawns = Board.Bitboards[Colors.White | Pieces.Pawn];
        ulong bPawns = Board.Bitboards[Colors.Black | Pieces.Pawn];
        ulong allPawns = wPawns | bPawns;

        ulong wRooks = Board.Bitboards[Colors.White | Pieces.Rook];
        while (wRooks != 0) {
            int sq = BitOperations.TrailingZeroCount(wRooks);
            wRooks &= wRooks - 1;

            ulong fileMask = fileMasks[sq & 7];

            if ((allPawns & fileMask) == 0) {
                white += openFileRookBonus;
            }
            else if ((wPawns & fileMask) == 0) {
                white += semiOpenFileRookBonus;
            }
        }

        ulong bRooks = Board.Bitboards[Colors.Black | Pieces.Rook];
        while (bRooks != 0) {
            int sq = BitOperations.TrailingZeroCount(bRooks);
            bRooks &= bRooks - 1;

            ulong fileMask = fileMasks[sq & 7];

            if ((allPawns & fileMask) == 0) {
                black += openFileRookBonus;
            }
            else if ((bPawns & fileMask) == 0) {
                black += semiOpenFileRookBonus;
            }
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyMobility(
        ref Score white, 
        ref Score black, 
        out ulong wAllAttacks, 
        out ulong bAllAttacks, 
        out ulong wPawnAttacks, 
        out ulong bPawnAttacks)
    {
        ulong wPawns = Board.Bitboards[Colors.White | Pieces.Pawn];
        ulong bPawns = Board.Bitboards[Colors.Black | Pieces.Pawn];

        ulong wPieces = Board.Bitboards[Colors.White];
        ulong bPieces = Board.Bitboards[Colors.Black];

        wPawnAttacks = ((wPawns & ~fileMasks[0]) << 7) | ((wPawns & ~fileMasks[7]) << 9);
        bPawnAttacks = ((bPawns & ~fileMasks[0]) >> 9) | ((bPawns & ~fileMasks[7]) >> 7);

        ulong wSafe = ~wPieces & ~bPawnAttacks;
        ulong bSafe = ~bPieces & ~wPawnAttacks;

        ulong wMinorAttacks = 0ul;
        ulong bMinorAttacks = 0ul;
        ulong wRookAttacks = 0ul;
        ulong bRookAttacks = 0ul;
        ulong wQueenAttacks = 0ul;
        ulong bQueenAttacks = 0ul;

        // Knights
        ulong wKnights = Board.Bitboards[Colors.White | Pieces.Knight];
        while (wKnights != 0) {
            int sq = BitOperations.TrailingZeroCount(wKnights);
            wKnights &= wKnights - 1;

            ulong map = MoveGeneration.Database.KnightMap(sq);
            wMinorAttacks |= map;
            white += BitOperations.PopCount(map & wSafe) * knightMobilityBonus;
        }
        ulong bKnights = Board.Bitboards[Colors.Black | Pieces.Knight];
        while (bKnights != 0) {
            int sq = BitOperations.TrailingZeroCount(bKnights);
            bKnights &= bKnights - 1;

            ulong map = MoveGeneration.Database.KnightMap(sq);
            bMinorAttacks |= map;
            black += BitOperations.PopCount(map & bSafe) * knightMobilityBonus;
        }

        // Bishops
        ulong wBishops = Board.Bitboards[Colors.White | Pieces.Bishop];
        while (wBishops != 0) {
            int sq = BitOperations.TrailingZeroCount(wBishops);
            wBishops &= wBishops - 1;

            ulong map = MoveGeneration.Database.BishopMap(sq);
            wMinorAttacks |= map;
            white += BitOperations.PopCount(map & wSafe) * bishopMobilityBonus;
        }
        ulong bBishops = Board.Bitboards[Colors.Black | Pieces.Bishop];
        while (bBishops != 0) {
            int sq = BitOperations.TrailingZeroCount(bBishops);
            bBishops &= bBishops - 1;

            ulong map = MoveGeneration.Database.BishopMap(sq);
            bMinorAttacks |= map;
            black += BitOperations.PopCount(map & bSafe) * bishopMobilityBonus;
        }

        // Rooks
        ulong wRooks = Board.Bitboards[Colors.White | Pieces.Rook];
        while (wRooks != 0) {
            int sq = BitOperations.TrailingZeroCount(wRooks);
            wRooks &= wRooks - 1;

            ulong map = MoveGeneration.Database.RookMap(sq);
            wRookAttacks |= map;
            white += BitOperations.PopCount(map & wSafe) * rookMobilityBonus;
        }
        ulong bRooks = Board.Bitboards[Colors.Black | Pieces.Rook];
        while (bRooks != 0) {
            int sq = BitOperations.TrailingZeroCount(bRooks);
            bRooks &= bRooks - 1;

            ulong map = MoveGeneration.Database.RookMap(sq);
            bRookAttacks |= map;
            black += BitOperations.PopCount(map & bSafe) * rookMobilityBonus;
        }

        // Queens
        ulong wQueens = Board.Bitboards[Colors.White | Pieces.Queen];
        while (wQueens != 0) {
            int sq = BitOperations.TrailingZeroCount(wQueens);
            wQueens &= wQueens - 1;

            ulong map = MoveGeneration.Database.RookMap(sq) | MoveGeneration.Database.BishopMap(sq);
            wQueenAttacks |= map;
            white += BitOperations.PopCount(map & wSafe) * queenMobilityBonus;
        }
        ulong bQueens = Board.Bitboards[Colors.Black | Pieces.Queen];
        while (bQueens != 0) {
            int sq = BitOperations.TrailingZeroCount(bQueens);
            bQueens &= bQueens - 1;

            ulong map = MoveGeneration.Database.RookMap(sq) | MoveGeneration.Database.BishopMap(sq);
            bQueenAttacks |= map;
            black += BitOperations.PopCount(map & bSafe) * queenMobilityBonus;
        }

        // Score piece-type threats
        ulong bMinors = Board.Bitboards[Colors.Black | Pieces.Knight] | Board.Bitboards[Colors.Black | Pieces.Bishop];
        ulong wMinors = Board.Bitboards[Colors.White | Pieces.Knight] | Board.Bitboards[Colors.White | Pieces.Bishop];
        ulong bRookBB = Board.Bitboards[Colors.Black | Pieces.Rook];
        ulong wRookBB = Board.Bitboards[Colors.White | Pieces.Rook];
        ulong bQueenBB = Board.Bitboards[Colors.Black | Pieces.Queen];
        ulong wQueenBB = Board.Bitboards[Colors.White | Pieces.Queen];

        white += BitOperations.PopCount(wPawnAttacks & bMinors)  * pawnThreatMinorBonus;
        white += BitOperations.PopCount(wPawnAttacks & bRookBB)  * pawnThreatRookBonus;
        white += BitOperations.PopCount(wPawnAttacks & bQueenBB) * pawnThreatQueenBonus;
        white += BitOperations.PopCount(wMinorAttacks & bRookBB) * minorThreatRookBonus;
        white += BitOperations.PopCount(wMinorAttacks & bQueenBB)* minorThreatQueenBonus;
        white += BitOperations.PopCount(wRookAttacks & bQueenBB) * rookThreatQueenBonus;

        black += BitOperations.PopCount(bPawnAttacks & wMinors)  * pawnThreatMinorBonus;
        black += BitOperations.PopCount(bPawnAttacks & wRookBB)  * pawnThreatRookBonus;
        black += BitOperations.PopCount(bPawnAttacks & wQueenBB) * pawnThreatQueenBonus;
        black += BitOperations.PopCount(bMinorAttacks & wRookBB) * minorThreatRookBonus;
        black += BitOperations.PopCount(bMinorAttacks & wQueenBB)* minorThreatQueenBonus;
        black += BitOperations.PopCount(bRookAttacks & wQueenBB) * rookThreatQueenBonus;

        ulong wKingAttack = MoveGeneration.Database.KingMap(BitOperations.TrailingZeroCount(Board.Bitboards[Colors.White | Pieces.King]));
        ulong bKingAttack = MoveGeneration.Database.KingMap(BitOperations.TrailingZeroCount(Board.Bitboards[Colors.Black | Pieces.King]));

        wAllAttacks = wPawnAttacks | wMinorAttacks | wRookAttacks | wQueenAttacks | wKingAttack;
        bAllAttacks = bPawnAttacks | bMinorAttacks | bRookAttacks | bQueenAttacks | bKingAttack;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyThreats(
        ref Score white,
        ref Score black,
        ulong wAllAttacks,
        ulong bAllAttacks,
        ulong wPawnAttacks,
        ulong bPawnAttacks)
    {
        ulong bNonKing = Board.Bitboards[Colors.Black] ^ Board.Bitboards[Colors.Black | Pieces.King];
        ulong wNonKing = Board.Bitboards[Colors.White] ^ Board.Bitboards[Colors.White | Pieces.King];

        ulong bHanging = bNonKing & wAllAttacks & ~bAllAttacks;
        ulong wHanging = wNonKing & bAllAttacks & ~wAllAttacks;

        white += BitOperations.PopCount(bHanging) * hangingPieceBonus;
        black += BitOperations.PopCount(wHanging) * hangingPieceBonus;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyKingSafety(ref Score white, ref Score black)
    {
        ulong wPawns = Board.Bitboards[Colors.White | Pieces.Pawn];
        ulong bPawns = Board.Bitboards[Colors.Black | Pieces.Pawn];
        ulong allPawns = wPawns | bPawns;
        ulong occ = Board.Occupied;

        int wKingSq = BitOperations.TrailingZeroCount(Board.Bitboards[Colors.White | Pieces.King]);
        int bKingSq = BitOperations.TrailingZeroCount(Board.Bitboards[Colors.Black | Pieces.King]);

        // WHITE KING SAFETY
        if (Board.Bitboards[Colors.Black | Pieces.Queen] != 0) {
            int wKingFile = wKingSq & 7;
            int wKingRank = wKingSq >> 3;

            if (wKingRank <= 2) {
                ulong shieldSpan = fileMasks[wKingFile] | adjacentFileMasks[wKingFile];
                ulong rank1Ahead = (0xFFul << ((wKingRank + 1) << 3)) & shieldSpan;
                ulong rank2Ahead = (0xFFul << ((wKingRank + 2) << 3)) & shieldSpan;

                int closeShieldPawns = BitOperations.PopCount(wPawns & rank1Ahead);
                int farShieldPawns = BitOperations.PopCount(wPawns & rank2Ahead);
                int expectedPawns = (wKingFile == 0 || wKingFile == 7) ? 2 : 3;

                int missingShield = Math.Max(0, expectedPawns - (closeShieldPawns + farShieldPawns));
                white += missingShield * missingShieldPenalty;
            }

            for (int f = Math.Max(0, wKingFile - 1); f <= Math.Min(7, wKingFile + 1); f++) {
                ulong fMask = fileMasks[f];

                if ((allPawns & fMask) == 0) white += kingOpenFilePenalty;
                else if ((wPawns & fMask) == 0) white += kingSemiOpenFilePenalty;

                ulong stormPawns = bPawns & fMask;
                if (stormPawns != 0) {
                    int closestSq = BitOperations.TrailingZeroCount(stormPawns);
                    int enemyRelRank = 7 - (closestSq >> 3);
                    white += pawnStormPenalty[enemyRelRank];
                }
            }

            ulong wKingZone = MoveGeneration.Database.KingMap(wKingSq) | (1ul << wKingSq);
            if (wKingRank < 6) wKingZone |= wKingZone << 8;

            Score attackWeight = new(0, 0);
            int attackerCount = 0;

            ulong bKnights = Board.Bitboards[Colors.Black | Pieces.Knight];
            while (bKnights != 0) {
                int sq = BitOperations.TrailingZeroCount(bKnights);
                bKnights &= bKnights - 1;

                if ((MoveGeneration.Database.KnightMap(sq) & wKingZone) != 0) {
                    attackWeight += knightAttackWeight;
                    attackerCount++;
                }
            }
            ulong bBishops = Board.Bitboards[Colors.Black | Pieces.Bishop];
            while (bBishops != 0) {
                int sq = BitOperations.TrailingZeroCount(bBishops);
                bBishops &= bBishops - 1;

                if ((MoveGeneration.Database.BishopMap(occ, sq) & wKingZone) != 0) {
                    attackWeight += bishopAttackWeight;
                    attackerCount++;
                }
            }
            ulong bRooks = Board.Bitboards[Colors.Black | Pieces.Rook];
            while (bRooks != 0) {
                int sq = BitOperations.TrailingZeroCount(bRooks);
                bRooks &= bRooks - 1;

                if ((MoveGeneration.Database.RookMap(occ, sq) & wKingZone) != 0) {
                    attackWeight += rookAttackWeight;
                    attackerCount++;
                }            
            }
            ulong bQueens = Board.Bitboards[Colors.Black | Pieces.Queen];
            while (bQueens != 0) {
                int sq = BitOperations.TrailingZeroCount(bQueens);
                bQueens &= bQueens - 1;

                ulong qAttacks = MoveGeneration.Database.BishopMap(occ, sq) | MoveGeneration.Database.RookMap(occ, sq);
                if ((qAttacks & wKingZone) != 0) {
                    attackWeight += queenAttackWeight;
                    attackerCount++;
                }
            }

            if (attackerCount >= 2) {
                Score weight = (attackWeight * attackWeight) >> 1;
                white += new Score(Score.Tapered(-weight), 0);
            }
        }

        // BLACK KING SAFETY
        if (Board.Bitboards[Colors.White | Pieces.Queen] != 0) {
            int bKingFile = bKingSq & 7;
            int bKingRank = bKingSq >> 3;

            if (bKingRank >= 5) {
                ulong shieldSpan = fileMasks[bKingFile] | adjacentFileMasks[bKingFile];
                ulong rank1Ahead = (0xFFul << ((bKingRank - 1) << 3)) & shieldSpan;
                ulong rank2Ahead = (0xFFul << ((bKingRank - 2) << 3)) & shieldSpan;

                int closeShieldPawns = BitOperations.PopCount(bPawns & rank1Ahead);
                int farShieldPawns = BitOperations.PopCount(bPawns & rank2Ahead);
                int expectedPawns = (bKingFile == 0 || bKingFile == 7) ? 2 : 3;

                int missingShield = Math.Max(0, expectedPawns - (closeShieldPawns + farShieldPawns));
                black += missingShield * missingShieldPenalty;
            }

            for (int f = Math.Max(0, bKingFile - 1); f <= Math.Min(7, bKingFile + 1); f++) {
                ulong fMask = fileMasks[f];
                if ((allPawns & fMask) == 0) black += kingOpenFilePenalty;
                else if ((bPawns & fMask) == 0) black += kingSemiOpenFilePenalty;

                ulong stormPawns = wPawns & fMask;
                if (stormPawns != 0) {
                    int closestSq = 63 - BitOperations.LeadingZeroCount(stormPawns);
                    int enemyRelRank = closestSq >> 3;
                    black += pawnStormPenalty[enemyRelRank];
                }
            }

            ulong bKingZone = MoveGeneration.Database.KingMap(bKingSq) | (1ul << bKingSq);
            if (bKingRank > 1) bKingZone |= (bKingZone >> 8);

            Score attackWeight = new(0, 0);
            int attackerCount = 0;

            ulong wKnights = Board.Bitboards[Colors.White | Pieces.Knight];
            while (wKnights != 0) {
                int sq = BitOperations.TrailingZeroCount(wKnights);
                wKnights &= wKnights - 1;
                if ((MoveGeneration.Database.KnightMap(sq) & bKingZone) != 0) {
                    attackWeight += knightAttackWeight;
                    attackerCount++;
                }
            }
            ulong wBishops = Board.Bitboards[Colors.White | Pieces.Bishop];
            while (wBishops != 0) {
                int sq = BitOperations.TrailingZeroCount(wBishops);
                wBishops &= wBishops - 1;
                if ((MoveGeneration.Database.BishopMap(occ, sq) & bKingZone) != 0) {
                    attackWeight += bishopAttackWeight;
                    attackerCount++;
                }
            }
            ulong wRooks = Board.Bitboards[Colors.White | Pieces.Rook];
            while (wRooks != 0) {
                int sq = BitOperations.TrailingZeroCount(wRooks);
                wRooks &= wRooks - 1;
                if ((MoveGeneration.Database.RookMap(occ, sq) & bKingZone) != 0) {
                    attackWeight += rookAttackWeight;
                    attackerCount++;
                }
            }
            ulong wQueens = Board.Bitboards[Colors.White | Pieces.Queen];
            while (wQueens != 0) {
                int sq = BitOperations.TrailingZeroCount(wQueens);
                wQueens &= wQueens - 1;
                ulong qAttacks = MoveGeneration.Database.BishopMap(occ, sq) | MoveGeneration.Database.RookMap(occ, sq);
                if ((qAttacks & bKingZone) != 0) {
                    attackWeight += queenAttackWeight;
                    attackerCount++;
                }
            }

            if (attackerCount >= 2) {
                Score weight = (attackWeight * attackWeight) >> 1;
                black += new Score(Score.Tapered(-weight), 0);
            }
        }
    }

    #endregion

    #region Check for Endgames

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsEndgame() => Phase <= 10;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsAbsoluteEndgame()
    {
        ulong pawns = Board.Bitboards[Colors.White | Pieces.Pawn] | Board.Bitboards[Colors.Black | Pieces.Pawn];
        return pawns == 0 && Phase <= 10;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsPawnEndgame() => Phase == 0;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsMinorEndgame()
    {
        ulong nonMinor = Board.Bitboards[Colors.White | Pieces.Rook]
            | Board.Bitboards[Colors.Black | Pieces.Rook]
            | Board.Bitboards[Colors.White | Pieces.Queen]
            | Board.Bitboards[Colors.Black | Pieces.Queen];

        return nonMinor == 0;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsRookEndgame()
    {
        ulong nonRook = Board.Bitboards[Colors.White | Pieces.Knight]
            | Board.Bitboards[Colors.Black | Pieces.Knight]
            | Board.Bitboards[Colors.White | Pieces.Bishop]
            | Board.Bitboards[Colors.Black | Pieces.Bishop]
            | Board.Bitboards[Colors.White | Pieces.Queen]
            | Board.Bitboards[Colors.Black | Pieces.Queen];

        return nonRook == 0;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsQueenEndgame()
    {
        ulong nonQueen = Board.Bitboards[Colors.White | Pieces.Knight]
            | Board.Bitboards[Colors.Black | Pieces.Knight]
            | Board.Bitboards[Colors.White | Pieces.Bishop]
            | Board.Bitboards[Colors.Black | Pieces.Bishop]
            | Board.Bitboards[Colors.White | Pieces.Rook]
            | Board.Bitboards[Colors.Black | Pieces.Rook];

        return nonQueen == 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool HasNonPawnPieces(int color)
    {
        ulong nonPawnBitboard = Board.Bitboards[color]
            ^ Board.Bitboards[color | Pieces.King]
            ^ Board.Bitboards[color | Pieces.Pawn];
        return nonPawnBitboard != 0;
    }

    #endregion
}
