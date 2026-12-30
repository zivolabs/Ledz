# Compila o ledz com o compilador C# que ja vem no Windows (.NET Framework 4.x).
# Nao precisa instalar nada. Resultado: bin\ledz.exe
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
$exe = Join-Path $out 'ledz.exe'
$cscArgs = @('/nologo', '/target:winexe', '/optimize+', '/codepage:65001', '/platform:anycpu',
    "/out:$exe", "/win32icon:$(Join-Path $PSScriptRoot 'ledz.ico')", "/resource:$(Join-Path $PSScriptRoot 'ledz.ico'),ledz.ico", '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll')
# A pagina do telefone, ja comprimida (fone\gerar.py). O nome depois do = e o que src\Phone.cs procura.
$fone = @{ 'fone.html.gz' = 'fone.html'; 'three.min.js.gz' = 'fone.three.js'; 'pc.js.gz' = 'fone.pc.js'; 'pc.bin.gz' = 'fone.pc.bin'; 'fotos.js.gz' = 'fone.fotos.js'; 'letra.woff2.gz' = 'fone.woff2'; 'icone.png.gz' = 'fone.png'; 'ledz.apk' = 'fone.apk' }
$cscArgs += $fone.Keys | ForEach-Object { "/resource:$(Join-Path $PSScriptRoot "fone\pronto\$_"),$($fone[$_])" }
$cscArgs += Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter *.cs | ForEach-Object { $_.FullName }
& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw 'Falha na compilacao' }
Write-Output "Pronto: $exe"
