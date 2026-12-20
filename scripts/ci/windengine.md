# WindEngine packages on clean CI hosts

Most jobs restore the version from `Directory.Build.props` directly from NuGet.org. Linux needs the cross-publishing scripts, and Windows Legacy and WP7 use source-only hosts. For these jobs the workflow resolves the matching release tag to a commit once and builds an isolated feed. With `0.1.0-preview.1`, the WP7 and Windows Legacy jobs use [the source fix for gamepad indexing](https://github.com/YingFengTingYu/WindEngine/commit/c6ce09cf4ea4c55d2fa4e7bb9acdf5e9de75c16f). To reproduce them locally, pass `-Revision c6ce09cf4ea4c55d2fa4e7bb9acdf5e9de75c16f` to the bootstrap script.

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
| `WindowsLegacy` | Windows x64, PowerShell 7, .NET 10 and the .NET Framework 3.5 reference pack |
| `WP7` | Windows x64, PowerShell 7.6+, .NET 10, 7-Zip and the Windows Phone 7.1 SDK references |
| `Vita` | Windows x64, PowerShell 7.3+, .NET 11.0.101 and the NativeAOT Vita 11.0.1-dev.3 workload |
| `Linux` | Windows x64, Git, PowerShell 7.2+, .NET 11 SDK and Python |
| `Switch` | Windows x64, PowerShell 7.2+, .NET 11.0.101 and the local libnx workload |
| `Android` | Same tools, plus the Android workload and its Java/Android SDK prerequisites |
| `iOS` | macOS, compatible Xcode, the iOS workload, Git and PowerShell 7.2+ |
| `macOS` | macOS, compatible Xcode, the macOS workload, Git and PowerShell 7.2+ |
| `visionOS` | Apple Silicon, Xcode 27.2 with both visionOS SDKs, .NET 10 and 11.0.100, Git, Python 3 and PowerShell 7.2+. Run [setup-visionos.sh](setup-visionos.sh) before the [engine bootstrap](../../DEVELOPMENT.md#visionos-客户端). |
| `OpenHarmony` | Git, PowerShell 7.2+, .NET 10 or compatible later SDK |

Platform publication can need additional tools, such as Windows Native AOT tools or the OpenHarmony compiler and SDK. The action builds the managed host packages without those publication toolchains.

Windows Legacy and WP7 build their hosts from the action's `source` output. They use the feed for the modern client and WindPack. The Legacy job downloads the .NET 3.5 reference pack from NuGet. The WP7 job reads the framework and XNA archives from the English SDK ISO, verifies their SHA-256 digests and extracts the reference assemblies on the runner. The XAP contains only the application and its runtime dependencies.

The Linux jobs call WindEngine’s `build/prepare-linux-publish-sdk.ps1` and `build/publish-nativeaot.ps1` for each glibc and musl target. The Switch job installs the private CLI before building the engine and calls `dotnet publish platforms/Flipside.Switch.Homebrew -c Release`. The job downloads [the prebuilt .NET 11 workload](https://github.com/YingFengTingYu/NativeAOT_libnx/releases/download/v11.0.1-preview.4/NativeAOT.Libnx.Workload.win-x64.zip) and checks the SHA-256 pinned in the workflow.

The action exports `WindEngineVersion`, `RestoreConfigFile` and `NUGET_PACKAGES` to later steps. A normal `dotnet restore`, build or publish uses the job's isolated feed. The `feed` and `nuget-config` action outputs are available for explicit integrations.

To run the bootstrap outside Actions, invoke `pwsh ./scripts/ci/bootstrap-windengine.ps1 -Platform Windows` and set the three environment variables from its output in the shell that runs the game build. Omit `-Revision` to resolve the version pinned in the project, or pass a SHA from the workflow log to reproduce a specific run.

## Sources and notices

- The bootstrap verifies the checked-out SHA and uses upstream's packaging targets, which include its third-party notices. Consult WindEngine for its source and distribution terms. [Upstream third-party notices](https://github.com/YingFengTingYu/WindEngine/blob/HEAD/licenses/README.md)
- The D3D12 and Vulkan render-effect fixes are part of upstream WindEngine. [Upstream render-effect changes](https://github.com/YingFengTingYu/WindEngine/commit/cfc014a)
