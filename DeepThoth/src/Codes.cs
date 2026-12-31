using System.Runtime.CompilerServices;

namespace Codes
{
    public static class Colors
    {
        public const byte None = 0;
        public const byte White = 0b01_000; // 8
        public const byte Black = 0b10_000; // 16

        public const byte WhiteSide = 0;
        public const byte BlackSide = 1;
    }
    
    public static class Pieces
    {
        public const byte None   = 0b_000; // 0
        public const byte King   = 0b_001; // 1
        public const byte Pawn   = 0b_010; // 2
        // 3 is skipped, so that for promoting pieces:
        //   - the third bit is always one for promoting pieces
        //   - the lowest two bits of a piece correspond to those of the promo flags
        public const byte Knight = 0b_100; // 4 
        public const byte Bishop = 0b_101; // 5
        public const byte Rook   = 0b_110; // 6
        public const byte Queen  = 0b_111; // 7

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte GetColor(int piece) => (byte) (piece & 0b11000);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte GetType(int piece) => (byte) (piece & 0b00111);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Parse(int piece, out int color, out int type)
        {
            color = piece & 0b11_000;
            type = piece & 0b00_111;
        }
    }

    public static class Flags
    {
        public const byte Quiet                  = 0b_0000; // 0

        public const byte DoublePawnPush         = 0b_0001; // 1

        public const byte KingsideCastle         = 0b_0010; // 2
        public const byte QueensideCastle        = 0b_0011; // 3
        
        public const byte Capture                = 0b_0100; // 4
        public const byte EnPassant              = 0b_0101; // 5
                                                     
        public const byte KnightPromotion        = 0b_1000; // 8
        public const byte BishopPromotion        = 0b_1001; // 9
        public const byte RookPromotion          = 0b_1010; // 10
        public const byte QueenPromotion         = 0b_1011; // 11
                                                     
        public const byte KnightPromotionCapture = 0b_1100; // 12
        public const byte BishopPromotionCapture = 0b_1101; // 13
        public const byte RookPromotionCapture   = 0b_1110; // 14
        public const byte QueenPromotionCapture  = 0b_1111; // 15
    }

    public static class Scores
    {
        public const short mate = 30000;
        public const short draw = 0;
        public const short mateThreshold = 28000;

        public const short posInf = 32000;
        public const short negInf = -32000;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsMate(int score) => Math.Abs(score) >= mateThreshold;
    }

    public static class NodeBounds
    {
        public const int None = 0;

        public const int Upper = 1;
        public const int Lower = 2;
        public const int Exact = 3;
    }
}
