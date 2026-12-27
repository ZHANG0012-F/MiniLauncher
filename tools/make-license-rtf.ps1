# 把 installer\license.txt 转成 WiX 使用的 license.rtf（ASCII 安全，中文走 \uNNNN? ）
# 用法：pwsh -File tools\make-license-rtf.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src  = Join-Path $root 'installer\license.txt'
$dst  = Join-Path $root 'installer\license.rtf'

$text = [IO.File]::ReadAllText($src, [Text.Encoding]::UTF8)
$text = $text -replace "`r`n", "`n"

$sb = [Text.StringBuilder]::new()
[void]$sb.Append('{\rtf1\ansi\ansicpg936\deff0')
[void]$sb.Append('{\fonttbl{\f0\fswiss\fcharset134 Microsoft YaHei;}}')
[void]$sb.Append('\viewkind4\uc1\pard\f0\fs20 ')

foreach ($ch in $text.ToCharArray()) {
    $c = [int][char]$ch
    if ($ch -eq "`n") {
        [void]$sb.Append('\par' + "`n")
    } elseif ($ch -eq "`t") {
        [void]$sb.Append('\tab ')
    } elseif ($ch -eq '\') {
        [void]$sb.Append('\\')
    } elseif ($ch -eq '{') {
        [void]$sb.Append('\{')
    } elseif ($ch -eq '}') {
        [void]$sb.Append('\}')
    } elseif ($c -ge 32 -and $c -lt 127) {
        [void]$sb.Append($ch)
    } else {
        $code = if ($c -gt 32767) { $c - 65536 } else { $c }
        [void]$sb.Append('\u' + $code + '?')
    }
}
[void]$sb.Append('}')

[IO.File]::WriteAllText($dst, $sb.ToString(), [Text.Encoding]::ASCII)
"written: $dst  ($((Get-Item $dst).Length) bytes)"
