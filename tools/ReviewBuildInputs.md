# Exact-source review build input gate (no game)

The ordinary tools/build.ps1 builds a working checkout. This opt-in gate is for a fixed review candidate
and never invokes tModLoader, installs a package, touches a world/player data directory or publishes a release.

    python -B tools/review_build_inputs.py --repo REPO --commit FULL_SHA --runtime-inputs VERIFIED_INPUTS.json --tml-version TML_VERSION --runner-sha256 RUNNER_SHA256

The input file must provide runtime_file_sha256 (a relative-path to SHA-256 map from a previously
verified isolated runtime). It is an identity of expected files, **not** an attestation of currently
available runtime bytes. An actual bounded builder must hash each runtime file before execution
and use a new disposable savedir/profile. The runner digest should bind that exact bounded script
and any process/package verification helpers. No user configuration or machine-specific paths belong
in a public receipt.

The source SHA is mandatory. The command reads raw committed blobs in AE2ForTerraria, verifies Git
object bytes, and derives the version directly from the committed build.txt. There is no version
override option. The source identity includes every tracked source path/hash/size. Optional
--export NEW_DIRECTORY writes those exact bytes without reading dirty checkout files or replacing
anything. The command emits a canonical build_key covering commit, source/version, runtime pins,
runner and review-only resource profile.

For a previously verified, build-only candidate:

    python -B tools/review_build_inputs.py --repo REPO --commit FULL_SHA --runtime-inputs VERIFIED_INPUTS.json --tml-version TML_VERSION --runner-sha256 RUNNER_SHA256 --reuse-receipt RECEIPT.json --expect-receipt-sha256 RECEIPT_SHA256 --package ISOLATED_PACKAGE.tmod

The receipt must be independently anchored, contain the exact build identity, successful bounded
process status, source/internal version equality, explicit version_override=false, no real game
load or production install, and match the observed artifact size and SHA-256. A mismatch or missing
proof is BUILD_REQUIRED. An identical receipt and artifact are REUSABLE_BUILD_ONLY; this avoids an
unnecessary repeated build, but still requires repository Release/static integrity checks and
real-load acceptance before any publication. **It is not permission to install or publish.**
No parser of actual TMOD content is duplicated here: use the established static Release gate.

Synthetic CI command:

    python -B -m unittest discover -s tools -p test_review_build_inputs.py -v

These tests cover dirty worktree independence, raw blob equivalence, immutable export, exact version
metadata, changed build-input fingerprints, unsafe runtime paths, and cache invalidation. Fixture
package bytes are not a real tModLoader package, and the tests do not execute game binaries.
