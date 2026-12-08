[CmdletBinding()]
param(
    [string]$Url = "https://localhost:5081",
    [string]$Pin
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

function Convertir-SecureStringATexto {
    param([Security.SecureString]$Segura)
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Segura)
    try {
        return [Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr)
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
}

if (-not $Pin) {
    $segura = Read-Host -AsSecureString "PIN administrativo"
    $Pin = Convertir-SecureStringATexto $segura
}
else {
    Write-Host "Advertencia: el PIN se pasó por línea de comandos." -ForegroundColor Yellow
}

try {
    $login = Invoke-RestMethod `
        -Method Post `
        -Uri "$Url/api/admin/login" `
        -ContentType "application/json; charset=utf-8" `
        -Body ([Text.Encoding]::UTF8.GetBytes((@{ pin = $Pin } | ConvertTo-Json))) `
        -TimeoutSec 15
}
catch {
    Write-Host "No se pudo iniciar sesión administrativa en $Url." -ForegroundColor Red
    Write-Host $_.Exception.Message
    if ($_.ErrorDetails.Message) {
        Write-Host $_.ErrorDetails.Message
    }
    Write-Host "Si el error es de certificado, instale la CA o use -Url http://127.0.0.1:5080 (solo desde la laptop)."
    exit 1
}

try {
    $respaldo = Invoke-RestMethod `
        -Method Post `
        -Uri "$Url/api/admin/respaldo" `
        -Headers @{ "X-Comedor-Token" = $login.token } `
        -TimeoutSec 120

    Write-Host "Respaldo creado correctamente." -ForegroundColor Green
    Write-Host "  Ruta: $($respaldo.ruta)"
    Write-Host "  Tamaño: $($respaldo.tamanoBytes) bytes"
    Write-Host "  Fecha: $($respaldo.fecha)"
}
catch {
    Write-Host "No se pudo crear el respaldo." -ForegroundColor Red
    Write-Host $_.Exception.Message
    if ($_.ErrorDetails.Message) {
        Write-Host $_.ErrorDetails.Message
    }
    exit 1
}
