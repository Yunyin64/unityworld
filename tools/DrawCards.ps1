param([Parameter(Mandatory, ValueFromRemainingArguments)][string[]]$Tags)
$ErrorActionPreference = 'Stop'
$game = [Reflection.Assembly]::LoadFrom("$PSScriptRoot/../UnityWorld/bin/Debug/net8.0/UnityWorld.dll")
if (-not ('DrawCards' -as [type])) { Add-Type -Path "$PSScriptRoot/DrawCards.cs" -ReferencedAssemblies $game.Location,'System.Linq','System.Collections' -CompilerOptions '/nowarn:1701,1702' }
[UnityWorld.Game.Data.CardDefineMgr]::new("$PSScriptRoot/../UnityWorld/Data/Card").Load()
[DrawCards]::ByTag($Tags) | Select-Object ID, DisplayName, Desc
