UCI.SetOptionDefault();
UCI.UciNewGame();
Console.Out.WriteLine($"{Options.EngineName} by {Options.EngineAuthor}");
UCI.MainInputLoop();
