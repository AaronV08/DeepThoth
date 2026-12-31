using System.Globalization;
using System.Text;
using Codes;

public static unsafe class TexelTuning
{
    private struct Position
    {
        public string Fen;
        public double Result;
    }
    private readonly struct FeatureEntry(int index, float coeff)
    {
        public readonly int Index = index;
        public readonly float Coeff = coeff;
    }
    private struct TrainingSample
    {
        public FeatureEntry[] Features;
        public float BaseEval;
        public float Result;
    }
    private readonly struct TunableParam(int* ptr, bool frozen = false)
    {
        public readonly int* Ptr = ptr;
        public readonly int Prior = *ptr;
        public readonly bool Frozen = frozen;

        public int Get() => *Ptr;
        public void Set(int value) => *Ptr = value;
    }

    public static void Run(string epdFilePath, int maxPositions = 8_000_000)
    {
        Evaluation.IsTexelTuning = true;

        Console.WriteLine($"[1/5] Loading Dataset from {epdFilePath}...");
        var (trainRaw, valRaw) = LoadDataset(epdFilePath, maxPositions, valSplit: 0.05);
        Console.WriteLine($"      Loaded {trainRaw.Length:N0} train and {valRaw.Length:N0} validation positions.");

        List<TunableParam> parameters = CollectParameters();
        Console.WriteLine($"[2/5] Collected {parameters.Count} asymmetric scalar weights.");

        Console.WriteLine("[3/5] Fitting sigmoid scaling constant K...");
        double k = FindOptimalK(trainRaw);
        Console.WriteLine($"      Optimal K = {k:F4}");

        Console.WriteLine("[4/5] Extracting sparse evaluation features (one-time pass)...");
        bool[] isNonLinear = DetectNonLinearParameters(trainRaw, parameters);
        TrainingSample[] trainSamples = ExtractSamples(trainRaw, parameters, isNonLinear);
        TrainingSample[] valSamples = ExtractSamples(valRaw, parameters, isNonLinear);

        Console.WriteLine("[5/5] Starting parallel Adam optimization...");
        TrainAdam(trainSamples, valSamples, parameters, isNonLinear, k);

        // If any parameters were non-linear (e.g., squared king-attack danger), polish them directly
        if (isNonLinear.Any(x => x)) {
            Console.WriteLine("[Bonus] Polishing non-linear parameters via direct Coordinate Descent...");
            PolishNonLinearParameters(trainRaw, valRaw, parameters, isNonLinear, k);
        }

        PrintTunedCode("// Final Tuned Result");

        Evaluation.IsTexelTuning = false;
    }

    private static (Position[] train, Position[] val) LoadDataset(
        string filePath, int maxPositions, double valSplit)
    {
        var reservoir = new List<Position>(Math.Min(maxPositions, 7_500_000));
        var rng = new Random(1337);
        long seen = 0;

        foreach (string line in File.ReadLines(filePath)) {
            if (string.IsNullOrWhiteSpace(line)) continue;

            int openBracket = line.IndexOf('[');
            int closeBracket = line.IndexOf(']');
            if (openBracket < 0 || closeBracket <= openBracket) continue;

            string fen = line[..openBracket].Trim();
            string resultText = line[(openBracket + 1)..closeBracket];

            if (!double.TryParse(resultText, NumberStyles.Float, CultureInfo.InvariantCulture, out double result))
                continue;

            var pos = new Position { Fen = fen, Result = result };
            seen++;

            if (reservoir.Count < maxPositions) {
                reservoir.Add(pos);
            }
            else {
                long j = rng.NextInt64(seen);
                if (j < maxPositions)
                    reservoir[(int) j] = pos;
            }
        }

        for (int i = reservoir.Count - 1; i > 0; i--) {
            int j = rng.Next(i + 1);
            (reservoir[i], reservoir[j]) = (reservoir[j], reservoir[i]);
        }

        int valCount = (int)(reservoir.Count * valSplit);
        return (reservoir.Skip(valCount).ToArray(), reservoir.Take(valCount).ToArray());
    }

    private static double Sigmoid(double scoreWhitePerspective, double k)
    {
        return 1.0 / (1.0 + Math.Pow(10.0, -k * scoreWhitePerspective / 400.0));
    }

