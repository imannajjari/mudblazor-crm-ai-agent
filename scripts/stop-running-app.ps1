param([Parameter(Mandatory = $true)][string]$DllPath)

# Stops app instances left running from this exact DLL (for example after Visual Studio stopped
# debugging without ending the app), so the build can copy the new DLL into bin.
$target = [IO.Path]::GetFullPath($DllPath).ToLowerInvariant()

Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" |
    Where-Object { $_.CommandLine -and $_.CommandLine.ToLowerInvariant().Contains($target) } |
    ForEach-Object {
        Write-Host "Stopping leftover app process $($_.ProcessId)"
        Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue
    }

exit 0
