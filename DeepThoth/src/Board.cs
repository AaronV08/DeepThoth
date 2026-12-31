using Codes;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public static unsafe class Board
{
    static Board()
    {
        #region Init Hashes

        ulong state = 0x123456789ABCDEF0;

        for (int i = 0; i < 64; i++) {
            PieceSquareKeys[((Colors.White | Pieces.King) << 6) | i] = SplitMix64(ref state);
            PieceSquareKeys[((Colors.White | Pieces.Pawn) << 6) | i] = SplitMix64(ref state);
            PieceSquareKeys[((Colors.White | Pieces.Knight) << 6) | i] = SplitMix64(ref state);
            PieceSquareKeys[((Colors.White | Pieces.Bishop) << 6) | i] = SplitMix64(ref state);
            PieceSquareKeys[((Colors.White | Pieces.Rook) << 6) | i] = SplitMix64(ref state);
            PieceSquareKeys[((Colors.White | Pieces.Queen) << 6) | i] = SplitMix64(ref state);

            PieceSquareKeys[((Colors.Black | Pieces.King) << 6) | i] = SplitMix64(ref state);
            PieceSquareKeys[((Colors.Black | Pieces.Pawn) << 6) | i] = SplitMix64(ref state);
            PieceSquareKeys[((Colors.Black | Pieces.Knight) << 6) | i] = SplitMix64(ref state);
            PieceSquareKeys[((Colors.Black | Pieces.Bishop) << 6) | i] = SplitMix64(ref state);
            PieceSquareKeys[((Colors.Black | Pieces.Rook) << 6) | i] = SplitMix64(ref state);
            PieceSquareKeys[((Colors.Black | Pieces.Queen) << 6) | i] = SplitMix64(ref state);
        }
        for (int i = 0; i < 8; i++) {
            EnPassantKeys[i] = SplitMix64(ref state);
        }
        for (int i = 1; i < 16; i++) {
            CastlingKeys[i] = SplitMix64(ref state);
        }
        SideToMoveKey = SplitMix64(ref state);

        #endregion

        #region Init Castling Masks

        for (int i = 0; i < 64; i++) {
            CastlingMasks[i] = 0b1111;
        }

        CastlingMasks[4] = 0b1100;
        CastlingMasks[60] = 0b0011;

        CastlingMasks[0] = 0b1101;
        CastlingMasks[7] = 0b1110;
        CastlingMasks[56] = 0b0111;
        CastlingMasks[63] = 0b1011;

        #endregion
    }

    #region Zobrist Hashing Data

    public static readonly ulong* PieceSquareKeys = (ulong*) NativeMemory.AllocZeroed(24 * 64, sizeof(ulong));
    public static readonly ulong* EnPassantKeys = (ulong*) NativeMemory.AllocZeroed(8, sizeof(ulong));
    public static readonly ulong* CastlingKeys = (ulong*) NativeMemory.AllocZeroed(16, sizeof(ulong));
    public static readonly ulong SideToMoveKey;

    public static ulong SplitMix64(ref ulong state)
    {
        ulong z = state += 0x9e3779b97f4a7c15;
        z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9;
        z = (z ^ (z >> 27)) * 0x94d049bb133111eb;
        return z ^ (z >> 31);
    }
    private static ulong PRNG() => SplitMix64(ref prngState);
    private static ulong prngState = 0x123456789ABCDEF0;

    #endregion

    #region Forsyth-Edwards Notation (FEN)

    public static void LoadFEN(string fen)
    {
        string[] FEN = fen.Split(' ');

        ClearArrays();

        Occupied = 0;
        HashKey = 0;
        PawnHashKey = 0;

        Evaluation.IncrementedScores[0] = new Score(0, 0);
        Evaluation.IncrementedScores[1] = new Score(0, 0);
        Evaluation.Phase = 0;

        int x = 0, y = 7;
        foreach (char c in FEN[0]) {
            if (c == '/') {
                x = 0;
                y--;

                continue;
            }
            if (char.IsDigit(c)) {
                x += int.Parse(c.ToString());
                continue;
            }

            // Add piece
            byte piece = char.IsUpper(c) ? Colors.White : Colors.Black;
            piece |= char.ToUpper(c) switch {
                'K' => Pieces.King,
                'P' => Pieces.Pawn,
                'N' => Pieces.Knight,
                'B' => Pieces.Bishop,
                'R' => Pieces.Rook,
                'Q' => Pieces.Queen,
                _ => Pieces.None
            };

            int pos = (y << 3) | x;
            ulong mask = 1ul << pos;

            Bitboards[piece] |= mask;
            Bitboards[Pieces.GetColor(piece)] |= mask;
            Mailbox[pos] = piece;

            HashKey ^= PieceSquareKeys[piece << 6 | pos];
            if (Pieces.GetType(piece) == Pieces.Pawn) {
                PawnHashKey ^= PieceSquareKeys[piece << 6 | pos];
            }

            Evaluation.AddPiece(piece, pos);

            Occupied |= mask;

            x++;
        }

        // Side to move
        if (FEN[1][0] == 'w') {
            ColorToMove = Colors.White;
            ColorToWait = Colors.Black;
            SideToMove = 0;
            SideToWait = 1;
        }
        else {
            ColorToMove = Colors.Black;
            ColorToWait = Colors.White;
            SideToMove = 1;
            SideToWait = 0;

            HashKey ^= SideToMoveKey;
        }

        // Castling
        Castling = 0;
        if (FEN[2] != "-") {
            foreach (char c in FEN[2]) {
                if (c == 'K') {
                    Castling |= 0b0001;
                }
                else if (c == 'Q') {
                    Castling |= 0b0010;
                }
                else if (c == 'k') {
                    Castling |= 0b0100;
                }
                else if (c == 'q') {
                    Castling |= 0b1000;
                }
            }
        }

        HashKey ^= CastlingKeys[Castling];

        // En Passant
        string ep = FEN[3];
        if (ep.Length == 2) {
            int file = ep[0] - 'a';
            int rank = ep[1] - '1';

            EnPassant = (byte) ((rank << 3) | file);
            HashKey ^= EnPassantKeys[file];
        }
        else EnPassant = 64;

        // Clocks
        if (FEN.Length <= 4 || !int.TryParse(FEN[4], out HalfmoveClock)) HalfmoveClock = 0;
        if (FEN.Length <= 5 || !int.TryParse(FEN[5], out FullmoveCounter)) FullmoveCounter = 1;

        Age = 0;
        Ply = FullmoveCounter >> 1;

        Empty = ~Occupied;
    }
    public static void LoadStartPos()
    {
        ClearArrays();

        #region Set Bitboards

        Bitboards[Colors.White | Pieces.King]   = 0x0000000000000010;
        Bitboards[Colors.White | Pieces.Pawn]   = 0x000000000000FF00;
        Bitboards[Colors.White | Pieces.Knight] = 0x0000000000000042;
        Bitboards[Colors.White | Pieces.Bishop] = 0x0000000000000024;
        Bitboards[Colors.White | Pieces.Rook]   = 0x0000000000000081;
        Bitboards[Colors.White | Pieces.Queen]  = 0x0000000000000008;
        Bitboards[Colors.White] = 0x000000000000FFFF;

        Bitboards[Colors.Black | Pieces.King]   = 0x1000000000000000;
        Bitboards[Colors.Black | Pieces.Pawn]   = 0x00FF000000000000;
        Bitboards[Colors.Black | Pieces.Knight] = 0x4200000000000000;
        Bitboards[Colors.Black | Pieces.Bishop] = 0x2400000000000000;
        Bitboards[Colors.Black | Pieces.Rook]   = 0x8100000000000000;
        Bitboards[Colors.Black | Pieces.Queen]  = 0x0800000000000000;
        Bitboards[Colors.Black] = 0xFFFF000000000000;

        #endregion

        #region Set Mailbox

        Mailbox[00] = Colors.White | Pieces.Rook;
        Mailbox[01] = Colors.White | Pieces.Knight;
        Mailbox[02] = Colors.White | Pieces.Bishop;
        Mailbox[03] = Colors.White | Pieces.Queen;
        Mailbox[04] = Colors.White | Pieces.King;
        Mailbox[05] = Colors.White | Pieces.Bishop;
        Mailbox[06] = Colors.White | Pieces.Knight;
        Mailbox[07] = Colors.White | Pieces.Rook;
        Mailbox[08] = Colors.White | Pieces.Pawn;
        Mailbox[09] = Colors.White | Pieces.Pawn;
        Mailbox[10] = Colors.White | Pieces.Pawn;
        Mailbox[11] = Colors.White | Pieces.Pawn;
        Mailbox[12] = Colors.White | Pieces.Pawn;
        Mailbox[13] = Colors.White | Pieces.Pawn;
        Mailbox[14] = Colors.White | Pieces.Pawn;
        Mailbox[15] = Colors.White | Pieces.Pawn;

        Mailbox[48] = Colors.Black | Pieces.Pawn;
        Mailbox[49] = Colors.Black | Pieces.Pawn;
        Mailbox[50] = Colors.Black | Pieces.Pawn;
        Mailbox[51] = Colors.Black | Pieces.Pawn;
        Mailbox[52] = Colors.Black | Pieces.Pawn;
        Mailbox[53] = Colors.Black | Pieces.Pawn;
        Mailbox[54] = Colors.Black | Pieces.Pawn;
        Mailbox[55] = Colors.Black | Pieces.Pawn;
        Mailbox[56] = Colors.Black | Pieces.Rook;
        Mailbox[57] = Colors.Black | Pieces.Knight;
        Mailbox[58] = Colors.Black | Pieces.Bishop;
        Mailbox[59] = Colors.Black | Pieces.Queen;
        Mailbox[60] = Colors.Black | Pieces.King;
        Mailbox[61] = Colors.Black | Pieces.Bishop;
        Mailbox[62] = Colors.Black | Pieces.Knight;
        Mailbox[63] = Colors.Black | Pieces.Rook;

        #endregion

        Occupied = 0xFFFF00000000FFFF;
        Empty = 0x0000FFFFFFFF0000;

        HashKey = 0x3C5790044C58CDDA;
        ulong startPawnHash = 0;
        for (int sq = 8; sq < 16; sq++) startPawnHash ^= PieceSquareKeys[(Colors.White | Pieces.Pawn) << 6 | sq];
        for (int sq = 48; sq < 56; sq++) startPawnHash ^= PieceSquareKeys[(Colors.Black | Pieces.Pawn) << 6 | sq];
        PawnHashKey = startPawnHash; // could be a constant

        Castling = 0b1111;
        EnPassant = 64;

        ColorToMove = Colors.White;
        ColorToWait = Colors.Black;
        SideToMove = 0;
        SideToWait = 1;

        HalfmoveClock = 0;
        FullmoveCounter = 1;
        Age = 0;
        Ply = 0;

        Evaluation.SyncIncrementalFromBoard();
    }

    public static string GetFEN()
    {
        string FEN = "";

        // Piece placement
        int lastNumber = 0;
        for (int rank = 8; rank-- > 0;) {
            for (int file = 0; file < 8; file++) {
                int pos  = 8 * rank + file;
                int piece = Mailbox[pos];

                if (piece == Pieces.None) {
                    lastNumber++;
                    continue;
                }

                if (lastNumber != 0) {
                    FEN += lastNumber.ToString();
                    lastNumber = 0;
                }

                char p = Pieces.GetType(piece) switch {
                    Pieces.King => 'k',
                    Pieces.Pawn => 'p',
                    Pieces.Knight => 'n',
                    Pieces.Bishop => 'b',
                    Pieces.Rook => 'r',
                    Pieces.Queen => 'q',
                    _ => '.'
                };

                if (Pieces.GetColor(piece) == Colors.White)
                    p = char.ToUpper(p);

                FEN += p;
            }

            if (lastNumber != 0) {
                FEN += lastNumber.ToString();
                lastNumber = 0;
            }

            if (rank != 0) FEN += '/';
        }

        FEN += ' ';

        // Side to move
        FEN += ColorToMove == Colors.White ? 'w' : 'b';
        FEN += ' ';

        // Castling
        if (Castling == 0) FEN += '-';
        if ((Castling & 0b0001) != 0) FEN += 'K';
        if ((Castling & 0b0010) != 0) FEN += 'Q';
        if ((Castling & 0b0100) != 0) FEN += 'k';
        if ((Castling & 0b1000) != 0) FEN += 'q';
        FEN += ' ';

        // En Passant
        if (EnPassant == 64) FEN += "-";
        else {
            FEN += (char) ((EnPassant % 8) + 'a');
            FEN += (char) ((EnPassant / 8) + '1');
        }

        FEN += $" {HalfmoveClock.ToString()} {FullmoveCounter.ToString()}";

        return FEN;
    }

    public static void ClearArrays()
    {
        NativeMemory.Clear(Bitboards, 24 * sizeof(ulong));
        NativeMemory.Clear(Mailbox, 64 * sizeof(byte));
        NativeMemory.Clear(RepetitionHistory, 512 * sizeof(ulong));
    }

    #endregion

    #region Board Data

    public static readonly ulong* Bitboards = (ulong*) NativeMemory.AllocZeroed(24, sizeof(ulong));
    public static readonly byte* Mailbox = (byte*) NativeMemory.AllocZeroed(64, sizeof(byte));
    public static readonly ulong* RepetitionHistory = (ulong*) NativeMemory.AllocZeroed(2048, sizeof(ulong));

    public static ulong Occupied, Empty;

    public static byte ColorToMove, ColorToWait;
    public static byte SideToMove, SideToWait;

    public static byte Castling;
    public static byte EnPassant;

    public static int HalfmoveClock;
    public static int FullmoveCounter;
    public static int Ply,Age;

    public static ulong HashKey;
    public static ulong PawnHashKey;

    #endregion

    #region Make/Unmake

    public static readonly byte* CastlingMasks = (byte*) NativeMemory.Alloc(64, sizeof(byte));
    private static readonly Unmove* unmoveStack = (Unmove*) NativeMemory.Alloc(2048, (nuint) sizeof(Unmove));
    private static int stackCount;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ResetStackCount() => stackCount = 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MakeMoveNoReturn(Move move)
    {
        MakeMove(move);
        Age++;
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void MakeMove(Move move)
    {
        // Add to reptition table
        RepetitionHistory[Ply] = HashKey;

        // Set unmove data
        ref Unmove unmove = ref unmoveStack[stackCount];
        unmove.Set(Castling, HalfmoveClock, EnPassant);
        stackCount++;

        // Increment clocks
        if (ColorToMove == Colors.Black) FullmoveCounter++;
        HalfmoveClock++;
        Ply++;

        // Get data
        int origin = move.Origin();
        int target = move.Target();
        int flag = move.Flag();

        ulong from = 1ul << origin;
        ulong to = 1ul << target;
        ulong fromTo = from | to;

        byte movingPiece = Mailbox[origin];
        byte movingType = Pieces.GetType(movingPiece);

        // Remove captured piece
        if (move.IsCapture()) {
            HalfmoveClock = 0;

            if (flag == Flags.EnPassant) {
                int capturePos = (origin & 0b111000) | (target & 0b000111);
                int capturedPiece = ColorToWait | Pieces.Pawn;
                unmove.SetCapture((byte) capturedPiece);

                Mailbox[capturePos] = Pieces.None;

                ulong mask = 1ul << capturePos;

                Bitboards[capturedPiece] ^= mask;
                Bitboards[ColorToWait] ^= mask;

                HashKey ^= PieceSquareKeys[capturedPiece << 6 | capturePos];
                PawnHashKey ^= PieceSquareKeys[capturedPiece << 6 | capturePos];

                Evaluation.RemovePiece(capturedPiece, capturePos);
            }
            else {
                byte capturedPiece = Mailbox[target];
                unmove.SetCapture(capturedPiece);

                Bitboards[capturedPiece] ^= to;
                Bitboards[ColorToWait] ^= to;

                HashKey ^= PieceSquareKeys[capturedPiece << 6 | target];
                if (Pieces.GetType(capturedPiece) == Pieces.Pawn) 
                    PawnHashKey ^= PieceSquareKeys[capturedPiece << 6 | target];
                    
                Evaluation.RemovePiece(capturedPiece, target);
            }
        }

        // Make move
        Mailbox[target] = movingPiece;
        Mailbox[origin] = Pieces.None;

        Bitboards[movingPiece] ^= fromTo;
        Bitboards[ColorToMove] ^= fromTo;

        HashKey ^= PieceSquareKeys[movingPiece << 6 | origin];
        HashKey ^= PieceSquareKeys[movingPiece << 6 | target];

        Evaluation.RemovePiece(movingPiece, origin);
        Evaluation.AddPiece(movingPiece, target);

        // Reset en passant square
        if (EnPassant != 64) {
            HashKey ^= EnPassantKeys[EnPassant & 7];
            EnPassant = 64;
        }

        // Handle pawn flags
        if (movingType == Pieces.Pawn) {
            HalfmoveClock = 0;

            PawnHashKey ^= PieceSquareKeys[movingPiece << 6 | origin];
            PawnHashKey ^= PieceSquareKeys[movingPiece << 6 | target];

            if (flag == Flags.DoublePawnPush) {
                EnPassant = (byte) ((origin + target) / 2);
                HashKey ^= EnPassantKeys[EnPassant & 7];
            }
            else if (move.IsPromotion(out byte promoPieceType)) {
                byte promoPiece = (byte) (ColorToMove | promoPieceType);

                Mailbox[target] = promoPiece;

                Bitboards[movingPiece] ^= to;
                Bitboards[promoPiece] ^= to;

                HashKey ^= PieceSquareKeys[movingPiece << 6 | target];
                HashKey ^= PieceSquareKeys[promoPiece << 6 | target];
                PawnHashKey ^= PieceSquareKeys[movingPiece << 6 | target];

                Evaluation.RemovePiece(movingPiece, target);
                Evaluation.AddPiece(promoPiece, target);
            }
        }

        else if ((flag & 0b1110) == 0b0010) {
            int rookSource = flag == Flags.KingsideCastle ? (origin + 3) : (origin - 4);
            int rookDest = flag == Flags.KingsideCastle ? (origin + 1) : (origin - 1);

            byte rookPiece = (byte) (ColorToMove | Pieces.Rook);
            ulong rookMask = (1ul << rookSource) | (1ul << rookDest);

            Mailbox[rookSource] = Pieces.None;
            Mailbox[rookDest] = rookPiece;

            Bitboards[rookPiece] ^= rookMask;
            Bitboards[ColorToMove] ^= rookMask;

            HashKey ^= PieceSquareKeys[rookPiece << 6 | rookSource];
            HashKey ^= PieceSquareKeys[rookPiece << 6 | rookDest];

            Evaluation.RemovePiece(rookPiece, rookSource);
            Evaluation.AddPiece(rookPiece, rookDest);
        }

        // Handle castling rights
        HashKey ^= CastlingKeys[Castling];
        Castling &= CastlingMasks[origin];
        Castling &= CastlingMasks[target];
        HashKey ^= CastlingKeys[Castling];

        // Flip color
        ColorToMove ^= 0b11_000;
        ColorToWait ^= 0b11_000;
        SideToMove ^= 1;
        SideToWait ^= 1;
        HashKey ^= SideToMoveKey;

        // Full occupancy bitboard
        Occupied = Bitboards[Colors.White] | Bitboards[Colors.Black];
        Empty = ~Occupied;
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void UnmakeMove(Move move)
    {
        stackCount--;
        ref Unmove unmove = ref unmoveStack[stackCount];

        // Flip color
        ColorToMove ^= 0b11_000;
        ColorToWait ^= 0b11_000;
        SideToMove ^= 1;
        SideToWait ^= 1;
        HashKey ^= SideToMoveKey;

        // Get data
        int origin = move.Origin();
        int target = move.Target();
        int flag = move.Flag();

        ulong from = 1ul << origin;
        ulong to = 1ul << target;
        ulong fromTo = from | to;

        byte movingPiece = Mailbox[target];
        byte movingType = Pieces.GetType(movingPiece);

        // Handle promotion
        if (move.IsPromotion()) {
            // movingPiece is the promoted piece
            Evaluation.RemovePiece(movingPiece, target);

            HashKey ^= PieceSquareKeys[movingPiece << 6 | target];
            Bitboards[movingPiece] ^= to;

            byte pawnPiece = (byte) (ColorToMove | Pieces.Pawn);
            Bitboards[pawnPiece] ^= to;

            HashKey ^= PieceSquareKeys[pawnPiece << 6 | target];
            PawnHashKey ^= PieceSquareKeys[pawnPiece << 6 | target];

            Evaluation.AddPiece(pawnPiece, target);

            Mailbox[target] = pawnPiece;
            movingPiece = pawnPiece; // revert movingPiece back to pawn
            movingType = Pieces.Pawn;
        }

        // Handle castling rooks
        else if ((flag & 0b1110) == 0b0010) {
            int rookSource = flag == Flags.KingsideCastle ? (origin + 3) : (origin - 4);
            int rookDest = flag == Flags.KingsideCastle ? (origin + 1) : (origin - 1);

            byte rookPiece = (byte) (ColorToMove | Pieces.Rook);
            ulong rookMask = (1ul << rookSource) | (1ul << rookDest);

            Mailbox[rookDest] = Pieces.None;
            Mailbox[rookSource] = rookPiece;

            Bitboards[rookPiece] ^= rookMask;
            Bitboards[ColorToMove] ^= rookMask;

            HashKey ^= PieceSquareKeys[rookPiece << 6 | rookSource];
            HashKey ^= PieceSquareKeys[rookPiece << 6 | rookDest];

            Evaluation.AddPiece(rookPiece, rookSource);
            Evaluation.RemovePiece(rookPiece, rookDest);
        }

        HashKey ^= CastlingKeys[Castling];
        Castling = unmove.Castling();
        HashKey ^= CastlingKeys[Castling];

        // Handle en passant square
        if (EnPassant != 64) HashKey ^= EnPassantKeys[EnPassant & 7];
        EnPassant = unmove.EnPassant();
        if (EnPassant != 64) HashKey ^= EnPassantKeys[EnPassant & 7];

        // Unmake move
        Mailbox[target] = Pieces.None;
        Mailbox[origin] = movingPiece;

        Bitboards[movingPiece] ^= fromTo;
        Bitboards[ColorToMove] ^= fromTo;

        HashKey ^= PieceSquareKeys[movingPiece << 6 | origin];
        HashKey ^= PieceSquareKeys[movingPiece << 6 | target];
        if (movingType == Pieces.Pawn) {
            PawnHashKey ^= PieceSquareKeys[movingPiece << 6 | origin];
            PawnHashKey ^= PieceSquareKeys[movingPiece << 6 | target];
        }

        Evaluation.RemovePiece(movingPiece, target);
        Evaluation.AddPiece(movingPiece, origin);

        // Replace captured piece
        if (move.IsCapture()) {
            if (flag == Flags.EnPassant) {
                byte capturePos = (byte) ((origin & 0b111000) | (target & 0b000111));
                byte capturedPiece = unmove.CapturedPiece();

                Mailbox[capturePos] = capturedPiece;

                ulong mask = 1ul << capturePos;

                Bitboards[capturedPiece] ^= mask;
                Bitboards[ColorToWait] ^= mask;

                HashKey ^= PieceSquareKeys[capturedPiece << 6 | capturePos];
                PawnHashKey ^= PieceSquareKeys[capturedPiece << 6 | capturePos];

                Evaluation.AddPiece(capturedPiece, capturePos);
            }
            else {
                byte capturedPiece = unmove.CapturedPiece();

                Mailbox[target] = capturedPiece;

                Bitboards[capturedPiece] ^= to;
                Bitboards[ColorToWait] ^= to;

                HashKey ^= PieceSquareKeys[capturedPiece << 6 | target];
                if (Pieces.GetType(capturedPiece) == Pieces.Pawn)
                    PawnHashKey ^= PieceSquareKeys[capturedPiece << 6 | target];

                Evaluation.AddPiece(capturedPiece, target);
            }
        }

        // Decrement clocks
        if (ColorToMove == Colors.Black) FullmoveCounter--;
        HalfmoveClock = unmove.HalfmoveClock();
        Ply--;

        // Full occupancy bitboard
        Occupied = Bitboards[Colors.White] | Bitboards[Colors.Black];
        Empty = ~Occupied;

        // Remove from repetition table
        RepetitionHistory[Ply] = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MakeNullMove()
    {
        ref Unmove unmove = ref unmoveStack[stackCount++];
        unmove.Set(Castling, HalfmoveClock, EnPassant);

        RepetitionHistory[Ply] = HashKey;

        // Increment clocks
        if (ColorToMove == Colors.Black) FullmoveCounter++;
        HalfmoveClock++;
        Ply++;

        // Reset en passant square
        if (EnPassant != 64) {
            HashKey ^= EnPassantKeys[EnPassant & 7];
            EnPassant = 64;
        }

        // Flip color
        ColorToMove ^= 0b11_000;
        ColorToWait ^= 0b11_000;
        SideToMove ^= 1;
        SideToWait ^= 1;
        HashKey ^= SideToMoveKey;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void UnmakeNullMove()
    {
        ref Unmove unmove = ref unmoveStack[--stackCount];

        // Flip color
        ColorToMove ^= 0b11_000;
        ColorToWait ^= 0b11_000;
        SideToMove ^= 1;
        SideToWait ^= 1;
        HashKey ^= SideToMoveKey;

        // Handle en passant square
        if (EnPassant != 64) HashKey ^= EnPassantKeys[EnPassant & 7];
        EnPassant = unmove.EnPassant();
        if (EnPassant != 64) HashKey ^= EnPassantKeys[EnPassant & 7];

        // Decrement clocks
        if (ColorToMove == Colors.Black) FullmoveCounter--;
        HalfmoveClock = unmove.HalfmoveClock();
        Ply--;

        RepetitionHistory[Ply] = 0;
    }

    #endregion

    #region Check for Draws

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDrawByFiftyMoveRule() => HalfmoveClock >= 100;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDrawByInsufficientMaterial()
    {
        ulong pawns = Bitboards[Colors.White | Pieces.Pawn] | Bitboards[Colors.Black | Pieces.Pawn];
        if (pawns != 0) return false; 
        if (Evaluation.Phase <= 1) return true; 

        ulong kings = Bitboards[Colors.White | Pieces.King] | Bitboards[Colors.Black | Pieces.King];
        ulong bishops = Bitboards[Colors.White | Pieces.Bishop] | Bitboards[Colors.Black | Pieces.Bishop];
        if (Occupied == (kings | bishops)) {
            ulong filter = bishops & 0xAA55AA55AA55AA55ul;
            return (filter == 0) | (filter == bishops); 
        }

        return false; 
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDrawByReptition(int ply)
    {
        if (HalfmoveClock < 2) return false;

        int start = Ply - 2;
        int end = Ply - HalfmoveClock;

        int count = 0;

        for (int i = start; i >= end; i -= 2) {
            if (RepetitionHistory[i] == HashKey) {
                count++;

                if (ply > 0) return true;

                if (count == 2) return true;
            }
        }

        return false;
    }

    #endregion
}