    private static int EvaluateWhitePerspective()
    {
        //Evaluation.SyncIncrementalFromBoard();
        int eval = Evaluation.Evaluate();
        return Board.ColorToMove == Colors.Black ? -eval : eval;
    }

    private static double FindOptimalK(Position[] trainSet)
    {
        int sampleSize = Math.Min(trainSet.Length, 100_000);
        int[] evals = new int[sampleSize];
        double[] results = new double[sampleSize];

        for (int i = 0; i < sampleSize; i++) {
            Board.LoadFEN(trainSet[i].Fen);
            evals[i] = EvaluateWhitePerspective();
            results[i] = trainSet[i].Result;
        }

        double low = 0.1, high = 4.0;
        double bestK = 1.0;
        double bestLoss = double.MaxValue;

        for (double step = 0.1; step >= 0.001; step *= 0.1) {
            for (double k = low; k <= high; k += step) {
                double totalSqErr = 0.0;
                for (int i = 0; i < sampleSize; i++) {
                    double diff = results[i] - Sigmoid(evals[i], k);
                    totalSqErr += diff * diff;
                }
                double loss = totalSqErr / sampleSize;
                if (loss < bestLoss) {
                    bestLoss = loss;
                    bestK = k;
                }
            }

            low = Math.Max(0.05, bestK - step * 2);
            high = bestK + step * 2;
        }

        return bestK;
    }

    private static bool[] DetectNonLinearParameters(Position[] rawData, List<TunableParam> parameters)
    {
        int numParams = parameters.Count;
        bool[] isNonLinear = new bool[numParams];
        int[] savedPriors = new int[numParams];
        int[] testPriors = new int[numParams];

        for (int p = 0; p < numParams; p++) {
            savedPriors[p] = parameters[p].Get();
            testPriors[p] = savedPriors[p] != 0 ? savedPriors[p] : 20;
        }

        int probeCount = Math.Min(rawData.Length, 250);
        for (int i = 0; i < probeCount; i++) {
            Board.LoadFEN(rawData[i].Fen);

            // Restore priors to measure full eval
            for (int p = 0; p < numParams; p++) parameters[p].Set(testPriors[p]);
            int fullEval = EvaluateWhitePerspective();

            // Zero out linear candidates and measure each parameter's isolated contribution
            for (int p = 0; p < numParams; p++) parameters[p].Set(0);
            int zeroEval = EvaluateWhitePerspective();

            double reconstructed = zeroEval;
            for (int p = 0; p < numParams; p++) {
                parameters[p].Set(1000);
                int probeEval = EvaluateWhitePerspective();
                parameters[p].Set(0);

                double coeff = (probeEval - zeroEval) / 1000.0;
                reconstructed += coeff * testPriors[p];
            }

            // If reconstructed != fullEval on this position, check which parameter caused the non-linearity
            if (Math.Abs(reconstructed - fullEval) > 2.0) {
                for (int p = 0; p < numParams; p++) {
                    if (isNonLinear[p]) continue;

                    for (int q = 0; q < numParams; q++) parameters[q].Set(testPriors[q]);
                    int withParam = EvaluateWhitePerspective();
                    parameters[p].Set(0);
                    int withoutParam = EvaluateWhitePerspective();

                    double marginal = withParam - withoutParam;

                    for (int q = 0; q < numParams; q++) parameters[q].Set(0);
                    int baseZero = EvaluateWhitePerspective();
                    parameters[p].Set(testPriors[p]);
                    int isolated = EvaluateWhitePerspective() - baseZero;

                    if (Math.Abs(marginal - isolated) > 2.0) {
                        isNonLinear[p] = true;
                    }
                }
            }
        }

        // Restore original priors
        for (int p = 0; p < numParams; p++) parameters[p].Set(savedPriors[p]);

        int nlCount = isNonLinear.Count(x => x);
        if (nlCount > 0) {
            Console.WriteLine($"      Detected {nlCount} non-linear parameter(s) (will freeze in Adam & polish separately).");
        }

        return isNonLinear;
    }
        
