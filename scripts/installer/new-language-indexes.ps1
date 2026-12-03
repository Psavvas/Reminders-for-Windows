param(
    [Parameter(Mandatory)][string]$MakePri,
    [Parameter(Mandatory)][string]$SourceIndex,
    [Parameter(Mandatory)][string]$Manifest,
    [Parameter(Mandatory)][string]$OutputDir
)

$ErrorActionPreference = 'Stop'
$dump = Join-Path $OutputDir 'full.pri.xml'
$result = @(& $MakePri dump /if $SourceIndex /of $dump /dt detailed /o 2>&1)
if ($LASTEXITCODE -ne 0) { $result | Write-Host; throw 'MakePri could not read the portable resource index.' }
$source = [xml]::new()
$source.PreserveWhitespace = $true
$source.Load($dump)
$primaryMap = $source.SelectSingleNode('//ResourceMap[@primary="true"]')
if (-not $primaryMap) { throw 'The portable resource index has no primary map.' }
$indexName = $primaryMap.GetAttribute('name')
$strings = "//ResourceMap[@primary='true']/ResourceMapSubtree[@name='Resources']"

# Filter only the app's UI strings. Keep compiled XAML, assets and framework resources.
$config = Join-Path $PSScriptRoot 'installer-priconfig.xml'
[xml]$manifestXml = Get-Content -LiteralPath $Manifest -Raw
$files = [Collections.Generic.List[string]]::new()
$options = [Collections.Generic.List[string]]::new()
$fullSize = (Get-Item -LiteralPath $SourceIndex).Length
foreach ($entry in $manifestXml.Package.Resources.Resource) {
    $tag = $entry.Language
    $language = $tag.ToUpperInvariant()
    $variant = [xml]$source.CloneNode($true)
    $localizedCandidates = $variant.SelectNodes("$strings//Candidate[QualifierSet/Qualifier[@name='Language' and @value='$language']]")
    if ($localizedCandidates.Count -eq 0) { throw "The portable resource index has no strings for $tag." }
    foreach ($candidate in $variant.SelectNodes("$strings//Candidate[QualifierSet/Qualifier[@name='Language' and not(@value='EN-US' or @value='$language')]]")) {
        [void]$candidate.ParentNode.RemoveChild($candidate)
    }
    $variant.Save((Join-Path $OutputDir 'Reminders.pri.xml'))
    $index = Join-Path $OutputDir "$tag.pri"
    $result = @(& $MakePri new /pr $OutputDir /cf $config /in $indexName /of $index /o 2>&1)
    if ($LASTEXITCODE -ne 0) { $result | Write-Host; throw "MakePri could not create the $tag installer index." }
    $size = (Get-Item -LiteralPath $index).Length
    if ($size -ge $fullSize) { throw "The $tag resource index ($size bytes) did not shrink from the full index ($fullSize bytes)." }
    Write-Host "App resources for ${tag}: $size bytes ($($fullSize - $size) bytes saved)."
    # Keep the Chinese option readable even without Windows' supplemental CJK fonts.
    $label = if ($tag -eq 'zh-cn') { 'Simplified Chinese' } else { [Globalization.CultureInfo]::GetCultureInfo($tag).NativeName }
    $label = $label.Replace("'", "''")
    $options.Add(("  AddAppLanguage('{0}', '{1}');" -f $tag, $label))
    $files.Add(('Source: "{0}"; DestDir: "{{app}}"; DestName: "Reminders.pri"; Flags: ignoreversion; Check: InstallLanguage(''{1}'')' -f $index, $tag))
}
foreach ($tag in @($manifestXml.Package.Resources.Resource.Language) + 'all') {
    $marker = Join-Path $OutputDir "$tag.txt"
    Set-Content -LiteralPath $marker -Value $tag -Encoding ascii -NoNewline
    $files.Add(('Source: "{0}"; DestDir: "{{app}}"; DestName: "installed-language.txt"; Flags: ignoreversion; Check: InstallLanguage(''{1}'')' -f $marker, $tag))
}
Set-Content -LiteralPath (Join-Path $OutputDir 'language-files.iss') -Value $files -Encoding utf8BOM
Set-Content -LiteralPath (Join-Path $OutputDir 'language-options.iss') -Value $options -Encoding utf8BOM
