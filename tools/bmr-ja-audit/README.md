# BMR read-only hint localization

Fantasia translates **display strings only** from the fixed BossModReborn 7.5.8.39
(revision `2851935a97a0774b7a75a91376ec883aa4c65d36`). Use the exact original IPC
severity, target identities and mechanic state. It neither infers a mechanic from approximate text
nor changes the fight. A new/unrecognized string remains visible in the original English.
Names, counts, markers, seconds, decimal punctuation and signs remain intact.
Some BMR terminology or opaque calculated payloads are retained in English deliberately.

- `base-fixed.json`: prior Fantasia Japanese dictionary (non-identity entries, including UI text);
  keeps regeneration independent of any archived BossMod code.
- `templates.tsv`: reviewed source-aligned additional fixed hints and typed, delimited templates.
  Each placeholder used in the input must appear in the Japanese output. Known direction/role slots
  can be translated; unknown or ambiguous slot values are left untouched. No imported regex,
  script, network service or fuzzy translation.
- `generate.py`: deterministic embedded resource generator. Additions are intentionally exact.
- `BmrHintLocalization.Translate(string)`: production display entry used by the Fantasia IPC wrapper.
  Bounded matching, literal delimiters, verified slot types, and a small successful-result cache;
  unknown text or ambiguous splits fall back to English. The full text is never executed as code.
- `Audit.csproj / Program.cs`: Roslyn source census, expanding conditional/switch branches
  in the first argument of `hints.Add` of methods accepting `TextHints/GlobalHints hints`.
  Text interpolations are rendered into **synthetic string fixtures**. Literal initializer alternatives
  and the pinned FRUNaur waymark/side values are sampled; remaining opaque expressions receive
  sentinels. This is not a semantic evaluator or a live encounter trace.
- `../bmr-ja-smoke`: exercises the exact production translator (same .cs and resource), checks
  opposing instructions, countdowns, unknown fallback, names with Unicode/punctuation, every
  authored template and audited fixture. See `coverage.json` and `smoke.log`.

## Regenerate and check

Use .NET 10, Git, Python 3 and a checkout of the pinned upstream release. Run:

```sh
BMR_SRC=/path/to/pinned-bmr ./tools/bmr-ja-audit/run.sh
```

For a quick regression without the upstream checkout:
`dotnet run --project tools/bmr-ja-smoke/Smoke.csproj`.

The "fixed" denominator includes unique literal text across conditional branches. Dynamic results
count translated sample strings and expressions with all/part/no sampled values recognized.
A translated label can still include an English payload, and a branch not exercised in these
fixtures can still fall back. **These are not percentages of all live boss mechanics.**
Unhandled source expressions (e.g. a computed instruction from another method), runtime state,
actor-specific strings, UI appearance, and actual Dalamud event delivery are not proven by this
translation test. Exact source revision, resource, test, and remaining forms are provided
so release updates can be audited before shipping.

## Pinned 7.5.8.39 results

- 1,067/1,067 unique fixed strings (including conditional/switch literal branches).
- 290 distinct interpolated source expressions (after branch expansion), with 875 synthetic
  string fixtures: 863 changed at the display boundary. All fixtures changed for 284 forms,
  some for 3, none for 3. No numeric/name sentinel loss. The 12 unchanged samples include fully
  opaque NAUR/WTFDIG instructions, a deliberately unmapped countdown stem and an empty payload.
  They remain visible unchanged. No inference about correctness of unknown English identifiers.
- 45 direct entry cases and all 271 authored dynamic templates passed.
- 100,000 warmed display lookups over five representative already-seen messages: 4.73 ms
  on the test machine. This only measures the translation-cache path; not frame timing.
- 41 other expressions (indirect calls/identifiers/etc.) fall outside the fixed/interpolated
  source-form denominator and are not assumed covered.

`coverage.json` lists every unrecognized/partial expression plus synthetic sample and all
counts; `smoke.log` is the actual result.