    private static TrainingSample[] ExtractSamples(
        Position[] rawData, List<TunableParam> parameters, bool[] isNonLinear)
    {
        int numParams = parameters.Count;
        int[] savedWeights = new int[numParams];
        for (int p = 0; p < numParams; p++) savedWeights[p] = parameters[p].Get();

        // Map pointers of pieceValues and pieceSquareTables directly to parameter indices
        var ptrToIndex = new Dictionary<nint, int>(numParams);
        for (int p = 0; p < numParams; p++) {
            ptrToIndex[(nint) parameters[p].Ptr] = p;
        }

        // First 746 parameters are pieceValues + pieceSquareTables (exact linear in piece counts!)
        const int pstParamCutoff = 10 + (48 + 64 * 5) * 2; // 746

        TrainingSample[] samples = new TrainingSample[rawData.Length];
        var featBuffer = new List<FeatureEntry>(64);
        var coeffAccum = new Dictionary<int, float>(64);

        int[] colors = [Colors.White, Colors.Black];
        int[] types = [Pieces.Pawn, Pieces.Knight, Pieces.Bishop, Pieces.Rook, Pieces.Queen, Pieces.King];

        for (int i = 0; i < rawData.Length; i++) {
            Board.LoadFEN(rawData[i].Fen);

            for (int p = 0; p < numParams; p++) {
                parameters[p].Set((isNonLinear[p] || parameters[p].Frozen) ? savedWeights[p] : 0);
            }

            // 1. Evaluate non-linear base (king attack danger)
            int baseEval = EvaluateWhitePerspective();
            featBuffer.Clear();
            coeffAccum.Clear();

            // 2. Exact direct extraction of PieceValues + PSTs from Bitboards (0 Evaluate() calls!)
            int phase = Math.Clamp(Evaluation.Phase, 0, Evaluation.TotalPhase);
            float mgScale = (float) phase / Evaluation.TotalPhase;
            float egScale = (float) (Evaluation.TotalPhase - phase) / Evaluation.TotalPhase;

            foreach (int color in colors) {
                float sign = (color == Colors.White) ? 1.0f : -1.0f;
                foreach (int type in types) {
                    ulong bb = Board.Bitboards[color | type];
                    while (bb != 0) {
                        int sq = System.Numerics.BitOperations.TrailingZeroCount(bb);
                        bb &= bb - 1;
                        int relSq = (color == Colors.Black) ? (sq ^ 56) : sq;

                        if (type != Pieces.King) {
                            int* pvMg = (int*) &Evaluation.pieceValues[type];
                            if (ptrToIndex.TryGetValue((nint) pvMg, out int idxMg) && !parameters[idxMg].Frozen)
                                coeffAccum[idxMg] = coeffAccum.GetValueOrDefault(idxMg) + sign * mgScale;
                            if (ptrToIndex.TryGetValue((nint) (pvMg + 1), out int idxEg) && !parameters[idxEg].Frozen)
                                coeffAccum[idxEg] = coeffAccum.GetValueOrDefault(idxEg) + sign * egScale;
                        }

                        int* pstMg = (int*) &Evaluation.pieceSquareTables[(type << 6) | relSq];
                        if (ptrToIndex.TryGetValue((nint) pstMg, out int pstIdxMg))
                            coeffAccum[pstIdxMg] = coeffAccum.GetValueOrDefault(pstIdxMg) + sign * mgScale;
                        if (ptrToIndex.TryGetValue((nint) (pstMg + 1), out int pstIdxEg))
                            coeffAccum[pstIdxEg] = coeffAccum.GetValueOrDefault(pstIdxEg) + sign * egScale;
                    }
                }
            }

            foreach (var kvp in coeffAccum) {
                if (kvp.Value != 0f) featBuffer.Add(new FeatureEntry(kvp.Key, kvp.Value));
            }

            // 3. Probe only the remaining ~88 non-PST parameters
            for (int p = pstParamCutoff; p < numParams; p++) {
                if (isNonLinear[p]) continue;
                if (parameters[p].Frozen) continue;

                parameters[p].Set(1000);
                int probeEval = EvaluateWhitePerspective();
                parameters[p].Set(0);

                int diff = probeEval - baseEval;
                if (diff != 0) {
                    featBuffer.Add(new FeatureEntry(p, diff / 1000.0f));
                }
            }

            samples[i] = new TrainingSample {
                Features = featBuffer.ToArray(),
                BaseEval = baseEval,
                Result = (float) rawData[i].Result
            };

            if ((i + 1) % 500_000 == 0) {
                Console.WriteLine($"      Extracted {i + 1:N0} / {rawData.Length:N0} positions...");
            }
        }

        for (int p = 0; p < numParams; p++) parameters[p].Set(savedWeights[p]);
        return samples;
    }

