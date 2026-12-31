using Codes;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

public static unsafe class MoveGeneration
{
    public static unsafe class Database
    {
        static Database()
        {
            static ulong FindMagicNumber(int pos, int popCount, int shift, ulong[] blockers, ulong[] trueMoves)
            {
                int numOptions = 1 << popCount;
                ulong[] occupiedVerification = new ulong[numOptions];

                ulong state = 0x9E3779B97F4A7C15 + (ulong) pos;

                while (true) {
                    ulong candidate = ulong.MaxValue;
                    candidate &= Board.SplitMix64(ref state);
                    candidate &= Board.SplitMix64(ref state);
                    candidate &= Board.SplitMix64(ref state);

                    Array.Clear(occupiedVerification, 0, numOptions);
                    bool success = true;

                    for (int i = 0; i < numOptions; i++) {
                        int index = (int) ((blockers[i] * candidate) >> shift);

                        // Destructive collision check
                        if (occupiedVerification[index] != 0 && occupiedVerification[index] != trueMoves[i]) {
                            success = false;
                            break;
                        }

                        occupiedVerification[index] = trueMoves[i];
                    }

                    if (success) return candidate;
                }
            }

            int attackTblOffset = 0;

            PawnStartRanks[0] = 0x000000000000FF00;
            PawnStartRanks[1] = 0x00FF000000000000;
            PawnForward[0] = 8;
            PawnForward[1] = -8;

            #region Init Knight Moves

            (int x, int y)[] knightOffsets = [(1, 2), (2, 1), (2, -1), (1, -2), (-1, -2), (-2, -1), (-2, 1), (-1, 2)];
            for (int y = 0; y < 8; y++) {
                for (int x = 0; x < 8; x++) {
                    int pos = y * 8 + x;
                    ulong moves = 0ul;

                    foreach (var offset in knightOffsets) {
                        int newX = x + offset.x;
                        if (newX < 0 || newX > 7) continue;
                        int newY = y + offset.y;
                        if (newY < 0 || newY > 7) continue;

                        int newPos = newY * 8 + newX;
                        moves |= 1ul << newPos;
                    }

                    KnightMoves[pos] = moves;
                }
            }

            #endregion

            #region Init King Moves

            (int x, int y)[] kingOffsets = [(1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1), (1, 0)];
            for (int y = 0; y < 8; y++) {
                for (int x = 0; x < 8; x++) {
                    int pos = y * 8 + x;
                    ulong moves = 0ul;

                    foreach (var offset in kingOffsets) {
                        int newX = x + offset.x;
                        if (newX < 0 || newX > 7) continue;
                        int newY = y + offset.y;
                        if (newY < 0 || newY > 7) continue;

                        int newPos = newY * 8 + newX;
                        moves |= 1ul << newPos;
                    }

                    KingMoves[pos] = moves;
                }
            }

            #endregion

            #region Init Pawn Moves

            (int x, int y)[] wPawnOffsets = [(1, 1), (-1, 1)];
            (int x, int y)[] bPawnOffsets = [(1, -1), (-1, -1)];
            for (int y = 0; y < 8; y++) {
                for (int x = 0; x < 8; x++) {
                    int pos = y * 8 + x;
                    ulong wMoves = 0ul;
                    ulong bMoves = 0ul;

                    foreach (var offset in wPawnOffsets) {
                        int newX = x + offset.x;
                        if (newX < 0 || newX > 7) continue;
                        int newY = y + offset.y;
                        if (newY < 0 || newY > 7) continue;

                        int newPos = newY * 8 + newX;
                        wMoves |= 1ul << newPos;
                    }
                    foreach (var offset in bPawnOffsets) {
                        int newX = x + offset.x;
                        if (newX < 0 || newX > 7) continue;
                        int newY = y + offset.y;
                        if (newY < 0 || newY > 7) continue;

                        int newPos = newY * 8 + newX;
                        bMoves |= 1ul << newPos;
                    }

                    PawnCaptures[pos] = wMoves;
                    PawnCaptures[64 + pos] = bMoves;
                }
            }

            #endregion

            #region Init Rook Moves

            const ulong rank = 0x000000000000007E;
            const ulong file = 0x0001010101010100;
            (int x, int y)[] rookDirs = [(1, 0), (0, -1), (-1, 0), (0, 1)];

            for (int y = 0; y < 8; y++) {
                for (int x = 0; x < 8; x++) {
                    int pos = y * 8 + x;

                    #region Mask

                    ulong mask = 0ul;
                    mask |= rank << (y * 8);
                    mask |= file << x;
                    mask &= ~(1ul << pos);

                    #endregion

                    #region Blockers

                    int popCount = BitOperations.PopCount(mask);
                    int numOptions = 1 << popCount; // 2^popCount 

                    ulong[] blockerTbl = new ulong[numOptions];
                    ulong[] moveTbl = new ulong[numOptions];

                    for (int config = 0; config < numOptions; config++) {
                        ulong blockers = 0ul;
                        ulong temp = mask;

                        int c = 0;
                        while (temp != 0) {
                            if ((config & (1 << c++)) != 0) {
                                blockers |= 1ul << BitOperations.TrailingZeroCount(temp);
                            }
                            temp &= temp - 1;
                        }

                        blockerTbl[config] = blockers;

                        #region Get Moves

                        ulong moves = 0ul;

                        foreach (var dir in rookDirs) {
                            int newX = x;
                            int newY = y;

                            for (int i = 0; i < 8; i++) {
                                newX += dir.x;
                                if (newX < 0 || newX > 7) break;
                                newY += dir.y;
                                if (newY < 0 || newY > 7) break;

                                int newPos = newY * 8 + newX;
                                ulong bit = 1ul << newPos;

                                moves |= bit;

                                if ((blockers & bit) != 0) break;
                            }
                        }

                        moveTbl[config] = moves;

                        #endregion
                    }

                    #endregion

                    #region Write Tables

                    int shift = 64 - popCount;
                    ulong magic = FindMagicNumber(pos, popCount, shift, blockerTbl, moveTbl);

                    RookTbl[pos] = new Magic {
                        mask = mask,
                        magic = magic,
                        shift = shift,
                        offset = attackTblOffset
                    };

                    for (int i = 0; i < numOptions; i++) {
                        if (Bmi2.X64.IsSupported) {
                            ulong pextIndex = Bmi2.X64.ParallelBitExtract(blockerTbl[i], mask);
                            pextTbl[(ulong) attackTblOffset + pextIndex] = moveTbl[i];
                        }
                        else {
                            int index = (int) ((blockerTbl[i] * magic) >> shift);
                            magicTbl[attackTblOffset + index] = moveTbl[i];
                        }
                    }

                    attackTblOffset += numOptions;

                    #endregion
                }
            }

            #endregion

            #region Init Bishop Moves

            const ulong mainDiagonal = 0x8040201008040201;
            const ulong antiDiagonal = 0x0102040810204080;
            (int x, int y)[] bishopDirs = [(1, 1), (1, -1), (-1, -1), (-1, 1)];

            for (int y = 0; y < 8; y++) {
                for (int x = 0; x < 8; x++) {
                    int pos = y * 8 + x;

                    #region Mask

                    int mainShift = (y - x) * 8;
                    int antiShift = (x + y - 7) * 8;

                    ulong mask = 0ul;
                    mask |= (mainShift < 0) ? mainDiagonal >> -mainShift : mainDiagonal << mainShift;
                    mask |= (antiShift < 0) ? antiDiagonal >> -antiShift : antiDiagonal << antiShift;
                    mask &= 0x007E7E7E7E7E7E00;
                    mask &= ~(1ul << pos);

                    #endregion

                    #region Blockers

                    int popCount = BitOperations.PopCount(mask);
                    int numOptions = 1 << popCount; // 2^popCount 

                    ulong[] blockerTbl = new ulong[numOptions];
                    ulong[] moveTbl = new ulong[numOptions];

                    for (int config = 0; config < numOptions; config++) {
                        ulong blockers = 0ul;
                        ulong temp = mask;

                        int c = 0;
                        while (temp != 0) {
                            if ((config & (1 << c++)) != 0) {
                                blockers |= 1ul << BitOperations.TrailingZeroCount(temp);
                            }
                            temp &= temp - 1;
                        }

                        blockerTbl[config] = blockers;

                        #region Get Moves

                        ulong moves = 0ul;

                        foreach (var dir in bishopDirs) {
                            int newX = x;
                            int newY = y;

                            for (int i = 0; i < 8; i++) {
                                newX += dir.x;
                                if (newX < 0 || newX > 7) break;
                                newY += dir.y;
                                if (newY < 0 || newY > 7) break;

                                int newPos = newY * 8 + newX;
                                ulong bit = 1ul << newPos;

                                moves |= bit;

                                if ((blockers & bit) != 0) break;
                            }
                        }

                        moveTbl[config] = moves;

                        #endregion
                    }

                    #endregion

                    #region Write Tables

                    int shift = 64 - popCount;
                    ulong magic = FindMagicNumber(pos, popCount, shift, blockerTbl, moveTbl);

                    BishopTbl[pos] = new Magic {
                        mask = mask,
                        magic = magic,
                        shift = shift,
                        offset = attackTblOffset
                    };

                    for (int i = 0; i < numOptions; i++) {
                        if (Bmi2.X64.IsSupported) {
                            ulong pextIndex = Bmi2.X64.ParallelBitExtract(blockerTbl[i], mask);
                            pextTbl[(ulong) attackTblOffset + pextIndex] = moveTbl[i];
                        }
                        else {
                            int index = (int) ((blockerTbl[i] * magic) >> shift);
                            magicTbl[attackTblOffset + index] = moveTbl[i];
                        }
                    }

                    attackTblOffset += numOptions;

                    #endregion
                }
            }

            #endregion

            #region Init RayBetween

            for (int a = 0; a < 64; a++) {
                for (int b = 0; b < 64; b++) {
                    if (a == b) { RayBetween[a * 64 | b] = ulong.MaxValue; continue; }

                    int ax = a & 7, ay = a >> 3;
                    int bx = b & 7, by = b >> 3;

                    int dx = Math.Sign(bx - ax);
                    int dy = Math.Sign(by - ay);

                    if (dx == 0 || dy == 0 || Math.Abs(bx - ax) == Math.Abs(by - ay)) {
                        ulong ray = 0;
                        int x = ax + dx;
                        int y = ay + dy;

                        while (x != bx || y != by) {
                            ray |= 1ul << (y << 3 | x);
                            x += dx;
                            y += dy;
                        }

                        RayBetween[a * 64 | b] = ray;
                    }
                    else RayBetween[a * 64 | b] = ulong.MaxValue;
                }
            }

            #endregion
        }
        public struct Magic
        {
            public ulong mask;
            public ulong magic;
            public int shift;
            public int offset;
        }

