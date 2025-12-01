<#
Build Go edge server binaries for release.
Usage: Run from repository root.
#>
param()

Set-Location "$PSScriptRoot\..\backend\edge"
Write-Host "Building edge server..."
go build -o ..\..\artifacts\pingi-edge.exe server.go
Write-Host "Built artifacts\pingi-edge.exe"