    private static double EvaluateFastLoss(TrainingSample[] samples, double[] weights, double scale)
    {
        int numThreads = Environment.ProcessorCount;
        double totalLoss = 0.0;
        object lockObj = new();

        Parallel.For(0, numThreads, threadId => {
            int start = (int)((long)threadId * samples.Length / numThreads);
            int end = (int)((long)(threadId + 1) * samples.Length / numThreads);
            double localLoss = 0.0;

            for (int i = start; i < end; i++) {
                ref readonly TrainingSample sample = ref samples[i];
                double eval = sample.BaseEval;

                FeatureEntry[] feats = sample.Features;
                for (int f = 0; f < feats.Length; f++) {
                    eval += feats[f].Coeff * weights[feats[f].Index];
                }

                double sig = 1.0 / (1.0 + Math.Exp(-scale * eval));
                double err = sig - sample.Result;
                localLoss += err * err;
            }

            lock (lockObj) totalLoss += localLoss;
        });

        return totalLoss / samples.Length;
    }

    private static void TrainAdam(
        TrainingSample[] trainSet,
        TrainingSample[] valSet,
        List<TunableParam> parameters,
        bool[] isNonLinear,
        double k)
    {
        int numParams = parameters.Count;
        double[] weights = new double[numParams];
        double[] priors = new double[numParams];
        double[] m = new double[numParams];
        double[] v = new double[numParams];

        for (int i = 0; i < numParams; i++) {
            weights[i] = parameters[i].Get();
            priors[i] = parameters[i].Prior;
        }

        const int maxEpochs = 300;
        const double lr = 1.5;
        const double beta1 = 0.9;
        const double beta2 = 0.999;
        const double eps = 1e-8;
        const double l2Lambda = 5e-8;
        double scale = k * Math.Log(10.0) / 400.0;

        int numThreads = Environment.ProcessorCount;
        double[][] threadGrads = new double[numThreads][];
        for (int t = 0; t < numThreads; t++) threadGrads[t] = new double[numParams];

        double bestValLoss = EvaluateFastLoss(valSet, weights, scale);
        Console.WriteLine($"Initial Val Loss: {bestValLoss:F7}");

        int epochsWithoutImprovement = 0;

        for (int epoch = 1; epoch <= maxEpochs; epoch++) {
            for (int t = 0; t < numThreads; t++) Array.Clear(threadGrads[t]);

            double trainLossSum = 0.0;
            object lockObj = new();

            Parallel.For(0, numThreads, threadId => {
                int start = (int)((long)threadId * trainSet.Length / numThreads);
                int end = (int)((long)(threadId + 1) * trainSet.Length / numThreads);
                double[] localGrad = threadGrads[threadId];
                double localLoss = 0.0;

                for (int i = start; i < end; i++) {
                    ref readonly TrainingSample sample = ref trainSet[i];
                    double eval = sample.BaseEval;

                    FeatureEntry[] feats = sample.Features;
                    for (int f = 0; f < feats.Length; f++) {
                        eval += feats[f].Coeff * weights[feats[f].Index];
                    }

                    double sig = 1.0 / (1.0 + Math.Exp(-scale * eval));
                    double err = sig - sample.Result;
                    localLoss += err * err;

                    double dEval = 2.0 * err * sig * (1.0 - sig) * scale;
                    for (int f = 0; f < feats.Length; f++) {
                        localGrad[feats[f].Index] += dEval * feats[f].Coeff;
                    }
                }

                lock (lockObj) trainLossSum += localLoss;
            });

            double b1Corr = 1.0 - Math.Pow(beta1, epoch);
            double b2Corr = 1.0 - Math.Pow(beta2, epoch);

            for (int p = 0; p < numParams; p++) {
                if (parameters[p].Frozen || isNonLinear[p]) continue;

                double grad = 0.0;
                for (int t = 0; t < numThreads; t++) grad += threadGrads[t][p];
                grad = (grad / trainSet.Length) + 2.0 * l2Lambda * (weights[p] - priors[p]);

                m[p] = beta1 * m[p] + (1.0 - beta1) * grad;
                v[p] = beta2 * v[p] + (1.0 - beta2) * grad * grad;

                double mHat = m[p] / b1Corr;
                double vHat = v[p] / b2Corr;
                weights[p] -= lr * mHat / (Math.Sqrt(vHat) + eps);
            }

            if (epoch % 10 == 0) {
                double trainLoss = trainLossSum / trainSet.Length;
                double valLoss = EvaluateFastLoss(valSet, weights, scale);
                Console.WriteLine($"Epoch {epoch,3} | Train Loss: {trainLoss:F7} | Val Loss: {valLoss:F7}");

                if (valLoss < bestValLoss - 1e-8) {
                    bestValLoss = valLoss;
                    epochsWithoutImprovement = 0;

                    for (int p = 0; p < numParams; p++) {
                        if (!parameters[p].Frozen && !isNonLinear[p]) {
                            parameters[p].Set((int) Math.Round(weights[p]));
                        }
                    }
                    PrintTunedCode($"// Epoch {epoch} | Val Loss: {valLoss:F7}");
                }
                else {
                    epochsWithoutImprovement += 10;
                    if (epochsWithoutImprovement >= 40) {
                        Console.WriteLine("Validation loss converged; stopping Adam early.");
                        break;
                    }
                }
            }
        }
    }

