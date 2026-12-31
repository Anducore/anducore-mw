# Install-LocalDB.ps1 — instala SQL Server LocalDB e cria a instância do MediaWorks.
# Execute como ADMINISTRADOR (botão direito → Executar com PowerShell, ou:
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Install-LocalDB.ps1
# em um terminal elevado).

$ErrorActionPreference = 'Stop'
$setupDir = Join-Path $PSScriptRoot '..\_setup'
$ssei     = Join-Path $setupDir 'SSEI.exe'
$mediaDir = Join-Path $setupDir 'localdb'
$msi      = Join-Path $mediaDir 'SqlLocalDB.msi'

if (Test-Path "$env:ProgramFiles\Microsoft SQL Server\150\LocalDB\Binn\sqlservr.exe") {
    Write-Host "LocalDB já instalado." -ForegroundColor Green
} else {
    if (-not (Test-Path $msi)) {
        Write-Host "Baixando mídia do LocalDB via SSEI..." -ForegroundColor Cyan
        Write-Host "(Se o instalador abrir uma janela, escolha: Baixar mídia → LocalDB → pasta _setup\localdb)"
        Start-Process -FilePath $ssei -ArgumentList '/Action=Download',"/MediaPath=$mediaDir",'/MediaType=LocalDB' -Wait
    }
    if (-not (Test-Path $msi)) {
        $msi = Get-ChildItem $mediaDir -Recurse -Filter 'SqlLocalDB.msi' -ErrorAction SilentlyContinue |
               Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $msi -or -not (Test-Path $msi)) {
        throw "SqlLocalDB.msi não encontrado em $mediaDir — baixe a mídia LocalDB no SSEI e rode de novo."
    }
    Write-Host "Instalando SqlLocalDB.msi..." -ForegroundColor Cyan
    $p = Start-Process msiexec.exe -ArgumentList '/i',"`"$msi`"",'/qn','IACCEPTSQLLOCALDBLICENSETERMS=YES' -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "msiexec falhou: $($p.ExitCode)" }
}

$sqllocaldb = "$env:ProgramFiles\Microsoft SQL Server\150\Tools\Binn\SqlLocalDB.exe"
if (-not (Test-Path $sqllocaldb)) {
    $sqllocaldb = (Get-ChildItem "$env:ProgramFiles\Microsoft SQL Server" -Recurse -Filter SqlLocalDB.exe -ErrorAction SilentlyContinue |
                   Select-Object -First 1 -ExpandProperty FullName)
}
& $sqllocaldb create MSSQLLocalDB 2>$null | Out-Null
& $sqllocaldb start MSSQLLocalDB | Out-Null
Write-Host "LocalDB pronto: (localdb)\MSSQLLocalDB" -ForegroundColor Green
Write-Host "Abra o MediaWorks → Arquivo → Novo catálogo → 'SQL Server LocalDB (local)'"
