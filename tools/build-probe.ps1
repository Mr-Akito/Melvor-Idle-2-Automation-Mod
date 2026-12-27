param([string]$probe = (Join-Path $HOME "probe"))
$ErrorActionPreference = 'Stop'
$api = Join-Path $HOME 'godot/Godot_v4.7.2-stable_mono_linux_x86_64/GodotSharp/Api/Debug/GodotSharp.dll'
$bin = Join-Path $probe '.godot/mono/temp/bin/Debug'
New-Item -ItemType Directory -Path $bin -Force | Out-Null
Add-Type -LiteralPath (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -LiteralPath (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$refs = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($ref in 'System.Private.CoreLib.dll','System.Runtime.dll','System.Console.dll','System.Collections.dll','System.Linq.dll','System.Runtime.Loader.dll','System.Threading.Tasks.dll') {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $PSHOME $ref)))
}
$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($api))
[Microsoft.CodeAnalysis.SyntaxTree[]]$source = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $probe 'HudProbe.cs')), $null, (Join-Path $probe 'HudProbe.cs')))
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithAllowUnsafe($true)
$build = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('HudProbe',$source,$refs,$opts)
$out = [IO.File]::Create((Join-Path $bin 'HudProbe.dll'))
try { $result = $build.Emit($out) } finally { $out.Dispose() }
if (!$result.Success) { $result.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString; throw "HUD harness did not compile" }
Copy-Item -LiteralPath $api -Destination $bin -Force
Copy-Item -LiteralPath (Join-Path (Split-Path $api) 'GodotSharpEditor.dll') -Destination $bin -Force
Set-Content -LiteralPath (Join-Path $bin 'HudProbe.runtimeconfig.json') -Encoding utf8 -Value '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
"probe built"
