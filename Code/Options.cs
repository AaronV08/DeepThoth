public static class Options
{
    public const string EngineName = "DeepThoth 1.0";
    public const string EngineAuthor = "A. Verhoeve";

    public static bool DebugModeEnabled;

    public static int HashSize { 
        get => TranspositionTable.HashSize; 
        set => TranspositionTable.Set(value); 
    }
    public static bool Ponder;
    public static int MoveOverhead;
    public static int MultiPV;
}
