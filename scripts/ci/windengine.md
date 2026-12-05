# WindEngine packages on clean CI hosts

The workflow resolves the latest commit on WindEngine's public default branch once per run. Every platform uses that SHA to build the upstream NuGet packages in a separate job-local feed. The workflow logs the SHA and each package build logs the upstream package version.

After checkout, install the job's .NET SDK and platform workload. Pass the resolved commit to the composite action.

```yaml
- uses: ./.github/actions/windengine
  with:
    platform: Windows
    revision: ${{ needs.resolve-windengine.outputs.revision }}
```

| `platform` | Host requirements for the package build |
| --- | --- |
| `Windows` | Git, PowerShell 7.2+, .NET 10 or compatible later SDK |
| `SDL` | Windows x64, Git, PowerShell 7.2+, .NET 11 SDK and Python |
| `Switch` | Ubuntu x64, Git, PowerShell 7.2+, .NET 11 SDK and Docker |
| `Android` | Same tools, plus the Android workload and its Java/Android SDK prerequisites |
| `iOS` | macOS, compatible Xcode, the iOS workload, Git and PowerShell 7.2+ |
| `macOS` | macOS, compatible Xcode, the macOS workload, Git and PowerShell 7.2+ |
| `OpenHarmony` | Git, PowerShell 7.2+, .NET 10 or compatible later SDK |

Platform publication can need additional tools, such as Windows Native AOT tools or the OpenHarmony compiler and SDK. The action builds the managed host packages without those publication toolchains.

The Linux jobs use `pack-windows-publish-sdk.ps1` to add the matching SDK for each glibc or musl RID to their feeds. The RISC-V64 and LoongArch64 jobs also stage the pinned .NET target packs and build the Windows-hosted JIT used by NativeAOT. The Switch job checks out the libnx runtime revision selected by WindEngine and builds the ARM64 libraries and patched JIT in its pinned devkitPro container. The same container uses `WindSwitchPackage` to compile Flipside and embed the assets in the NRO.

The action exports `WindEngineVersion`, `RestoreConfigFile` and `NUGET_PACKAGES` to later steps. A normal `dotnet restore`, build or publish uses the job's isolated feed. The `feed` and `nuget-config` action outputs are available for explicit integrations. Apple jobs build the Metal package for their target framework in separate job caches.

To run the bootstrap outside Actions, invoke `pwsh ./scripts/ci/bootstrap-windengine.ps1 -Platform Windows` and set the three environment variables from its output in the shell that runs the game build. Omit `-Revision` to resolve the latest commit, or pass a SHA from the workflow log to reproduce a specific run.

## Sources and notices

- The bootstrap verifies the checked-out SHA and uses upstream's packaging targets, which include its third-party notices. Consult WindEngine for its source and distribution terms. [Upstream third-party notices](https://github.com/YingFengTingYu/WindEngine/blob/HEAD/licenses/README.md)
- The D3D12 and Vulkan render-effect fixes are part of upstream WindEngine. [Upstream render-effect changes](https://github.com/YingFengTingYu/WindEngine/commit/cfc014a)
