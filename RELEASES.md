# Cloud builds and releases

The workflow in `.github/workflows/release.yml` builds on GitHub-hosted runners.
It never connects to Saturn or runs the game. Pushes to NG/main produce a download
artifact; a version tag additionally publishes a GitHub release. Pull requests
run the game-independent regression and packaging checks.

## Reference cache

`build/reference-lock.json` selects the expected Nuclear Option dedicated-server
build, the small DLL allowlist and the BepInEx distribution/checksum. Its hash is
the Actions cache key. There are no fallback keys for older game versions.

- Cache hit: verify every reference checksum; skip SteamCMD and all dependency
  downloads. Only the small reference bundle is restored, not a full game install.
- Cache miss: install SteamCMD from Valve, anonymously download server app 3930080,
  require a completed install and the expected build ID, and retain only the listed
  DLLs. Fetch the pinned BepInEx archive and verify its checksum. Delete the temporary
  server installation and save the small reference bundle before compiling.
- The cache manifest records server build ID and per-DLL SHA-256 hashes. Release
  metadata includes that manifest, the source commit and plugin version.

GitHub caches are evictable and branch-scoped. The default branch's cache is available
to other branches/tags; an NG-only cache is not a universal release cache. After this
workflow reaches main, its build can prime the shared cache. A missing/evicted cache
causes a fresh download. Until then, a tag may need its own initial download.

## Updating references

When NO updates, obtain the new dedicated-server build ID and update
`server_build_id` in the lock file. A cache miss also reports the actual build ID
served by Steam if it differs. Review the change and compile/test against that
version before releasing. Increment `cache_revision` to force a fresh bundle for
the same expected build. Editing the DLL list or BepInEx version also changes the key.

An older tag whose cache has been evicted fails if Steam now serves a different
build; it does not silently rebuild using different references. Historical depot
retrieval is not implemented. Anonymous server references still need a successful
compile to establish compatibility with RADAR's client/cockpit APIs.

## Creating a release

1. Set matching numeric versions in `RDA.csproj` and `Plugin.Version`. Update the
   informational/display version strings as appropriate.
2. Commit and push to NG/main; require the cloud build and regression checks to pass.
3. Tag the intended commit, for example `v0.2.0-test.1`, and push that tag.
4. The workflow rebuilds, checks tag/version consistency, packages the plugin, and
   publishes a GitHub release. Tags with a hyphen create prereleases. It does not
   overwrite an existing release automatically.

The release ZIP is assembled from an explicit list: RDA.dll, user/API documentation,
build metadata and checksums. Build reference DLLs, game files and debug-symbol paths
are not packaged. No Steam account credentials or additional repository secrets are
needed; the release job uses GitHub's repository token. A tag does not deploy to Saturn.

The manual Run workflow option becomes available when this workflow exists on the
repository's default branch. Before merging, pushes to NG exercise the full build.