        #region Data

        private static readonly ulong* KingMoves = (ulong*) NativeMemory.AllocZeroed(64, sizeof(ulong));
        private static readonly ulong* KnightMoves = (ulong*) NativeMemory.AllocZeroed(64, sizeof(ulong));
        private static readonly ulong* PawnCaptures = (ulong*) NativeMemory.AllocZeroed(128, sizeof(ulong));

        public static readonly ulong* PawnStartRanks = (ulong*) NativeMemory.AllocZeroed(2, sizeof(ulong));
        public static readonly int* PawnForward = (int*) NativeMemory.AllocZeroed(2, sizeof(int));

        private static readonly ulong* magicTbl = Bmi2.X64.IsSupported ? null : (ulong*) NativeMemory.AllocZeroed(102400 + 5248, sizeof(ulong));
        private static readonly ulong* pextTbl = Bmi2.X64.IsSupported ? (ulong*) NativeMemory.AllocZeroed(102400 + 5248, sizeof(ulong)) : null;

        private static readonly Magic* RookTbl = (Magic*) NativeMemory.AllocZeroed(64, (nuint) sizeof(Magic));
        private static readonly Magic* BishopTbl = (Magic*) NativeMemory.AllocZeroed(64, (nuint) sizeof(Magic));

        private static readonly ulong* RayBetween = (ulong*) NativeMemory.AllocZeroed(64 * 64, sizeof(ulong));

