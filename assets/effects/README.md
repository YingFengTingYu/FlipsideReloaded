# Race sprite effects

The client loads the `RaceSpriteEffects` WindFX resource. The precompiled binary contains D3D9, D3D11, D3D12, Vulkan, OpenGL, OpenGL ES 3, WebGL 2, Metal, WebGPU, GXM, and Deko3D variants. The runtime can use its software compositor when render-target or effect support is unavailable.

The game uses the same WindFX and blend modes across backends. Upstream's D3D12 and Vulkan effect pipelines honor the active draw mode. The Vulkan driver keeps each batch's parameters until the recorded draws finish. [Upstream render-effect changes](https://github.com/YingFengTingYu/WindEngine/commit/cfc014a)

Use the same WindEngine development version for the platform and its graphics packages, including WindEngine.Graphics.Direct3D12 and WindEngine.Graphics.Vulkan.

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
| `LightInfo.xyzw` | Pane-relative light registration X and Y, integer sample radius, and column of the measured count |
| `CoverageClip` | First included and first excluded pane pixels, in left, top, right, bottom order |
| `LightSprite` | Signed sprite registration offsets and unscaled width and height |
| `LightTransform` | Rows of the inverse linear transform from pane deltas to sprite-local pixels |

- `White` samples the submitted sprite and blends its premultiplied RGB toward its alpha. It multiplies the result by the premultiplied vertex tint so Normal, Additive, and Screen drawing preserve their blend behavior.
- `Lighten` reads the staged backdrop in the left pane and the transformed, tinted source at the corresponding position in the right pane. It emits premultiplied foreground for a Normal source-over draw onto the backdrop.
- `Measure` samples the accumulated scene once per light. If the center qualifies, it counts bright pixels in the clipped square. It writes the count as three little-endian bytes in RGB with opaque alpha on the top row of the staging texture's left pane.
- `Coverage` divides the count by the area of the full square. It scales around the registration point and samples the raw sprite staged at the upper left of the right pane. Lights sharing this sprite may be measured together until a sample square touches the draw bounds of an earlier light. Draw the group in order with Screen blending before measuring a dependent light or drawing other content.
- `Present` clamps sampling to the logical pane's edge pixels when its allocated scene texture is larger. This keeps window resizing and display scaling from mixing texels outside the pane into the result.
