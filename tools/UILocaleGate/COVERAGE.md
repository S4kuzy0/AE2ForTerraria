# Localization triage (2027-01-02, private candidate)

Scope: all top-level AE2ForTerraria/UI/*.cs, excluding backend and network strings. The unit is a source literal *piece*, not a count of buttons/bugs. The original audit at c4d76442d62e32bb630f95ff6ce3068e5792093f reported 220 candidates. Detailed follow-up review found five that were not untranslated UI: two relative-namespace Systems.ModText fallback arguments, two actual HintKey/HintFallback routes, and one Chinese page-format branch selector. The improved scanner correctly accepts the relative namespace route in AE2ForTerraria.UI, and the inventory records the remaining classifications. With that correction the reproducible baseline is 218 raw findings, 162 genuine user-visible untranslated pieces.

| Source role | Corrected baseline | After recipe-browser/storage | After devices | Final private source |
|---|---:|---:|---:|---:|
| User-visible untranslated text pieces | 162 | 88 | 40 | 0 |
| Internal category icon identities | 12 | 0 | 0 | 0 |
| Existing localized fallback text pieces | 37 | 37 | 37 | 37 |
| Locale-dependent page branch selector | 1 | 1 | 1 | 0 |
| Intentional locale-selected number units | 4 | 4 | 4 | 4 |
| Internal diagnostic logs | 2 | 2 | 2 | 2 |
| **Scanner findings** | **218** | **132** | **84** | **43** |

The third-round report originally said 167 to 93 visible; fourth-round first group said 45 remaining. Those raw provisional totals included the five corrected classifications. This is why the final genuine visible count corrected to 40, not 45.

## Changes by group (genuinely untranslated pieces)

- 74: Browser categories (66 displayed nodes, their separate 12 internal icon dispatch labels replaced with stable IDs), storage contents (8).
- 48: Wireless bridge (26), drop collector (22); pure presentation, no permission/network/configuration action changed.
- 40: Drive (8), recipe panel (7), browser history (6), crafting CPU (5), boss order (6), armor fallback (1), assembler hint (1), browser favorites/preferences (2), network lock warning (1), storage bus warning (1), partition warning (1), player inventory heading (1). Existing dynamic item/status names and game content are unchanged. The CPU page text now uses a whole localized format instead of comparing a translated literal and adding a Chinese suffix.

## Deliberately remaining

- 35 HelpUIState pieces form HelpFallback and feed ModText.Format("HelpBody",...). Both actual HJSON languages include keys {0}–{3}; fallback and Chinese prose differ slightly in three lines' wording/spacing, not format positions.
- Two known dynamic HintFallback sites feed ModText.Get(HintKey, HintFallback). Both actual keys exist in both languages. They were not rewritten merely to silence the scanner.
- Four UIFormat pieces are number units 京/兆/亿/万, emitted only when game culture name begins with zh.
- Two SearchUIState pieces are Logger.Info diagnostics.

New or moved sites are returned as needs_review rather than silently deemed safe. A successful strict inventory is only scoped static evidence. Dynamic third-party strings, backend/server prose, real UI wrapping and live multiplayer behavior remain outside the gate.

## Reproduce from this private branch

    dotnet run -c Release --project tools/UILocaleGate -- --self-test
    python -B tools/UILocaleGate/inventory.py --ref c4d7644
    python -B tools/UILocaleGate/inventory.py --strict
    python -B tools/UILocaleGate/test_catalog_regression.py
    python -B tools/UILocaleGate/test_display_templates.py
    python -B tools/CategoryLocaleFixture/run.py
    python -B tools/DeviceLocaleFixture/run.py
    python -B tools/CraftStatusInterop/run.py
    python -B tools/checkkeys.py

All these tests use source, HJSON or isolated synthetic fixtures only. No Terraria executable, worlds, characters or network sessions are started.