        #endregion

        #region Read Data

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong KingMap(int pos) => KingMoves[pos];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong KnightMap(int pos) => KnightMoves[pos];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong PawnMap(int pos, int side) => PawnCaptures[side << 6 | pos];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong BishopMap(int pos) => BishopMap(Board.Occupied, pos);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong BishopMap(ulong occ, int pos)
        {
            ref Magic tbl = ref BishopTbl[pos];

            if (Bmi2.X64.IsSupported) {
                ulong index = Bmi2.X64.ParallelBitExtract(occ, tbl.mask);
                return pextTbl[(ulong) tbl.offset + index];
            }

            occ &= tbl.mask;
            occ *= tbl.magic;
            return magicTbl[tbl.offset + (int) (occ >> tbl.shift)];
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong RookMap(int pos) => RookMap(Board.Occupied, pos);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong RookMap(ulong occ, int pos)
        {
            ref Magic tbl = ref RookTbl[pos];

            if (Bmi2.X64.IsSupported) {
                ulong index = Bmi2.X64.ParallelBitExtract(occ, tbl.mask);
                return pextTbl[(ulong) tbl.offset + index];
            }

            occ &= tbl.mask;
            occ *= tbl.magic;
            return magicTbl[tbl.offset + (int) (occ >> tbl.shift)];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong GetRayBetween(int a, int b) => RayBetween[a * 64 | b];

        #endregion
    }
    private static unsafe class GenerateLegal
    {
        private struct CheckInfo
        {
            public int CheckCount; // 0 = safe, 1 = single check, 2 = double check
            public ulong PushMask; // Squares a piece can move to
            public ulong CaptureMask; // Squares a piece can capture on
            public ulong PinnedPieces; // Bitboard of all pinned friendly pieces
            public int KingPos; // Friendly king index
        }

        private static CheckInfo info;
        private static readonly ulong* pins = (ulong*) NativeMemory.AllocZeroed(64, sizeof(ulong));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void CalculateRestrictions()
        {
            int kingPos = BitOperations.TrailingZeroCount(Board.Bitboards[Board.ColorToMove | Pieces.King]);

            info.KingPos = kingPos;
            info.PushMask = ulong.MaxValue;
            info.CaptureMask = ulong.MaxValue;
            info.CheckCount = 0;
            info.PinnedPieces = 0;
            NativeMemory.Clear(pins, 64 * sizeof(ulong));

            ulong occupied = Board.Occupied;
            ulong friendlyPieces = Board.Bitboards[Board.ColorToMove];

            ulong enemySliders = Board.Bitboards[Board.ColorToWait | Pieces.Queen];
            ulong enemyBishops = Board.Bitboards[Board.ColorToWait | Pieces.Bishop] | enemySliders;
            ulong enemyRooks = Board.Bitboards[Board.ColorToWait | Pieces.Rook] | enemySliders;

            // Sliding Checks and Pins

            ulong kingRookAttacks = Database.RookMap(occupied, kingPos);
            ulong kingBishopAttacks = Database.BishopMap(occupied, kingPos);

            ulong straightCheckers = kingRookAttacks & enemyRooks;
            ulong diagonalCheckers = kingBishopAttacks & enemyBishops;
            ulong slidersInCheck = straightCheckers | diagonalCheckers;

            ulong friendlyBlockersRaw = (kingRookAttacks | kingBishopAttacks) & friendlyPieces;
            ulong xRayOccupied = occupied ^ friendlyBlockersRaw;

            ulong kingRookXRay = Database.RookMap(xRayOccupied, kingPos);
            ulong kingBishopXRay = Database.BishopMap(xRayOccupied, kingPos);

            ulong pinnedStraightTargets = kingRookXRay & enemyRooks;
            ulong pinnedDiagonalTargets = kingBishopXRay & enemyBishops;

            ulong pinTrajectories = pinnedStraightTargets | pinnedDiagonalTargets;
            while (pinTrajectories != 0) {
                int attackerPos = BitOperations.TrailingZeroCount(pinTrajectories);
                pinTrajectories &= pinTrajectories - 1;

                ulong ray = Database.GetRayBetween(kingPos, attackerPos);
                ulong pinnedPiece = ray & friendlyPieces;

                if (pinnedPiece != 0) {
                    info.PinnedPieces |= pinnedPiece;
                    pins[BitOperations.TrailingZeroCount(pinnedPiece)] = ray | (1ul << attackerPos);
                }
            }

            if (slidersInCheck != 0) {
                info.PushMask = 0;
                info.CaptureMask = 0;

                while (slidersInCheck != 0) {
                    int attackerPos = BitOperations.TrailingZeroCount(slidersInCheck);
                    slidersInCheck &= slidersInCheck - 1;

                    info.CheckCount++;
                    ulong ray = Database.GetRayBetween(kingPos, attackerPos);
                    info.CaptureMask |= (1ul << attackerPos);
                    info.PushMask |= (ray != ulong.MaxValue) ? ray : 0;
                }
            }

            // Leaping Checks

            ulong knightChecks = Database.KnightMap(kingPos) & Board.Bitboards[Board.ColorToWait | Pieces.Knight];
            if (knightChecks != 0) {
                if (info.CheckCount == 0) {
                    info.PushMask = 0;
                    info.CaptureMask = 0;
                }
                while (knightChecks != 0) {
                    int attackerPos = BitOperations.TrailingZeroCount(knightChecks);
                    knightChecks &= knightChecks - 1;

                    info.CheckCount++;
                    info.CaptureMask |= 1ul << attackerPos;
                }
            }

            ulong pawnChecks = Database.PawnMap(kingPos, Board.SideToMove) & Board.Bitboards[Board.ColorToWait | Pieces.Pawn];
            if (pawnChecks != 0) {
                if (info.CheckCount == 0) {
                    info.PushMask = 0;
                    info.CaptureMask = 0;
                }
                while (pawnChecks != 0) {
                    int attackerPos = BitOperations.TrailingZeroCount(pawnChecks);
                    pawnChecks &= pawnChecks - 1;

                    info.CheckCount++;
                    info.CaptureMask |= (1ul << attackerPos);
                }
            }

            // Double Check Mask Resolution
            if (info.CheckCount >= 2) {
                info.PushMask = 0;
                info.CaptureMask = 0;
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsEnPassantSafe(int origin, int target, int enemyPawnSq)
        {
            ulong occupied = Board.Occupied;
            occupied &= ~(1ul << origin);
            occupied &= ~(1ul << enemyPawnSq);
            occupied |= 1ul << target;

            ulong enemySliders = Board.Bitboards[Board.ColorToWait | Pieces.Queen];
            ulong enemyRooks = Board.Bitboards[Board.ColorToWait | Pieces.Rook] | enemySliders;
            ulong enemyBishops = Board.Bitboards[Board.ColorToWait | Pieces.Bishop] | enemySliders;

            ulong rookAttacks = Database.RookMap(occupied, info.KingPos);
            if ((rookAttacks & enemyRooks) != 0) return false;

            ulong bishopAttacks = Database.BishopMap(occupied, info.KingPos);
            if ((bishopAttacks & enemyBishops) != 0) return false;

            ulong enemyKnights = Board.Bitboards[Board.ColorToWait | Pieces.Knight];
            if ((Database.KnightMap(info.KingPos) & enemyKnights) != 0) return false;

            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void GenerateMoves(bool capturesOnly, int ply)
        {
            plyOffset = ply << 8;
            moveCount = 0;

            CalculateRestrictions();

            if (info.CheckCount < 2) {
                GeneratePawnMoves(capturesOnly);
                GenerateKnightMoves(capturesOnly);
                GenerateBishopMoves(capturesOnly);
                GenerateRookMoves(capturesOnly);
            }

            GenerateKingMoves(capturesOnly);

            moveCounts[ply] = moveCount;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void GenerateKingMoves(bool capturesOnly)
        {
            ulong king = 1ul << info.KingPos;

            int origin = BitOperations.TrailingZeroCount(king);
            ulong map = Database.KingMap(origin);

            ulong occ = Board.Occupied ^ king;
            ulong enemyAttacks = AttackMap(occ, Board.ColorToWait);
            map &= ~enemyAttacks;

            ulong captures = map & Board.Bitboards[Board.ColorToWait];
            MapToMoves(origin, captures, Flags.Capture);

            if (capturesOnly) return;

            ulong quiets = map & Board.Empty;
            MapToMoves(origin, quiets, Flags.Quiet);

            // Castling
            if (Board.ColorToMove == Colors.White) {
                if ((Board.Castling & 0b0011) == 0) return;

                // Kingside castling
                if ((Board.Castling & 0b0001) != 0 && (Board.Occupied & 0x0000000000000060) == 0) {
                    ulong kingsideMask = (1ul << 4) | (1ul << 5) | (1ul << 6);
                    if ((enemyAttacks & kingsideMask) == 0) {
                        AddMove(4, 6, Flags.KingsideCastle);
                    }
                }

                // Queenside castling
                if ((Board.Castling & 0b0010) != 0 && (Board.Occupied & 0x000000000000000E) == 0) {
                    ulong queensideMask = (1ul << 4) | (1ul << 3) | (1ul << 2);
                    if ((enemyAttacks & queensideMask) == 0) {
                        AddMove(4, 2, Flags.QueensideCastle);
                    }
                }
            }
            else {
                if ((Board.Castling & 0b1100) == 0) return;

                // Kingside castling
                if ((Board.Castling & 0b0100) != 0 && (Board.Occupied & 0x6000000000000000) == 0) {
                    ulong kingsideMask = (1ul << 60) | (1ul << 61) | (1ul << 62);
                    if ((enemyAttacks & kingsideMask) == 0) {
                        AddMove(60, 62, Flags.KingsideCastle);
                    }
                }

                // Queenside castling
                if ((Board.Castling & 0b1000) != 0 && (Board.Occupied & 0x0E00000000000000) == 0) {
                    ulong queensideMask = (1ul << 60) | (1ul << 59) | (1ul << 58);
                    if ((enemyAttacks & queensideMask) == 0) {
                        AddMove(60, 58, Flags.QueensideCastle);
                    }
                }
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void GeneratePawnMoves(bool capturesOnly)
        {
            ulong pawns = Board.Bitboards[Board.ColorToMove | Pieces.Pawn];

            ulong promoRankMask = Database.PawnStartRanks[Board.SideToWait];
            ulong promoPawns = pawns & promoRankMask;
            ulong normalPawns = pawns & ~promoRankMask;

            int pawnForward = Database.PawnForward[Board.SideToMove];

            ulong enemyPieces = Board.Bitboards[Board.ColorToWait];
            ulong captureTargets = enemyPieces & info.CaptureMask;

            #region Captures

            if (Board.ColorToMove == Colors.White) {
                ulong captureLeft = ((normalPawns & 0xFEFEFEFEFEFEFEFE) << 7) & captureTargets;
                ulong captureRight = ((normalPawns & 0x7F7F7F7F7F7F7F7F) << 9) & captureTargets;

                while (captureLeft != 0) {
                    int target = BitOperations.TrailingZeroCount(captureLeft);
                    captureLeft &= captureLeft - 1;
                    int origin = target - 7;

                    if (((1ul << origin) & info.PinnedPieces) != 0 && ((1ul << target) & pins[origin]) == 0) continue;
                    AddMove(origin, target, Flags.Capture);
                }

                while (captureRight != 0) {
                    int target = BitOperations.TrailingZeroCount(captureRight);
                    captureRight &= captureRight - 1;
                    int origin = target - 9;

                    if (((1ul << origin) & info.PinnedPieces) != 0 && ((1ul << target) & pins[origin]) == 0) continue;
                    AddMove(origin, target, Flags.Capture);
                }
            }
            else {
                ulong captureLeft = ((normalPawns & 0xFEFEFEFEFEFEFEFEUL) >> 9) & captureTargets;
                ulong captureRight = ((normalPawns & 0x7F7F7F7F7F7F7F7FUL) >> 7) & captureTargets;

                while (captureLeft != 0) {
                    int target = BitOperations.TrailingZeroCount(captureLeft);
                    captureLeft &= captureLeft - 1;
                    int origin = target + 9;

                    if (((1ul << origin) & info.PinnedPieces) != 0 && ((1ul << target) & pins[origin]) == 0) continue;
                    AddMove(origin, target, Flags.Capture);
                }

                while (captureRight != 0) {
                    int target = BitOperations.TrailingZeroCount(captureRight);
                    captureRight &= captureRight - 1;
                    int origin = target + 7;

                    if (((1ul << origin) & info.PinnedPieces) != 0 && ((1ul << target) & pins[origin]) == 0) continue;
                    AddMove(origin, target, Flags.Capture);
                }
            }

            #endregion

            #region Promo Captures

            ulong tempPromo = promoPawns;
            while (tempPromo != 0) {
                int origin = BitOperations.TrailingZeroCount(tempPromo);
                tempPromo &= tempPromo - 1;

                ulong map = Database.PawnMap(origin, Board.SideToMove) & captureTargets;
                if (((1ul << origin) & info.PinnedPieces) != 0) {
                    map &= pins[origin];
                }

                while (map != 0) {
                    int target = BitOperations.TrailingZeroCount(map);
                    map &= map - 1;

                    AddMove(origin, target, Flags.KnightPromotionCapture);
                    AddMove(origin, target, Flags.BishopPromotionCapture);
                    AddMove(origin, target, Flags.RookPromotionCapture);
                    AddMove(origin, target, Flags.QueenPromotionCapture);
                }
            }

            #endregion

            #region En Passant

            if (Board.EnPassant != 64) {
                ulong candidates = Database.PawnMap(Board.EnPassant, Board.SideToWait) & pawns;
                if (candidates != 0) {
                    int enemyPawnSq = Board.EnPassant - pawnForward;
                    ulong targetMask = (1ul << Board.EnPassant) | (1ul << enemyPawnSq);

                    while (candidates != 0) {
                        int origin = BitOperations.TrailingZeroCount(candidates);
                        candidates &= candidates - 1;

                        if ((targetMask & info.CaptureMask) == 0 && info.CheckCount != 0) continue;
                        if (!IsEnPassantSafe(origin, Board.EnPassant, enemyPawnSq)) continue;

                        AddMove(origin, Board.EnPassant, Flags.EnPassant);
                    }
                }
            }

            #endregion

            if (capturesOnly) return;

            ulong rawSinglePushes = (Board.ColorToMove == Colors.White)
                ? normalPawns << 8
                : normalPawns >> 8;
            rawSinglePushes &= Board.Empty;

            ulong doublePushStartRank = Database.PawnStartRanks[Board.SideToMove];
            ulong readyToDoublePush = normalPawns & doublePushStartRank;

            ulong doublePushes = (Board.ColorToMove == Colors.White)
                ? readyToDoublePush << 16
                : readyToDoublePush >> 16;

            doublePushes &= Board.Empty & ((Board.ColorToMove == Colors.White)
                ? rawSinglePushes << 8
                : rawSinglePushes >> 8);

            ulong singlePushes = rawSinglePushes & info.PushMask;
            doublePushes &= info.PushMask;

            ulong promoPushes = (Board.ColorToMove == Colors.White)
                ? promoPawns << 8
                : promoPawns >> 8;
            promoPushes &= Board.Empty & info.PushMask;

            while (singlePushes != 0) {
                int target = BitOperations.TrailingZeroCount(singlePushes);
                singlePushes &= singlePushes - 1;
                int origin = target - pawnForward;

                if (((1ul << origin) & info.PinnedPieces) != 0 && ((1ul << target) & pins[origin]) == 0) continue;
                AddMove(origin, target, Flags.Quiet);
            }

            while (doublePushes != 0) {
                int target = BitOperations.TrailingZeroCount(doublePushes);
                doublePushes &= doublePushes - 1;
                int origin = target - (pawnForward * 2);

                if (((1ul << origin) & info.PinnedPieces) != 0 && ((1ul << target) & pins[origin]) == 0) continue;
                AddMove(origin, target, Flags.DoublePawnPush);
            }

            while (promoPushes != 0) {
                int target = BitOperations.TrailingZeroCount(promoPushes);
                promoPushes &= promoPushes - 1;
                int origin = target - pawnForward;

                if (((1ul << origin) & info.PinnedPieces) != 0 && ((1ul << target) & pins[origin]) == 0) continue;
                AddMove(origin, target, Flags.KnightPromotion);
                AddMove(origin, target, Flags.BishopPromotion);
                AddMove(origin, target, Flags.RookPromotion);
                AddMove(origin, target, Flags.QueenPromotion);
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void GenerateKnightMoves(bool capturesOnly)
        {
            ulong knights = Board.Bitboards[Board.ColorToMove | Pieces.Knight];
            knights &= ~info.PinnedPieces; // pinned knights can't move

            while (knights != 0) {
                int origin = BitOperations.TrailingZeroCount(knights);
                knights &= knights - 1;

                ulong map = Database.KnightMap(origin);

                ulong captures = map & Board.Bitboards[Board.ColorToWait] & info.CaptureMask;
                MapToMoves(origin, captures, Flags.Capture);

                if (capturesOnly) continue;

                ulong quiets = map & Board.Empty & info.PushMask;
                MapToMoves(origin, quiets, Flags.Quiet);
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void GenerateBishopMoves(bool capturesOnly)
        {
            ulong bishops = Board.Bitboards[Board.ColorToMove | Pieces.Bishop] | Board.Bitboards[Board.ColorToMove | Pieces.Queen];
            while (bishops != 0) {
                int origin = BitOperations.TrailingZeroCount(bishops);
                bishops &= bishops - 1;

                ulong map = Database.BishopMap(origin);

                if (((1ul << origin) & info.PinnedPieces) != 0) {
                    map &= pins[origin];
                }

                ulong captures = map & Board.Bitboards[Board.ColorToWait] & info.CaptureMask;
                MapToMoves(origin, captures, Flags.Capture);

                if (capturesOnly) continue;

                ulong quiets = map & Board.Empty & info.PushMask;
                MapToMoves(origin, quiets, Flags.Quiet);
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void GenerateRookMoves(bool capturesOnly)
        {
            ulong rooks = Board.Bitboards[Board.ColorToMove | Pieces.Rook] | Board.Bitboards[Board.ColorToMove | Pieces.Queen];
            while (rooks != 0) {
                int origin = BitOperations.TrailingZeroCount(rooks);
                rooks &= rooks - 1;

                ulong map = Database.RookMap(origin);

                if (((1ul << origin) & info.PinnedPieces) != 0) {
                    map &= pins[origin];
                }

                ulong captures = map & Board.Bitboards[Board.ColorToWait] & info.CaptureMask;
                MapToMoves(origin, captures, Flags.Capture);

                if (capturesOnly) continue;

                ulong quiets = map & Board.Empty & info.PushMask;
                MapToMoves(origin, quiets, Flags.Quiet);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void MapToMoves(int origin, ulong map, int flag)
        {
            while (map != 0) {
                int target = BitOperations.TrailingZeroCount(map);
                map &= map - 1;

                AddMove(origin, target, flag);
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AddMove(int origin, int target, int flag)
        {
            moves[plyOffset | moveCount++].Set(origin, target, flag);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void GenerateMoves(int ply)
        => GenerateLegal.GenerateMoves(capturesOnly: false, ply);
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void GenerateCaptures(int ply)
        => GenerateLegal.GenerateMoves(capturesOnly: true, ply);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Move* GetMoves(int ply) => &moves[ply << 8];
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetMoveCount(int ply) => moveCounts[ply];
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SetMoveCount(int ply, int moveCount) => moveCounts[ply] = moveCount;

    #region Data

    private static int plyOffset;
    private static int moveCount;

    private static readonly Move* moves = (Move*) NativeMemory.AllocZeroed(128 * 256, (nuint) sizeof(Move));
    private static readonly int* moveCounts = (int*) NativeMemory.AllocZeroed(128, sizeof(int));

    #endregion

    #region Generate Attack Map

    public static ulong AttackMap(ulong occ, int color) => AttackMap(occ, color, out _);
    public static ulong AttackMap(ulong occ, int color, out ulong pawnMap)
    {
        pawnMap = PawnAttack(color);

        ulong map = 0;
        map |= KingAttack(color);
        map |= KnightAttack(color);
        map |= BishopAttack(occ, color);
        map |= RookAttack(occ, color);

        return map | pawnMap;
    }

    private static ulong KingAttack(int color)
    {
        ulong king = Board.Bitboards[color | Pieces.King];
        int pos = BitOperations.TrailingZeroCount(king);

        return Database.KingMap(pos);
    }
    private static ulong PawnAttack(int color)
    {
        ulong map = 0;

        ulong pawns = Board.Bitboards[color | Pieces.Pawn];
        while (pawns != 0) {
            int pos = BitOperations.TrailingZeroCount(pawns);
            pawns &= pawns - 1;

            map |= Database.PawnMap(pos, color == Colors.White ? 0 : 1);
        }

        return map;
    }
    private static ulong KnightAttack(int color)
    {
        ulong map = 0;

        ulong knights = Board.Bitboards[color | Pieces.Knight];
        while (knights != 0) {
            int pos = BitOperations.TrailingZeroCount(knights);
            knights &= knights - 1;

            map |= Database.KnightMap(pos);
        }

        return map;
    }
    private static ulong BishopAttack(ulong occ, int color)
    {
        ulong map = 0;

        ulong bishop = Board.Bitboards[color | Pieces.Bishop] | Board.Bitboards[color | Pieces.Queen];
        while (bishop != 0) {
            int pos = BitOperations.TrailingZeroCount(bishop);
            bishop &= bishop - 1;

            map |= Database.BishopMap(occ, pos);
        }

        return map;
    }
    private static ulong RookAttack(ulong occ, int color)
    {
        ulong map = 0;

        ulong rooks = Board.Bitboards[color | Pieces.Rook] | Board.Bitboards[color | Pieces.Queen];
        while (rooks != 0) {
            int pos = BitOperations.TrailingZeroCount(rooks);
            rooks &= rooks - 1;

            map |= Database.RookMap(occ, pos);
        }

        return map;
    }

    #endregion

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsKingInCheck(int colorToMove)
    {
        ulong king = Board.Bitboards[colorToMove | Pieces.King];
        if (king == 0) return false; // no king to put in check

        int kingPos = BitOperations.TrailingZeroCount(king);
        int colorToWait = colorToMove ^ 0b11000;

        ulong queen = Board.Bitboards[colorToWait | Pieces.Queen];
        if ((Database.KnightMap(kingPos) & Board.Bitboards[colorToWait | Pieces.Knight]) != 0) return true;
        if ((Database.BishopMap(kingPos) & (Board.Bitboards[colorToWait | Pieces.Bishop] | queen)) != 0) return true;
        if ((Database.RookMap(kingPos) & (Board.Bitboards[colorToWait | Pieces.Rook] | queen)) != 0) return true;
        if ((Database.KingMap(kingPos) & (Board.Bitboards[colorToWait | Pieces.King])) != 0) return true;
        if ((Database.PawnMap(kingPos, colorToMove == Colors.White ? 0 : 1) & Board.Bitboards[colorToWait | Pieces.Pawn]) != 0) return true;

        return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong GetAttackers(ulong occ, int pos)
    {
        ulong wPawns =  Board.Bitboards[Colors.White | Pieces.Pawn];
        ulong bPawns =  Board.Bitboards[Colors.Black | Pieces.Pawn];
        ulong kings =   Board.Bitboards[Colors.White | Pieces.King]   | Board.Bitboards[Colors.Black | Pieces.King];
        ulong knights = Board.Bitboards[Colors.White | Pieces.Knight] | Board.Bitboards[Colors.Black | Pieces.Knight];
        ulong queens =  Board.Bitboards[Colors.White | Pieces.Queen]  | Board.Bitboards[Colors.Black | Pieces.Queen];
        ulong bishops = Board.Bitboards[Colors.White | Pieces.Bishop] | Board.Bitboards[Colors.Black | Pieces.Bishop] | queens;
        ulong rooks =   Board.Bitboards[Colors.White | Pieces.Rook]   | Board.Bitboards[Colors.Black | Pieces.Rook] | queens;

        kings &= Database.KingMap(pos);
        wPawns &= Database.PawnMap(pos, 0);
        bPawns &= Database.PawnMap(pos, 1);
        knights &= Database.KnightMap(pos);
        bishops &= Database.BishopMap(occ, pos);
        rooks &= Database.RookMap(occ, pos);

        return kings | wPawns | bPawns | knights | bishops | rooks;
    }
}
