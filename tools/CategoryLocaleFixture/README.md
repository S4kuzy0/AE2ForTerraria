# Category label and storage sorting regression

`python -B tools/CategoryLocaleFixture/run.py` tests actual browser-label source (.NET 9 SDK, Python hjson, no game) against the two real language catalogues.

The recipe browser used Chinese strings both as icon dispatch keys and as labels; simply replacing those strings with translations would break icon lookup. Categories now store a stable enum identity and resolve labels at display time. Buttons defer tooltip text until hover, so language changes don't reset selected category/child or trigger a filter-cache rebuild. The item filter predicates, hierarchy, counts, sort indices and representative icon routes stay exactly the same as the prior source.

The fixture checks 66 original category nodes in order, a frozen digest of the original complete category construction expressions (including every filter predicate), 12 icon routes, 63 distinct category identities, and 189 label reads in an English → Chinese → English sequence. Storage menu checks preserve indices 0–3 and require all eight translated labels/interaction messages. It is a source + language-fixture test, not a rendered in-game GUI or a full Terraria item-catalogue runtime test.

`golden.json` has independent expected category names and topology digests from the previous source. Deliberate future category changes should be reviewed explicitly before changing the golden, not blindly refreshed to make a regression pass.
