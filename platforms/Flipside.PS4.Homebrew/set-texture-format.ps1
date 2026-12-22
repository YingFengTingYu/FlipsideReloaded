#requires -Version 7.3
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidateSet('rgba8888','bc3','bc7')][string]$Format
)
$ErrorActionPreference = 'Stop'
if ([IO.Path]::GetFullPath($Source) -eq [IO.Path]::GetFullPath($Destination)) { throw 'Stage the PS4 manifest separately.' }
$manifest = [System.Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText($Source))
if (!$manifest.ContainsKey('textureFormat')) { throw 'No default textureFormat in the Flipside manifest.' }
$manifest.set_Item('textureFormat', [System.Text.Json.Nodes.JsonValue]::Create($Format.ToLowerInvariant()))
$text = $manifest.ToJsonString()
if (!(Test-Path -LiteralPath $Destination) -or [IO.File]::ReadAllText($Destination) -cne $text) {
    [IO.File]::WriteAllText($Destination, $text)
}
