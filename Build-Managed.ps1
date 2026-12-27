param([string]$GameDirectory = '')

$ErrorActionPreference = 'Stop'
$GameDirectory = & (Join-Path $PSScriptRoot 'tools\Find-Melvor2Game.ps1') -GameDirectory $GameDirectory
$buildDir = Join-Path $PSScriptRoot 'build'
$srcDir=Join-Path $PSScriptRoot 'src'
$gameDataDir = Join-Path $GameDirectory 'data_GamesByMalcs.Melvor2_windows_x86_64'
New-Item -Path $buildDir -ItemType Directory -Force | Out-Null
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$parseOpts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::Latest)
$csFiles = Get-ChildItem -LiteralPath $srcDir -Filter '*.cs' | Sort-Object Name
$syntaxTrees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($csFile in $csFiles) {
    $csSource = Get-Content -LiteralPath $csFile.FullName -Raw
    $sourceText = [Microsoft.CodeAnalysis.Text.SourceText]::From($csSource, [System.Text.Encoding]::UTF8)
    $syntaxTrees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText, $parseOpts, $csFile.FullName))
}

$refs = New-Object System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]
$harmonyDll = Join-Path $PSScriptRoot 'deps\0Harmony.dll'
if (-not (Test-Path -LiteralPath $harmonyDll)) {
    $harmonyDll = Join-Path (Join-Path $GameDirectory 'Melvor2Mods') '0Harmony.dll'
}
if (-not (Test-Path -LiteralPath $harmonyDll)) {
    throw "Missing 0Harmony.dll (checked $PSScriptRoot\deps and $GameDirectory\Melvor2Mods)"
}
$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($harmonyDll))

# Add all managed DLLs from the game's .NET 10 runtime & game folder
foreach ($dllFile in Get-ChildItem -LiteralPath $gameDataDir -Filter '*.dll') {
    $fs = [System.IO.File]::OpenRead($dllFile.FullName)
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($fs)
        if ($pe.HasMetadata -and $null -ne $pe.PEHeaders.CorHeader) {
            $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dllFile.FullName))
        }
    }
    catch {
        # Ignore native-only DLLs
    }
    finally {
        $fs.Dispose()
    }
}

$compOpts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary
).WithOptimizationLevel(
    [Microsoft.CodeAnalysis.OptimizationLevel]::Release
).WithPlatform(
    [Microsoft.CodeAnalysis.Platform]::X64
).WithNullableContextOptions(
    [Microsoft.CodeAnalysis.NullableContextOptions]::Enable
)

[Microsoft.CodeAnalysis.SyntaxTree[]]$trees = $syntaxTrees.ToArray()
[Microsoft.CodeAnalysis.MetadataReference[]]$metaRefs = $refs.ToArray()

$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'Melvor2MultiSkillMod',
    $trees,
    $metaRefs,
    $compOpts)

$modOutDll = Join-Path $buildDir 'Melvor2MultiSkillMod.dll'
$modOutPdb = Join-Path $buildDir 'Melvor2MultiSkillMod.pdb'
$resources = [System.Collections.Generic.List[Microsoft.CodeAnalysis.ResourceDescription]]::new()
foreach ($entry in @{
    'Melvor2MultiSkill.GeistMono.ttf' = 'GeistMono.ttf'
    'Melvor2MultiSkill.GeistMono-OFL.txt' = 'GeistMono-OFL.txt'
    'Melvor2MultiSkill.HandwrittenSymbols.ttf' = 'HandwrittenSymbols.ttf'
    'Melvor2MultiSkill.HandwrittenSymbols-OFL.txt' = 'HandwrittenSymbols-OFL.txt'
}.GetEnumerator()) {
    $asset = Join-Path (Join-Path $PSScriptRoot 'assets') $entry.Value
    if (-not (Test-Path -LiteralPath $asset)) { throw "Missing $asset" }
    $openAsset = { [System.IO.File]::OpenRead($asset) }.GetNewClosure()
    $resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new(
        $entry.Key, [System.Func[System.IO.Stream]]$openAsset, $true))
}
$emitOpts = [Microsoft.CodeAnalysis.Emit.EmitOptions]::new().WithDebugInformationFormat(
    [Microsoft.CodeAnalysis.Emit.DebugInformationFormat]::PortablePdb)
$peStream = [System.IO.File]::Create($modOutDll)
$pdbStream = [System.IO.File]::Create($modOutPdb)
try {
    $emitResult = $compilation.Emit($peStream, $pdbStream, $null, $null, $resources, $emitOpts)
}
finally {
    $peStream.Dispose()
    $pdbStream.Dispose()
}

foreach ($diag in $emitResult.Diagnostics) {
    if ($diag.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Error -or
        $diag.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Warning) {
        Write-Host $diag.ToString()
    }
}

if (-not $emitResult.Success) {
    throw 'Roslyn compilation failed.'
}


Write-Output ("Managed compilation succeeded. Warnings: " + @($emitResult.Diagnostics | Where-Object { $_.Severity -eq "Warning" }).Count + ". Errors: 0.")