    private static void PolishNonLinearParameters(
        Position[] trainSet, Position[] valSet, List<TunableParam> parameters, bool[] isNonLinear, double k)
    {
        // Cap direct FEN polish at 250k positions so non-linear terms finish quickly
        Position[] trainSub = trainSet.Length > 250_000 ? trainSet.Take(250_000).ToArray() : trainSet;
        Position[] valSub = valSet.Length > 25_000 ? valSet.Take(25_000).ToArray() : valSet;

        double DirectLoss(Position[] data)
        {
            double sqErr = 0.0;
            for (int i = 0; i < data.Length; i++) {
                Board.LoadFEN(data[i].Fen);
                double diff = data[i].Result - Sigmoid(EvaluateWhitePerspective(), k);
                sqErr += diff * diff;
            }
            return sqErr / data.Length;
        }

        double bestTrain = DirectLoss(trainSub);
        int[] steps = [4, 2, 1];

        foreach (int step in steps) {
            for (int i = 0; i < parameters.Count; i++) {
                if (parameters[i].Frozen || !isNonLinear[i]) continue;

                int orig = parameters[i].Get();
                parameters[i].Set(orig + step);
                double plus = DirectLoss(trainSub);
                if (plus < bestTrain) {
                    bestTrain = plus;
                    continue;
                }

                parameters[i].Set(orig - step);
                double minus = DirectLoss(trainSub);
                if (minus < bestTrain) {
                    bestTrain = minus;
                    continue;
                }

                parameters[i].Set(orig);
            }
        }
    }

    private static List<TunableParam> CollectParameters()
    {
        List<TunableParam> list = [];

        static int* MgPtr(Score* s) => (int*) s;
        static int* EgPtr(Score* s) => ((int*) s) + 1;

        int[] allTypes = [Pieces.Pawn, Pieces.Knight, Pieces.Bishop, Pieces.Rook, Pieces.Queen, Pieces.King];

        // Piece values (king skipped; pawns frozen)
        for (int i = 0; i < 5; i++) {
            int type = allTypes[i];
            bool isPawn = type == Pieces.Pawn;
                
            Score* p = &Evaluation.pieceValues[type];
            list.Add(new(MgPtr(p), frozen: isPawn));
            list.Add(new(EgPtr(p), frozen: isPawn));
        }

        // Piece Square Tables
        for (int i = 0; i < allTypes.Length; i++) {
            int type = allTypes[i];
            for (int sq = 0; sq < 64; sq++) {
                if (type == Pieces.Pawn && (sq < 8 || sq >= 56)) continue;

                Score* s = &Evaluation.pieceSquareTables[(type << 6) | sq];
                list.Add(new(MgPtr(s)));
                list.Add(new(EgPtr(s)));
            }
        }

        // All misc bonusses
        for (int i = 0; i < Evaluation.MiscBonusCount; i++) {
            Score* m = &Evaluation.miscBonuses[i];
            list.Add(new(MgPtr(m)));
            list.Add(new(EgPtr(m)));
        }
            
        // Pawn bonusses / penalties
        for (int rank = 1; rank <= 6; rank++) {
            // Passed pawn
            Score* pp = &Evaluation.passedPawnBonus[rank];
            list.Add(new(MgPtr(pp)));
            list.Add(new(EgPtr(pp)));

            // Non blocked passed pawns
            Score* nb = &Evaluation.nonBlockedPassedPawnBonus[rank];
            list.Add(new(MgPtr(nb)));
            list.Add(new(EgPtr(nb)));

            // Connected / Phalanx pawns
            Score* cp = &Evaluation.connectedPawnBonus[rank];
            list.Add(new(MgPtr(cp)));
            list.Add(new(EgPtr(cp)));

            // Pawn storm
            Score* ps = &Evaluation.pawnStormPenalty[rank];
            list.Add(new(MgPtr(ps)));
            list.Add(new(EgPtr(ps)));
        }

        return list;
    }

