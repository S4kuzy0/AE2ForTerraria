# Old CPU snapshot, new client language

Run `python -B tools/CraftStatusInterop/run.py` from the repo root with a local .NET 9 SDK and Python `hjson`. It builds only a temporary console harness. No game, client, server, install, real LAN or player data is involved. No NuGet packages are downloaded.

**Why:** `MENet.SendCpu` stores each job's and the CPU's status as a string, already rendered by the server. `ReceiveCpu` preserves that text; installing matching language files alone cannot localize it for a client using another language. Replacing the packet field with a new type would break the 0.29.12 wire format.

**What changed:** for the integrated tasks panel, crafting CPU and assembler status displays, a tiny view adapter translates only exact, known fixed messages (waiting, paused, access, disconnected storage, etc.) at render time. It retains unknown strings, names, punctuation and dynamic job/item details unchanged. The serialized fields and mirror state are untouched. Switching the local language does not require a new server status. The integrated panel's refresh signature now also includes the CPU status so a summary-only update does not have to wait for a different job count.

**What the test covers:** five unmodified production method bodies (SendCpu, ReceiveCpu, ReadCount, WriteKey, ReadKey) are compiled alongside the production display adapter. A synthetic server emits CPU inner payloads; compare the bytes to an independent, frozen 0.29.12 encoder, then decode the same payload independently for English and Chinese using the real HJSON catalogues. Check counts, high-bit-length strings, requester/job IDs, keep targets, adjacent flags, empty/unknown messages and the exact text on both simulated clients. World lookup, transport, inventory and culture selection are test doubles. This neither exercises the real network envelope nor replaces an in-game multiplayer, screenshot or layout test.

Use stable, provenance-checked whole strings only; do not split at colons or guess the locale of arbitrary names. For dynamic structured events, negotiate a versioned wire extension with explicit typed arguments and old-client compatibility as a separate change.
