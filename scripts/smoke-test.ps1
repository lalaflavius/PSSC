$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$dataPath = Join-Path $root 'data'
$null = New-Item -ItemType Directory -Force $dataPath
$stdout = Join-Path $dataPath 'smoke-test.stdout.log'
$stderr = Join-Path $dataPath 'smoke-test.stderr.log'
$arguments = @('src\EventRent.Api\bin\Debug\net10.0\EventRent.Api.dll', '--urls', 'http://127.0.0.1:5187')
$process = Start-Process -FilePath 'dotnet' -ArgumentList $arguments -WorkingDirectory $root `
    -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr

try {
    $ready = $false
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        try {
            $health = Invoke-RestMethod 'http://127.0.0.1:5187/health'
            if ($health.status -eq 'ok') { $ready = $true; break }
        } catch {
            Start-Sleep -Seconds 1
        }
    }

    if (-not $ready) { throw "API did not start. $(Get-Content $stderr -Raw)" }
    $swagger = Invoke-WebRequest 'http://127.0.0.1:5187/swagger/v1/swagger.json' -UseBasicParsing
    $equipment = Invoke-RestMethod 'http://127.0.0.1:5187/api/equipment'
    if ($equipment.Count -lt 8) { throw 'Seed catalog was not returned.' }
    $availability = Invoke-RestMethod 'http://127.0.0.1:5187/api/equipment/availability?startDate=2027-07-10&endDate=2027-07-11'
    $request = @{
        customerName = 'HTTP Demo'
        customerEmail = 'http-demo@example.test'
        eventName = 'HTTP end-to-end'
        deliveryAddress = '10 Example Street, Cluj'
        startDate = '2027-07-10'
        endDate = '2027-07-11'
        lines = @(@{ equipmentId = 'chairs'; quantity = 10 })
    } | ConvertTo-Json -Depth 5
    $created = Invoke-RestMethod -Method Post -Uri 'http://127.0.0.1:5187/api/orders' `
        -ContentType 'application/json' -Body $request
    $payment = @{ amount = $created.invoice.totalDue; reference = 'HTTP-TEST' } | ConvertTo-Json
    Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5187/api/invoices/$($created.invoice.id)/payments" `
        -ContentType 'application/json' -Body $payment | Out-Null

    foreach ($step in @('prepare', 'dispatch', 'confirm-delivery', 'schedule-collection', 'collect')) {
        Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5187/api/deliveries/$($created.delivery.id)/$step" | Out-Null
    }
    $inspection = @{ condition = 'Good'; allReturned = $true; notes = 'HTTP test inspection' } | ConvertTo-Json
    Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5187/api/deliveries/$($created.delivery.id)/inspect" `
        -ContentType 'application/json' -Body $inspection | Out-Null
    $final = Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5187/api/deliveries/$($created.delivery.id)/complete"
    if ($final.state -ne 'Completed') { throw 'Fulfillment did not reach Completed state.' }

    Write-Output "HTTP smoke passed: Swagger $($swagger.StatusCode); $($equipment.Count) equipment items; $($availability.Count) availability rows; order $($created.order.id); fulfillment $($final.state)."
} finally {
    if (-not $process.HasExited) {
        Stop-Process -Id $process.Id
        $process.WaitForExit()
    }
    Remove-Item $dataPath -Recurse -Force -ErrorAction SilentlyContinue
}