    private static void PrintTunedCode(string? topLine = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine();
        if (topLine != null) {
            sb.AppendLine(topLine);
            sb.AppendLine();
        }

        int[] types = [Pieces.Pawn, Pieces.Knight, Pieces.Bishop, Pieces.Rook, Pieces.Queen];
        string[] names = ["Pawn", "Knight", "Bishop", "Rook", "Queen"];

        // PIECE VALUES
        sb.AppendLine("pieceValues[Pieces.King] = new Score(0, 0);");
        for (int i = 0; i < types.Length; i++) {
            Score s = Evaluation.pieceValues[types[i]];
            sb.AppendLine($"pieceValues[Pieces.{names[i]}] = new Score({s.MG}, {s.EG});");
        }

        // PASSED PAWNS
        sb.AppendLine();
        for (int r = 0; r < 8; r++) {
            Score p = Evaluation.passedPawnBonus[r];
            sb.AppendLine($"passedPawnBonus[{r}] = new Score({p.MG}, {p.EG});");
        }
        for (int r = 0; r < 8; r++) {
            Score nb = Evaluation.nonBlockedPassedPawnBonus[r];
            sb.AppendLine($"nonBlockedPassedPawnBonus[{r}] = new Score({nb.MG}, {nb.EG});");
        }
        for (int r = 0; r < 8; r++) {
            Score s = Evaluation.connectedPawnBonus[r];
            sb.AppendLine($"connectedPawnBonus[{r}] = new Score({s.MG}, {s.EG});");
        }
        for (int r = 0; r < 8; r++) {
            Score s = Evaluation.pawnStormPenalty[r];
            sb.AppendLine($"pawnStormPenalty[{r}] = new Score({s.MG}, {s.EG});");
        }

        string[] allNames = ["Pawn", "Knight", "Bishop", "Rook", "Queen", "King"];
        int[] allTypes = [Pieces.Pawn, Pieces.Knight, Pieces.Bishop, Pieces.Rook, Pieces.Queen, Pieces.King];

        // PSQTs
        sb.AppendLine();
        for (int t = 0; t < allTypes.Length; t++) {
            sb.AppendLine($"int[] mg{allNames[t]}Tbl = [");
            for (int r = 0; r < 8; r++) {
                sb.Append("    ");
                for (int f = 0; f < 8; f++)
                    sb.Append($"{Evaluation.pieceSquareTables[(allTypes[t] << 6) | (r * 8 + f)].MG,4}, ");
                sb.AppendLine();
            }
            sb.AppendLine("];");
        }
        for (int t = 0; t < allTypes.Length; t++) {
            sb.AppendLine($"int[] eg{allNames[t]}Tbl = [");
            for (int r = 0; r < 8; r++) {
                sb.Append("    ");
                for (int f = 0; f < 8; f++)
                    sb.Append($"{Evaluation.pieceSquareTables[(allTypes[t] << 6) | (r * 8 + f)].EG,4}, ");
                sb.AppendLine();
            }
            sb.AppendLine("];");
        }

        // MISC BONUSES
        sb.AppendLine();
        for (int i = 0; i < Evaluation.MiscBonusCount; i++) {
            Score m = Evaluation.miscBonuses[i];
            sb.AppendLine($"miscBonuses[{i}] = new Score({m.MG}, {m.EG});");
        }

        File.WriteAllText("TunedEvaluation.Output.cs", sb.ToString());
        Console.WriteLine("Saved tuned C# arrays to TunedEvaluation.Output.cs");
    }
}
