using Codes;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

public static unsafe class TranspositionTable
{
    #region Custom Structs

    [StructLayout(LayoutKind.Sequential, Pack = 8, Size = 16)]
    public struct Entry
    {
        public ulong key; // hash ^ data
        public ulong data;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 16, Size = 64)]
    public struct Cluster
    {
        public Entry Entry0;
        public Entry Entry1;
        public Entry Entry2;
        public Entry Entry3;
    }

    #endregion

    #region Data and Init

    private static Cluster* TT = null;
    private static ulong clusterMask;

    public static int HashSize = 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Set(int megaBytes)
    {
        if (TT != null) NativeMemory.AlignedFree(TT);
        if (megaBytes <= 0) { TT = null; return; }

        ulong bytes = (ulong) megaBytes * 1024 * 1024;
        ulong clusterCount = bytes / (ulong) sizeof(Cluster);

        clusterCount = 1ul << BitOperations.Log2(clusterCount);
        clusterMask = clusterCount - 1;

        int sizeBy = (int) (clusterCount * (ulong) sizeof(Cluster));
        HashSize = sizeBy / 1024 / 1024;

        nuint totalBytes = (nuint) (clusterCount * (ulong) sizeof(Cluster));
        TT = (Cluster*) NativeMemory.AlignedAlloc(totalBytes, 64);
        NativeMemory.Clear(TT, totalBytes);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Clear() => Clear(clusterMask + 1);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Clear(ulong count)
    {
        if (TT == null) return;
            
        NativeMemory.Clear(TT, (nuint) (count * (ulong) sizeof(Cluster)));
        HashSize = 0;
    }

    #endregion

    #region Get, Probe and Store TT

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Cluster* GetTT(ulong hash)
    {
        if (TT == null) return null;

        var ptr = TT + (hash & clusterMask);
        PrefetchTT(ptr);
        return ptr;
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static bool Probe(Cluster* ptr, ulong hash, out Move move, out int score, out int depth, out int bound)
    {
        if (TT == null || ptr == null) { move = default; score = 0; depth = 0; bound = 0; return false; }
        Entry* entries = (Entry*) ptr;

        ulong k0 = Volatile.Read(ref entries[0].key);
        ulong d0 = Volatile.Read(ref entries[0].data);
        if ((k0 ^ d0) == hash && UnpackEntry(d0, out move, out score, out depth, out bound)) return true;

        ulong k1 = Volatile.Read(ref entries[1].key);
        ulong d1 = Volatile.Read(ref entries[1].data);
        if ((k1 ^ d1) == hash && UnpackEntry(d1, out move, out score, out depth, out bound)) return true;

        ulong k2 = Volatile.Read(ref entries[2].key);
        ulong d2 = Volatile.Read(ref entries[2].data);
        if ((k2 ^ d2) == hash && UnpackEntry(d2, out move, out score, out depth, out bound)) return true;

        ulong k3 = Volatile.Read(ref entries[3].key);
        ulong d3 = Volatile.Read(ref entries[3].data);
        if ((k3 ^ d3) == hash && UnpackEntry(d3, out move, out score, out depth, out bound)) return true;

        move = default; score = 0; depth = 0; bound = 0;
        return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void Store(Cluster* ptr, ulong hash, Move bestMove, int score, int depth, int bound, int age)
    {
        if (TT == null || ptr == null) return;
        Entry* entries = (Entry*) ptr;

        ulong k0 = Volatile.Read(ref entries[0].key);
        ulong d0 = Volatile.Read(ref entries[0].data);

        ulong k1 = Volatile.Read(ref entries[1].key);
        ulong d1 = Volatile.Read(ref entries[1].data);

        ulong k2 = Volatile.Read(ref entries[2].key);
        ulong d2 = Volatile.Read(ref entries[2].data);

        ulong k3 = Volatile.Read(ref entries[3].key);
        ulong d3 = Volatile.Read(ref entries[3].data);

        // Reconstruct keys
        ulong r0 = k0 ^ d0;
        ulong r1 = k1 ^ d1;
        ulong r2 = k2 ^ d2;
        ulong r3 = k3 ^ d3;

        // Replace existing entry
        if (r0 == hash) { UpdateExistingEntry(&entries[0], hash, d0, bestMove, score, depth, bound, age); return; }
        if (r1 == hash) { UpdateExistingEntry(&entries[1], hash, d1, bestMove, score, depth, bound, age); return; }
        if (r2 == hash) { UpdateExistingEntry(&entries[2], hash, d2, bestMove, score, depth, bound, age); return; }
        if (r3 == hash) { UpdateExistingEntry(&entries[3], hash, d3, bestMove, score, depth, bound, age); return; }

        // Write to empty slot
        if (((byte) (d0 >> 40)) == NodeBounds.None) { WriteEntry(&entries[0], hash, bestMove, score, depth, bound, age); return; }
        if (((byte) (d1 >> 40)) == NodeBounds.None) { WriteEntry(&entries[1], hash, bestMove, score, depth, bound, age); return; }
        if (((byte) (d2 >> 40)) == NodeBounds.None) { WriteEntry(&entries[2], hash, bestMove, score, depth, bound, age); return; }
        if (((byte) (d3 >> 40)) == NodeBounds.None) { WriteEntry(&entries[3], hash, bestMove, score, depth, bound, age); return; }

        // Replace by depth
        int highestScore = GetReplaceScore(d0, age);
        int worstIndex = 0;

        int s = GetReplaceScore(d1, age);
        if (s > highestScore) { highestScore = s; worstIndex = 1; }

        s = GetReplaceScore(d2, age);
        if (s > highestScore) { highestScore = s; worstIndex = 2; }

        s = GetReplaceScore(d3, age);
        if (s > highestScore) { highestScore = s; worstIndex = 3; }

        WriteEntry(&entries[worstIndex], hash, bestMove, score, depth, bound, age);
        return;
    }

    #endregion

    #region Helper functions

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PrefetchTT(void* ptr)
    {
        if (Sse.IsSupported) {
            Sse.Prefetch0(ptr);
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool UnpackEntry(ulong data, out Move move, out int score, out int depth, out int bound)
    {
        byte b = (byte) (data >> 40);
        if (b != 0) {
            bound = b;
            ushort rawMove = (ushort) data;
            move = Unsafe.As<ushort, Move>(ref rawMove);
            score = (short) (data >> 16);
            depth = (byte) (data >> 32);
            return true;
        }

        move = default; score = 0; depth = 0; bound = 0;
        return false;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void UpdateExistingEntry(Entry* entry, ulong hash, ulong metadata, Move bestMove, int score, int depth, int bound, int age)
    {
        ushort oldMove = (ushort) metadata;
        short oldScore = (short) (metadata >> 16);
        byte oldDepth = (byte) (metadata >> 32);
        byte oldBound = (byte) (metadata >> 40);

        ushort newMoveVal = Unsafe.As<Move, ushort>(ref bestMove);
        if (newMoveVal != 0) {
            if (oldMove == 0 || depth >= oldDepth) {
                oldMove = newMoveVal;
            }
        }

        if (depth >= oldDepth || (oldBound != NodeBounds.Exact && bound == NodeBounds.Exact)) {
            oldScore = (short) score;
            oldDepth = (byte) depth;
            oldBound = (byte) bound;
        }

        ulong data = (ulong) oldMove
            | (((ulong) oldScore & 0xFFFF) << 16)
            | ((ulong) oldDepth << 32)
            | ((ulong) oldBound << 40)
            | ((ulong) (byte) age << 48);

        ulong key = hash ^ data;
        Volatile.Write(ref entry->data, data);
        Volatile.Write(ref entry->key, key);

    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteEntry(Entry* entry, ulong hash, Move bestMove, int score, int depth, int bound, int age)
    {
        uint highPacked = ((uint) (ushort) score)
                        | ((uint) (byte) depth << 16)
                        | ((uint) (byte) bound << 24);

        ulong data = Unsafe.As<Move, ushort>(ref bestMove)
                        | ((ulong) highPacked << 16)
                        | ((ulong) (byte) age << 48);

        ulong key = hash ^ data;
        Volatile.Write(ref entry->data, data);
        Volatile.Write(ref entry->key, key);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetReplaceScore(ulong data, int age)
    {
        int entryDepth = (byte) (data >> 32);
        int entryAge = (byte) (data >> 48);

        int ageDiff = (age - entryAge) & 0xFF;
        return (ageDiff << 2) - entryDepth;
    }

    #endregion

    #region (De-)Compress Scores

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int CompressScore(int score, int ply)
    {
        if (score > Scores.mateThreshold) return score + ply;
        if (score < -Scores.mateThreshold) return score - ply;
        return score;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int DecompressScore(int score, int ply)
    {
        if (score > Scores.mateThreshold) return score - ply;
        if (score < -Scores.mateThreshold) return score + ply;
        return score;
    }

    #endregion

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetHashfull()
    {
        if (TT == null) return 1000;

        int upperLimit = (int) Math.Min(1000, clusterMask + 1);
        int occupiedBuckets = 0;

        for (int i = 0; i < upperLimit; i++) {
            Cluster* cluster = &TT[i];

            if (cluster->Entry0.data != 0) occupiedBuckets++;
            if (cluster->Entry1.data != 0) occupiedBuckets++;
            if (cluster->Entry2.data != 0) occupiedBuckets++;
            if (cluster->Entry3.data != 0) occupiedBuckets++;
        }

        return (occupiedBuckets * 1000) / (upperLimit * 4);
    }
}
