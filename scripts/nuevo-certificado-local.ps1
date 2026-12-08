[CmdletBinding()]
param(
    [string]$Nombre = $env:COMPUTERNAME,
    [string]$Ip,
    [int]$PuertoHttps = 5081,
    [int]$PuertoHttpLocal = 5080,
    [string]$CarpetaDatos = "C:\ProgramData\Comedor",
    [string]$Password,
    [switch]$NoInstalarCa,
    [switch]$Force
)

$ErrorActionPreference = "Stop"
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

function Test-EsAdministrador {
    $identidad = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identidad)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not $Ip) {
    $direccion = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
        Where-Object {
            $_.IPAddress -notlike "127.*" -and
            $_.IPAddress -notlike "169.254.*" -and
            $_.PrefixOrigin -ne "WellKnown" -and
            $_.AddressState -eq "Preferred"
        } |
        Sort-Object InterfaceIndex |
        Select-Object -First 1

    if (-not $direccion) {
        Write-Host "No se pudo detectar una IP local. Use -Ip 192.168.x.x." -ForegroundColor Red
        exit 1
    }

    $Ip = $direccion.IPAddress
}

$ipValida = $null
if (-not [System.Net.IPAddress]::TryParse($Ip, [ref]$ipValida)) {
    Write-Host "La IP '$Ip' no es válida." -ForegroundColor Red
    exit 1
}

if (-not $Password) {
    $bytes = New-Object byte[] 18
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $Password = [Convert]::ToBase64String($bytes).Replace('+', 'A').Replace('/', 'B').Substring(0, 20)
}

$carpetaCerts = Join-Path $CarpetaDatos "certs"
$carpetaConfig = Join-Path $CarpetaDatos "config"
$rutaCaCer = Join-Path $carpetaCerts "ca-comedor.cer"
$rutaCaPem = Join-Path $carpetaCerts "ca-comedor.pem"
$rutaPfx = Join-Path $carpetaCerts "comedor-servidor.pfx"
$rutaHttps = Join-Path $carpetaConfig "https.json"

New-Item -ItemType Directory -Force -Path $carpetaCerts | Out-Null
New-Item -ItemType Directory -Force -Path $carpetaConfig | Out-Null

if ((Test-Path -LiteralPath $rutaPfx) -and -not $Force) {
    Write-Host "Ya existe un certificado de servidor en '$rutaPfx'." -ForegroundColor Yellow
    Write-Host "Use -Force si desea reemplazarlo (los Android deberán confiar en la nueva CA)."
    exit 1
}

$codigo = @'
using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

public static class GeneradorCertificadosComedor
{
    public static void Generar(string nombre, string ip, string carpeta, string password)
    {
        Directory.CreateDirectory(carpeta);
        var ahora = DateTimeOffset.UtcNow;
        byte[] derCa;

        using (var rsaCa = RSA.Create())
        {
            rsaCa.KeySize = 2048;
            var solicitudCa = new CertificateRequest(
                "CN=Comedor CA local - " + nombre,
                rsaCa,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);

            solicitudCa.CertificateExtensions.Add(
                new X509BasicConstraintsExtension(true, false, 0, true));
            solicitudCa.CertificateExtensions.Add(
                new X509KeyUsageExtension(
                    X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign | X509KeyUsageFlags.DigitalSignature,
                    true));
            solicitudCa.CertificateExtensions.Add(
                new X509SubjectKeyIdentifierExtension(solicitudCa.PublicKey, false));

            using (var ca = solicitudCa.CreateSelfSigned(ahora.AddDays(-1), ahora.AddYears(10)))
            {
                derCa = ca.Export(X509ContentType.Cert);

                using (var rsaServidor = RSA.Create())
                {
                    rsaServidor.KeySize = 2048;
                    var solicitudServidor = new CertificateRequest(
                        "CN=" + nombre,
                        rsaServidor,
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pkcs1);

                    solicitudServidor.CertificateExtensions.Add(
                        new X509BasicConstraintsExtension(false, false, 0, false));
                    solicitudServidor.CertificateExtensions.Add(
                        new X509KeyUsageExtension(
                            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,
                            true));

                    var usos = new OidCollection();
                    usos.Add(new Oid("1.3.6.1.5.5.7.3.1"));
                    solicitudServidor.CertificateExtensions.Add(
                        new X509EnhancedKeyUsageExtension(usos, false));

                    var san = new SubjectAlternativeNameBuilder();
                    san.AddDnsName(nombre);
                    if (!string.Equals(nombre, "localhost", StringComparison.OrdinalIgnoreCase))
                    {
                        san.AddDnsName("localhost");
                    }

                    var direccion = IPAddress.Parse(ip);
                    san.AddIpAddress(direccion);
                    if (!direccion.Equals(IPAddress.Loopback))
                    {
                        san.AddIpAddress(IPAddress.Loopback);
                    }

                    solicitudServidor.CertificateExtensions.Add(san.Build());
                    solicitudServidor.CertificateExtensions.Add(
                        new X509SubjectKeyIdentifierExtension(solicitudServidor.PublicKey, false));

                    var serial = new byte[16];
                    using (var aleatorio = RandomNumberGenerator.Create())
                    {
                        aleatorio.GetBytes(serial);
                    }
                    serial[0] = (byte)(serial[0] & 0x7F);

                    using (var publicoServidor = solicitudServidor.Create(
                        ca,
                        ahora.AddDays(-1),
                        ahora.AddYears(2),
                        serial))
                    using (var servidor = publicoServidor.CopyWithPrivateKey(rsaServidor))
                    {
                        var pfx = servidor.Export(X509ContentType.Pfx, password);
                        File.WriteAllBytes(Path.Combine(carpeta, "comedor-servidor.pfx"), pfx);
                    }
                }
            }
        }

        File.WriteAllBytes(Path.Combine(carpeta, "ca-comedor.cer"), derCa);
        var pem = "-----BEGIN CERTIFICATE-----\n"
                  + Convert.ToBase64String(derCa, Base64FormattingOptions.InsertLineBreaks)
                  + "\n-----END CERTIFICATE-----\n";
        File.WriteAllText(Path.Combine(carpeta, "ca-comedor.pem"), pem);
    }
}
'@

