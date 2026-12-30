# Compile local copies of public single-file C# examples. Never execute their code.
param(
    [Parameter(Mandatory)][string]$HelloDirectory,
    [string[]]$Samples=@("Core","Memory","Collections","Numerics","Strings","Maths","Localization","Concurrency","Logging","Glfw","Sdl","SdlImage","SdlTtf")
)
$ErrorActionPreference="Stop"
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$work=[IO.Directory]::CreateTempSubdirectory("openbrutal-samples-").FullName
$project=Join-Path $work "Check.csproj"
$reference=[Security.SecurityElement]::Escape("$root/src/OpenBrutal.Compatibility/OpenBrutal.Compatibility.csproj")
$logging=[Security.SecurityElement]::Escape("$root/src/OpenBrutal.Compatibility.Logging/OpenBrutal.Compatibility.Logging.csproj")
$glfw=[Security.SecurityElement]::Escape("$root/src/OpenBrutal.Compatibility.Glfw/OpenBrutal.Compatibility.Glfw.csproj")
$compiler=[Security.SecurityElement]::Escape("$root/src/OpenBrutal.Generators/OpenBrutal.Generators.csproj")
$sdl=[Security.SecurityElement]::Escape("$root/src/OpenBrutal.Compatibility.Sdl/OpenBrutal.Compatibility.Sdl.csproj")
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="$reference" />
    <ProjectReference Include="$logging" />
    <ProjectReference Include="$glfw" />
    <ProjectReference Include="$sdl" />
    <ProjectReference Include="$compiler" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $project -Encoding utf8
Write-Output "Compile-only workspace $work"
# These projects need only SDK packs. Restore once from the empty local source.
dotnet restore $project --source $work -m:1 -v:minimal
if ($LASTEXITCODE) { throw "Sample restore failed" }
foreach ($name in $Samples) {
    if ($name -notmatch '^[A-Za-z0-9]+$') { throw "Invalid sample name" }
    $path=Join-Path $HelloDirectory "Hello$name.cs"
    $body=Get-Content -LiteralPath $path -Raw
    $body -replace '(?m)^#:(package|property) .*$', '' |
        Set-Content -LiteralPath (Join-Path $work "Sample.cs") -Encoding utf8
    dotnet build $project -p:UseSharedCompilation=false --no-restore -c Release -m:1 --nologo -v:q
    if ($LASTEXITCODE) { throw "Hello$name failed to compile" }
    Write-Output "PASS Hello$name"
}
