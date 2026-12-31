# DeepThoth 1.0

**Author:** A. Verhoeve (Netherlands)  
**Language:** C# (.NET 10 Native AOT)  
**Protocol:** UCI  
**Estimated Strength:** ~2800–3000+ Elo  

## Overview
DeepThoth is an original UCI-compliant chess engine written from scratch in C#. It is compiled as a standalone native binary and does not require any external neural network weights, opening books, or tablebase files to run.

## Features

* **Board Representation & Move Generation:**
  * Hybrid Bitboard + Mailbox representation with unmanaged native memory allocation and Zobrist hashing (including a dedicated Pawn Hash Table).
  * Legal move generator using Magic Bitboards with hardware BMI2 (`PEXT`) acceleration when supported.

* **Search:**
  * Fail-soft Principal Variation Search (PVS) with Aspiration Windows and Iterative Deepening.
  * Transposition Table with mate-score compression and aging.
  * Selectivity & Pruning: Null Move Pruning (NMP), Reverse Futility Pruning (RFP), Futility Pruning, Razoring, Late Move Pruning (LMP), Late Move Reductions (LMR) with history adjustments, Internal Iterative Reductions (IIR), and SEE Pruning.
  * Extensions: Check Extensions and Singular Extensions (with double extensions and multi-cut).
  * Quiescence Search with Stand-Pat, Delta Pruning, and SEE Pruning.
  * Search parameters tuned via SPSA.

* **Move Ordering:**
  * Hash move, Static Exchange Evaluation (SEE) capture classification, MVV-LVA, Killer Moves, Countermove Heuristic, Quiet History, Capture History, and 1-ply/2-ply Continuation History.

* **Evaluation:**
  * Tapered Hand-Crafted Evaluation (HCE) tuned via Texel Tuning.
  * Incrementally updated Piece-Square Tables (PSQT) and material scores.
  * Pawn structure (passed, non-blocked passed, isolated, doubled, connected, and phalanx pawns), Bishop Pair, Rook on open/semi-open files, safe piece mobility, piece-type & hanging threats, King Safety (pawn shield, open/semi-open files, pawn storms, and quadratic attacker zone weights), Tempo, and Mop-Up endgame evaluation.

* **Time Management:**
  * Dynamic time allocation with move stability and score stability adjustments.

## Usage
DeepThoth is a command-line UCI engine and must be loaded into a UCI-compatible chess GUI (such as CuteChess, Arena, BanksiaGUI, or Fritz).

1. Download the latest release from the [Releases](../../releases) page.
2. Extract the archive and point your chess GUI to the appropriate executable:
   * `DeepThoth-1.0-avx2.exe` — Recommended for modern CPUs (AVX2 / BMI2)
   * `DeepThoth-1.0-popcnt.exe` — Compatibility build for older x64 CPUs
3. No additional files or dependencies are needed in the engine directory.

## Supported UCI Options
DeepThoth supports the following standard UCI options:
* **`Hash`** – Sets the size of the transposition table in MB (default: `16`).
* **`Clear Hash`** – Clears the current transposition table entries.
* **`Ponder`** – Enables or disables pondering (thinking on the opponent's time).
* **`Move Overhead`** – Adjusts the time buffer in milliseconds to prevent time forfeits due to GUI/system lag (default: `10`).
* **`MultiPV`** – Sets the number of principal variations (top lines) to calculate and display (default: `1`).

## Building from Source

### Prerequisites
* [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download)
* **Windows:** Visual Studio Build Tools with the **Desktop development with C++** workload (required for Native AOT compilation)

### Build Commands (Windows x64)
Clone the repository and run one of the following Native AOT publish commands:

```bash
git clone https://github.com/AaronV08/DeepThoth.git
cd DeepThoth

# Modern CPUs (AVX2 / BMI2)
dotnet publish DeepThoth\DeepThoth.csproj -c Release -r win-x64 -p:PublishAot=true -p:IlcOptimizationPreference=Speed -p:IlcInstructionSet=x86-64-v3

# Older CPUs (POPCNT compatibility)
dotnet publish DeepThoth\DeepThoth.csproj -c Release -r win-x64 -p:PublishAot=true -p:IlcOptimizationPreference=Speed -p:IlcInstructionSet=x86-64-v2
```
The compiled executable will be output to `DeepThoth\bin\Release\net10.0\win-x64\publish\DeepThoth.exe`.

## Credits & Acknowledgements
* Written from scratch in C# by A. Verhoeve, with help from AI.
* Thanks to the computer chess community.

## License
This project is licensed under the [MIT License](LICENSE). Free to download, use, modify, and test in computer chess rating lists and tournaments.
