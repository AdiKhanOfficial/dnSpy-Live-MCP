param([switch]$Write)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
Add-Type -AssemblyName PresentationFramework
$dll = "$repo/.build/dnSpy/Extensions/dnSpy.Extension.MCP/bin/Release/net48/dnSpy.Extension.MCP.x.dll"
$asm = [Reflection.Assembly]::LoadFrom($dll)
$type = $asm.GetType('dnSpy.Extension.MCP.Server.McpToolHandler',$true)
$handler = [Activator]::CreateInstance($type,[object[]]@($null,$null))
$tools = ($handler.ListTools().ToString() | ConvertFrom-Json).tools
if ($tools.Count -ne 55 -or ($tools.name | Sort-Object -Unique).Count -ne 55) {throw 'Unexpected tool catalog'}
$writes = $type.GetField('writes',[Reflection.BindingFlags]'NonPublic,Static').GetValue($null)
$policy = $type.GetMethod('RequiresApproval',[Reflection.BindingFlags]'NonPublic,Static')
if (!$handler.ReadOnly) {throw 'Expected Read only by default'}
$doc = @('# Tool reference','','Generated from the compiled extension by [catalog.ps1](../scripts/catalog.ps1). Names are case-sensitive. Required arguments are bold. Types follow the JSON schema. An empty argument list means use an empty object.','','**Write** means blocked under Read only. **Read/UI** can still navigate or change the active tab. Screen capture requires consent except in Auto approve all.','','Every schema also accepts an optional `ui` object. The relevant navigation calls can use `followAI`, `activateWindow`, `openTab`, `expandTree`, `highlight`, `highlightColor` and `highlightDurationMs`. Support varies by call.','','| Tool | Access | Arguments | Purpose |','|---|---|---|---|')
foreach ($t in $tools) {
    $name = $t.name
    $mode = if ($writes -contains $name) {'Write'} else {'Read/UI'}
    foreach ($p in 0..3) {
        $actual = $policy.Invoke($null,[object[]]@([int]$p,[string]$name))
        $expected = $p -eq 2 -or ($p -eq 1 -and $mode -eq 'Write') -or ($p -ne 3 -and $name -eq 'capture_window')
        if ($actual -ne $expected) {throw "Policy mismatch for $name"}
    }
    $fields = foreach ($field in $t.inputSchema.properties.PSObject.Properties) {
        if ($field.Name -eq 'ui') {continue}
        $label = '`'+$field.Name+'` '+$field.Value.type
        if ($t.inputSchema.required -contains $field.Name) {'**'+$label+'**'} else {$label}
    }
    $doc += '| `'+$name+'` | '+$mode+' | '+($fields -join ', ')+' | '+$t.description.Replace('|','\|')+' |'
}
$doc += @('','## Reading the results','','- For method overloads verify the declaring type and signature. Some legacy tools match the first name or partial match. Use a separate copy and avoid ambiguous edits.','- Caller and callee searches scan loaded IL. The graph lists direct edges only. Dynamic calls and reflection can be missing. Results are capped at 500 rows.','- Line and column numbers start at 1. The active tab must have a text viewer.','- Native dialogs open asynchronously. Wait for the editor, check diagnostics and verify the output before saving. Native history does not cover every direct assembly edit.','- The preview compares lines at matching positions. Inserting a line may show many changes.','- To inspect the complete schema, request tools/list in an authenticated SSE session.')
$file = Join-Path $repo 'docs/tools.md'
$content = ($doc -join "`n")+"`n"
if ($Write) {[IO.File]::WriteAllText($file,$content)}
elseif ([IO.File]::ReadAllText($file).Replace("`r`n","`n") -cne $content) {throw 'Catalog changed. Regenerate with -Write.'}
Write-Host '55 unique tools and 220 approval checks passed.'
