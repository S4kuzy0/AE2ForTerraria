# Offline UI localization preflight

Use this before launching the client to test a translated GUI. Catalogue parity alone cannot detect a literal which never looked up a key. The Roslyn checker reports Han literals with a source line and column, except the *direct fallback argument* to `ModText.Get/Safe/Format`. It understands raw, escaped, verbatim and interpolated strings and ignores comments. The independent HJSON checker verifies matching paths and placeholder indices.

From the repository root (case-sensitive on Linux):

```text
dotnet run -c Release --project tools/UILocaleGate -- --self-test
dotnet run -c Release --project tools/UILocaleGate -- AE2ForTerraria/UI/UIIntegratedCraftingPanel.cs
python tools/checkkeys.py
```

Pass any number of C# file paths, optionally with `--json`. Findings or syntax errors return 1; invalid arguments/unreadable inputs return 2. The scanner uses the installed .NET 9 SDK's Roslyn and has no NuGet dependency. The existing catalogue checker uses Python and `hjson`. Run the source gate on files that are expected to be fully translated: a diagnostic message or example data in other files can be a legitimate literal and needs review. It does **not** guarantee the English text is idiomatic or fits its control.

## Reproducible checks

The GUI preflight on the private 0.29.12 candidate originally reported 31 unwrapped string pieces in the integrated crafting panel, not 31 different buttons. The panel fix localizes job/stock tabs, output labels, task controls, permissions, summaries and station messages, without translating player names or protocol data. The two short tab labels are refreshed when language changes.

The source self-test includes escaped ideographs, comments, interpolation, verbatim and raw strings, qualified fallback arguments vs other methods/arguments, and a syntax error. To run the negative translation fixture tests:

```text
python -B tools/UILocaleGate/test_catalog_regression.py
```

The live mod is never loaded. A backend/server-supplied nonempty status (e.g. `LastStatus`) could still be untranslated for a client with another locale. Catalogue/source checks and a successful compile **do not** prove actual in-game layout, text wrapping, live language switching, network permissions or two-client synchronization. Those are separate acceptance items.
