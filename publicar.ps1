# Publica a versão compilada no canal de atualizações. O ledz instalado avisa sozinho.
# Uso: .\publicar.ps1 -Novidades "primeira novidade", "segunda novidade" -News "first", "second"
param([string[]]$Novidades = @(), [string[]]$News = @(), [string]$Canal = (Join-Path $env:LOCALAPPDATA 'ledz\atualizacoes'))
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1') | Out-Null
$exe = Join-Path $PSScriptRoot 'bin\ledz.exe'
$v = [Reflection.AssemblyName]::GetAssemblyName($exe).Version
$versao = if ($v.Build -gt 0) { $v.ToString(3) } else { $v.ToString(2) }
New-Item -ItemType Directory -Force $Canal | Out-Null
# O programa vai primeiro; versao.txt por último, para ninguém ver o anúncio antes do arquivo.
Copy-Item $exe (Join-Path $Canal 'ledz.exe') -Force
$hash = (Get-FileHash (Join-Path $Canal 'ledz.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
$linhas = @("versao=$versao", "sha256=$hash") + ($Novidades | ForEach-Object { "novidade=$_" }) + ($News | ForEach-Object { "news=$_" })
$tmp = Join-Path $Canal 'versao.tmp'
[IO.File]::WriteAllText($tmp, ($linhas -join "`r`n") + "`r`n", (New-Object Text.UTF8Encoding $false))
Move-Item $tmp (Join-Path $Canal 'versao.txt') -Force
# Dentro de um app empacotado, o Windows desvia a pasta para uma cópia que só esse app vê.
$desvio = Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Packages\*\LocalCache\Local\ledz\atualizacoes\versao.txt') -ErrorAction Ignore
if ($desvio) { throw "A publicação foi desviada para $($desvio[0].FullName). Rode este script num terminal do Windows." }
Write-Output "Publicada a versão $versao em $Canal"