# EasyRPG / liblcf provenance check (2026-12-24)

Question: does UniversalRPG contain code taken over from the EasyRPG Player (GPL-3.0) or liblcf, which would constrain the licence (see `LICENSE`)?
This is an automated, heuristic comparison. **It is not a legal review** and cannot prove independent authorship.

## Method
- Downloaded `EasyRPG/Player` and `EasyRPG/liblcf` (master, 2026-12-24) outside the repository.
- Normalised all identifiers (lower case, underscores removed, so `game_variables` and `GameVariables` match) and compared **8-token sequences** of every `project/src/**/*.cs` file (comment lines removed) against all C++/header/CSV sources of both projects.
- Compared every source line of 45 or more normalised characters for exact equality with any line in those projects.
- Counted references to "EasyRPG" / "liblcf" per file.

## Result
- 47 files mention EasyRPG or liblcf (about 240 mentions). Largest: `EventInterpreter.cs` (212 mentions, 12,946 code-token windows), `Rm2kEngineRuntime.cs` (62), `rm2k_parser.cs` (28).
- **8-token overlap is negligible**: highest file 2.5% (`RgssExtraRubySources.cs`, embedded Ruby text, not EasyRPG-related), the mention-heavy files are at 0.0% to 0.2%. Code of a line-by-line translation would score far higher, though a heuristic like this can miss a translation that restructured control flow.
- **One exact-line match**: `project/src/rm2k/presentation/PresentationState.cs` lines ~1302 to 1305 quote four lines of Player C++ (`params.magnify_width = std::max(...)` etc.) inside a **comment** as evidence for a clamping rule. The C# code that follows is separate.

## Items to look at (not changed)
1. **Quoted GPL snippet** in the comment at `PresentationState.cs:1302-1305`. A four-line quote is probably de minimis, but it is verbatim GPL text inside an MIT-style file. Safest fix: replace the quote by a prose description plus a link to the Player source.
2. **`Rm2kAirshipShadow.cs`** states that it "reproduces the Player's value" (26% opacity, patch coordinates `(128,32)`, `(144,32)`). These are facts about game behaviour, not expression, but the file says the numbers come from the Player's source. Low risk; keep the factual constants and make the comment cite behaviour measured against RPG_RT instead.
3. **Many comments of the form "EasyRPG's `Game_Interpreter...` does X"** (about 49 in `EventInterpreter.cs`) show that behaviour was learned by reading Player code. Reading a GPL project for behaviour and then writing independent code is generally treated as not creating a derivative, but that is a legal question. A conservative cleanup is to move such notes to behaviour descriptions backed by measurements against real games.
4. **Fixtures:** `project/tests/fixtures/easyrpg-testgame` is GPL-3.0 data from EasyRPG TestGame; `LICENSE` excludes it. Keep it separate.
5. The **liblcf field IDs** used by the parsers are format facts (also documented by other parties); liblcf itself is MIT-licensed, which is compatible.

## Conclusion
No sign of copied Player code was found. One verbatim GPL quote sits in a comment. A person (ideally with legal advice) should still decide whether comment-level references and the Player-derived constants are acceptable before the licence is treated as final.

## Follow-up changes (2026-12-24)
Done on the coordinator's request; the other comments that name EasyRPG as the source of a behaviour stay as honest provenance notes.
- **`PresentationState.cs`:** the verbatim four-line C++ quote was replaced by a prose description of the behaviour (which four values are clamped and to what range). The comment now says it is described, not quoted. Before: it quoted `params.magnify_width = std::max(0, std::min(...))` and three sibling lines. The comment's count ("three clamps") was also wrong (four) and is corrected.
- **`Rm2kAirshipShadow.cs`:** the file comment no longer says "reproduces the Player's value", and the per-member comments no longer cite Player function names. The numbers (patch positions `(128,32)`/`(144,32)`, 66/255 opacity, one z level below the airship, visible only in the airship) **could not be derived independently**: the repository has no original System graphic or screenshot. The file now states this explicitly, labels the constants as taken over from EasyRPG's documented behaviour (constants only, no code), and asks for re-measuring against a real game. Before: "this repository reproduces the Player's value rather than guessing".
