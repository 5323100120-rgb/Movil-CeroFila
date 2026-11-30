param([string]$ApiUrl = 'http://localhost:5138')
$ErrorActionPreference = 'Stop'
Write-Host 'Verificando API .NET de FilaCero...'
foreach ($ruta in @('/api/salud', '/api/salud/bd', '/api/sucursales')) {
    $uri = $ApiUrl.TrimEnd('/') + $ruta
    try {
        Write-Host "GET $uri" -ForegroundColor Cyan
        Invoke-RestMethod -Uri $uri -Method Get | ConvertTo-Json -Depth 6
    } catch {
        Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
        exit 1
    }
}
Write-Host 'Los endpoints públicos responden. Ahora prueba login, citas y triaje con tu usuario desde la app.' -ForegroundColor Green
