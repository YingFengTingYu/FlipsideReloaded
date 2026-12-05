# Race sprite effects

The client loads the `RaceSpriteEffects` WindFX resource. The precompiled binary contains D3D9, D3D11, D3D12, Vulkan, OpenGL, OpenGL ES 3, WebGL 2, Metal, WebGPU, and Deko3D variants. The runtime can use its software compositor when render-target or effect support is unavailable.

The game uses the same WindFX and blend modes across backends. Upstream's D3D12 and Vulkan effect pipelines honor the active draw mode. The Vulkan driver keeps each batch's parameters until the recorded draws finish. [Upstream render-effect changes](https://github.com/YingFengTingYu/WindEngine/commit/cfc014a)

For local builds that explicitly select WindEngine `0.1.0-dev.62`, the fixes are available in the matching `0.1.0-dev.63` driver packages. To recreate those legacy packages, place the WindEngine checkout containing commit `6e7bc0b` next to Flipside. Run these commands from Flipside in PowerShell.

```powershell
$versions = (Resolve-Path tools/content/EffectDriverPackages.targets).Path
foreach ($driver in 'Vulkan', 'Direct3D12') {
    dotnet pack "../WindEngine/src/graphics/WindEngine.$driver/WindEngine.$driver.csproj" -c Release "-p:CustomAfterMicrosoftCommonTargets=$versions" -o ../WindEngine/artifacts/packages
}
```

Compile the Slang source and WindFX descriptor on a Windows x64 machine with the matching WindPack version.

```powershell
./tools/content/build_effects.ps1
./tools/content/build_effects.ps1 -WindPack 'C:/path/WindEngine.Pack.dll' -OutputDirectory 'C:/temp/effects'
```

All constants occupy a float4 register. The caller can use `SetFloat` and `SetVector2` for the leading components.

| Constant | Meaning |
| --- | --- |
| `WhiteAmount.x` | Fraction from 0 to 1 toward white with the original alpha |
| `PaneSize.xy`, `PaneSize.zw`, `AtlasSize.xy` | Logical pane, scene texture and staging texture sizes in pixels |
| `LightInfo.xyz` | Pane-relative light registration X and Y and integer sample radius |
| `CoverageClip` | First included and first excluded pane pixels, in left, top, right, bottom order |
| `LightSprite` | Signed sprite registration offsets and unscaled width and height |
| `LightTransform` | Rows of the inverse linear transform from pane deltas to sprite-local pixels |

- `White` samples the submitted sprite and blends its premultiplied RGB toward its alpha. It multiplies the result by the premultiplied vertex tint so Normal, Additive, and Screen drawing preserve their blend behavior.
- `Lighten` reads the staged backdrop in the left pane and the transformed, tinted source at the corresponding position in the right pane. It emits premultiplied foreground for a Normal source-over draw onto the backdrop.
- `Coverage` checks the light center, counts bright samples in its clipped square, and divides by the area of the full square. It scales around the registration point and samples the raw sprite staged at the upper left of the right pane. Draw the result with Screen blending.
- `Present` clamps sampling to the logical pane's edge pixels when its allocated scene texture is larger. This keeps window resizing and display scaling from mixing texels outside the pane into the result.
