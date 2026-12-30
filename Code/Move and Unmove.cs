using Codes;
using System.Runtime.CompilerServices;

public unsafe struct Move
{
    public static readonly Move Nullmove = default;

    public ushort data;

    #region Set Data

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Move(int origin, int target, int flag)
    {
        data = (ushort) origin;
        data |= (ushort) (target << 6);
        data |= (ushort) (flag << 12);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(int origin, int target, int flag)
    {
        data = (ushort) origin;
        data |= (ushort) (target << 6);
        data |= (ushort) (flag << 12);
    }

    #endregion

    #region Read Data

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly byte Origin() => (byte) (data & 0b0000_000000_111111);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly byte Target() => (byte) ((data & 0b0000_111111_000000) >> 6);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly byte Flag() => (byte) (data >> 12);

    #endregion

    #region Check Flags

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool IsQuiet() => (data & 0b1100_000000_000000) == 0;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool IsCapture() => (data & 0b0100_000000_000000) != 0;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool IsPromotion() => (data & 0b1000_000000_000000) != 0;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool IsPromotion(out byte pieceType)
    {
        if (!IsPromotion()) {
            pieceType = Pieces.None;
            return false;
        }

        pieceType = (byte) (((data >> 12) & 0b0011) | 0b0100);
        return true;
    }

    #endregion

    #region Parse From/To String

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly override string ToString()
    {
        if (data == 0) return "0000"; // Null move in UCI format

        return
            $"{(char) ((data      & 0b111) + 'a')}" + // origin file
            $"{(char) ((data >> 3 & 0b111) + '1')}" + // origin rank
            $"{(char) ((data >> 6 & 0b111) + 'a')}" + // target file
            $"{(char) ((data >> 9 & 0b111) + '1')}" + // target rank
            $"{((data >> 12) & 0b1011) switch { // possible promotion
                0b1000 => 'n',
                0b1001 => 'b',
                0b1010 => 'r',
                0b1011 => 'q',
                _ => null
            }}";
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StringToMoveData(in string text, out int origin, out int target, out int flag)
    {
        origin = (byte) ((text[0] - 'a') | ((text[1] - '1') << 3));
        target = (byte) ((text[2] - 'a') | ((text[3] - '1') << 3));

        byte piece = Pieces.GetType(Board.Mailbox[origin]);
        byte capture = Board.Mailbox[target];

        if (piece == Pieces.Pawn) {
            int delta = Math.Abs(target - origin);
            bool isPromo = target >= 56 || target < 8;

            if (delta == 16) { flag = Flags.DoublePawnPush; return; }
            if (delta != 8) {
                if (capture == Pieces.None) { flag = Flags.EnPassant; return; }

                if (isPromo) {
                    flag = text[4] switch {
                        'q' => flag = Flags.QueenPromotionCapture,
                        'r' => flag = Flags.RookPromotionCapture,
                        'b' => flag = Flags.BishopPromotionCapture,
                        'n' => flag = Flags.KnightPromotionCapture,
                        _ => flag = Flags.QueenPromotionCapture
                    };

                    return;
                }
                else {
                    flag = Flags.Capture;
                    return;
                }
            }

            if (isPromo) {
                flag = text[4] switch {
                    'q' => flag = Flags.QueenPromotion,
                    'r' => flag = Flags.RookPromotion,
                    'b' => flag = Flags.BishopPromotion,
                    'n' => flag = Flags.KnightPromotion,
                    _ => flag = Flags.QueenPromotion
                };

                return;
            }

            flag = Flags.Quiet;
            return;
        }
            
        if (capture != Pieces.None) { flag = Flags.Capture; return; }

        if (piece == Pieces.King) {
            int delta = target - origin;

            if (delta == 2) { flag = Flags.KingsideCastle; return; }
            if (delta == -2) { flag = Flags.QueensideCastle; return; }
        }

        flag = Flags.Quiet;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsStringMove(string text)
    {
        if (text is null) return false; 

        int length = text.Length;
        if (length < 4 || length > 5) return false;

        uint c0 = (uint) text[0] - 'a';
        uint c1 = (uint) text[1] - '1';
        uint c2 = (uint) text[2] - 'a';
        uint c3 = (uint) text[3] - '1';

        if ((c0 | c1 | c2 | c3) >= 8) return false;

        if (length == 5) return text[4] switch {
            'q' or 'r' or 'b' or 'n' => true,
            _ => false
        };
        return true;
    }

    #endregion

    #region Comparison Operators

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(Move left, Move right) => left.data == right.data;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(Move left, Move right) => left.data != right.data;

    public override readonly bool Equals(object? obj) => obj is Move move && data == move.data;
    public override readonly int GetHashCode() => data;

    #endregion
}
public struct Unmove
{
    public static readonly Unmove Nullmove = default;

    public ushort data;
    public byte ep;

    #region Set Data

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(int castling, int halfmoveClock, int enPassant)
    {
        data = 0;
        data |= (ushort) (castling << 5);
        data |= (ushort) (halfmoveClock << 9);
        ep = (byte) enPassant;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetCapture(byte capture)
    {
        data &= 0b1111111111100000;
        data |= capture;
    }

    #endregion

    #region Read Data

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly byte CapturedPiece() => (byte) (data & 0b11111);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly byte Castling() => (byte) ((data >> 5) & 0b1111);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly byte HalfmoveClock() => (byte) (data >> 9);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly byte EnPassant() => ep;

    #endregion
}
