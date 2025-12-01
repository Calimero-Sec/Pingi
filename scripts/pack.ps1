<#
Pack .NET projects for release.
Usage: Run from repository root.
#>
param()

Write-Host "Packing .NET projects..."
dotnet restore
dotnet pack Pingi.Core -c Release -o .\artifacts
dotnet pack Pingi.Client -c Release -o .\artifacts
Write-Host "Packages written to .\artifacts"
