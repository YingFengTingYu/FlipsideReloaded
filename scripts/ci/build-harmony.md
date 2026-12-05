# OpenHarmony CI build

The hosted build uses Ubuntu x64, the .NET 11 SDK, Java 21, Python 3.11 or later, and the DevEco API 26 command-line tools. Prepare the WindEngine NuGet feed before publishing. The script downloads the required ARM64 OpenHarmony NativeAOT packs and verifies their pinned SHA-256 digests.

The default DevEco download comes from the third-party [ErBWs mirror of CLI 26.0.0.821](https://github.com/ErBWs/ohos-sdk/releases/tag/26.0.0.821). The setup script checks both parts and the complete archive against pinned SHA-256 digests. To supply a vendor archive, set `FLIPSIDE_DEVECO_ARCHIVE` to its HTTPS URL or local path and `FLIPSIDE_DEVECO_SHA256` to its trusted digest.

```bash
pwsh -File scripts/ci/bootstrap-windengine.ps1 -Platform OpenHarmony -OutputDirectory "$RUNNER_TEMP/wind-harmony"
bash scripts/ci/setup-harmony-sdk.sh "$RUNNER_TEMP/dev-eco"
bash scripts/ci/build-harmony.sh dist
```

Run these as separate Actions steps so `GITHUB_ENV` and `GITHUB_PATH` take effect. For a local build, set the environment variables printed by the WindEngine bootstrap and set `DEVECO_TOOLCHAIN_ROOT` to the directory containing the DevEco `sdk`, `bin` and `tool` directories. `OHOS_NDK_HOME` can select the OpenHarmony native SDK directory explicitly. `FLIPSIDE_HARMONY_DOTNET_FEED` can point to a cache of the pinned `.nupkg` files.

The build publishes `libgame.so`, stages the WindEngine ArkTS bridge and game resources, and uses Hvigor to assemble `Flipside-OpenHarmony-arm64-unsigned.hap`. The verifier checks the archive, package identity, Ark bytecode, ARM64 ELF code and staged resources before the HAP is copied to `dist`. The unsigned HAP requires signing for normal device distribution.

Toolchain references [HarmonyOS command-line build setup](https://developer.huawei.com/consumer/en/doc/harmonyos-guides/ide-command-line-building-app/), [.NET 11.0.1 OpenHarmony NativeAOT packs](https://github.com/springmin/sdk-ohos/releases/tag/aot-packs-11.0.1), [.NET 11.0.1 OpenHarmony runtime](https://github.com/springmin/runtime-ohos/releases/tag/v11.0.1-ohos).
