# WindEngine dependencies

All game projects restore WindEngine packages from NuGet.org. The shared
`WindEngineVersion` in `Directory.Build.props` is `*-*`, including prereleases.
Use `dotnet restore --force-evaluate` to re-evaluate floating versions.
The resolved versions are in the project's `obj/project.assets.json`.

## Platforms with extra build tools

- Linux x64 uses the published SDK. For other Linux RIDs, run
  `./scripts/ci/build-linux.ps1 -RuntimeIdentifier linux-arm64 -OutputDirectory dist`
  on Windows x64. The script reads the restored Linux platform version and
  downloads the matching release's tools. The temporary source supplies only
  that RID's SDK and any required community runtime packs.
- Windows Legacy and WP7 require host projects that are only available in
  source form. Their packaging scripts fetch the upstream default branch into
  `artifacts/windengine-source` on first use. The PS4 online input test also
  uses that checkout. Run `./scripts/ci/bootstrap-windengine.ps1` before invoking
  MSBuild directly for either legacy host. To refresh an existing checkout,
  run `git -C artifacts/windengine-source pull --ff-only`.