Add-Type -TypeDefinition $codigo

Write-Host "Generando CA local y certificado de servidor para '$Nombre' / '$Ip'..." -ForegroundColor Cyan
[GeneradorCertificadosComedor]::Generar($Nombre, $Ip, $carpetaCerts, $Password)

$configuracionHttps = @{
    Https = @{
        Enabled = $true
        Port = $PuertoHttps
        HttpLocalPort = $PuertoHttpLocal
        PfxPath = $rutaPfx
        PfxPassword = $Password
    }
} | ConvertTo-Json -Depth 5

[IO.File]::WriteAllText($rutaHttps, $configuracionHttps, (New-Object System.Text.UTF8Encoding($false)))

if (-not $NoInstalarCa) {
    if (-not (Test-EsAdministrador)) {
        Write-Host "No se instaló la CA en Windows porque la consola no es de administrador." -ForegroundColor Yellow
        Write-Host "Ejecute de nuevo como administrador o instale '$rutaCaCer' manualmente."
    }
    else {
        try {
            Import-Certificate -FilePath $rutaCaCer -CertStoreLocation "Cert:\LocalMachine\Root" | Out-Null
            Write-Host "CA instalada en el almacén Raíz del equipo (Windows confía en ella)." -ForegroundColor Green
        }
        catch {
            Write-Host "No se pudo instalar la CA automáticamente: $($_.Exception.Message)" -ForegroundColor Yellow
            Write-Host "Instale '$rutaCaCer' manualmente en Certificados > Entidades de certificación raíz de confianza."
        }
    }
}

if (Test-EsAdministrador) {
    foreach ($carpeta in @($carpetaCerts, $carpetaConfig)) {
        & icacls $carpeta /inheritance:r /grant:r "*S-1-5-32-544:(OI)(CI)F" "*S-1-5-18:(OI)(CI)F" 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0) {
            Write-Host "Advertencia: no se pudieron restringir los permisos de '$carpeta'." -ForegroundColor Yellow
        }
    }

    foreach ($archivo in @($rutaHttps, $rutaPfx)) {
        & icacls $archivo /inheritance:r /grant:r "*S-1-5-32-544:F" "*S-1-5-18:R" 2>$null | Out-Null
    }
}

Write-Host ""
Write-Host "Certificado generado:" -ForegroundColor Green
Write-Host "  CA para Android: $rutaCaCer (también $rutaCaPem)"
Write-Host "  PFX del servidor: $rutaPfx"
Write-Host "  Configuración: $rutaHttps"
Write-Host "  Puerto HTTPS: $PuertoHttps · HTTP local de diagnóstico: $PuertoHttpLocal"
Write-Host ""
Write-Host "Qué hacer ahora:" -ForegroundColor Cyan
Write-Host "  1. Reinicie la API o el servicio para que lea https.json."
Write-Host "  2. En Android, transfiera '$rutaCaCer' e instálela como certificado de CA"
Write-Host "     (Ajustes > Seguridad > Cifrado y credenciales > Instalar un certificado > Certificado de CA)."
Write-Host "  3. Abra la PWA en el Android con HTTPS usando este nombre o IP:"
Write-Host "       https://${Nombre}:$PuertoHttps"
Write-Host "       https://${Ip}:$PuertoHttps"
Write-Host "  4. Asegúrese de que el nombre '$Nombre' resuelve a '$Ip' en el DNS del router,"
Write-Host "     o use directamente la IP. No se asume mDNS/.local."
Write-Host ""
Write-Host "La contraseña del PFX quedó en https.json; restrinja el acceso a $carpetaConfig." -ForegroundColor Yellow
