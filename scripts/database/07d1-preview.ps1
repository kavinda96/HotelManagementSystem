# LocalDB development only. Read-only reconciliation via ADO.NET, no SSMS required.
$ErrorActionPreference = 'Stop'
$connection = New-Object System.Data.SqlClient.SqlConnection 'Server=(localdb)\MSSQLLocalDB;Database=HotelBlueSkyDev;Integrated Security=True;Pooling=False'
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    $command.CommandText = Get-Content -Raw (Join-Path $PSScriptRoot '07d1-preview.sql')
    $data = New-Object System.Data.DataSet
    $adapter = New-Object System.Data.SqlClient.SqlDataAdapter $command
    [void]$adapter.Fill($data)
    $file = Join-Path $env:USERPROFILE ("HotelBlueSkyDev_07D1_{0}.xml" -f (Get-Date -Format yyyyMMdd_HHmmssfff))
    $data.WriteXml($file, [System.Data.XmlWriteMode]::WriteSchema)
    foreach ($table in $data.Tables) { $table | Format-Table -AutoSize | Out-Host }
    Write-Host "Review the private reconciliation file $file"
}
finally { $connection.Dispose() }
