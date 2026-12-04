<#
.SYNOPSIS
    XPay Docker Control Utility for Windows (PowerShell)
.DESCRIPTION
    Manages the X-Pay microservice stack on Windows.
    Target DB: 196.190.251.194:5433 (xpaydatabase)
.EXAMPLE
    .\xpay.ps1 up
    .\xpay.ps1 up --all
    .\xpay.ps1 status
    .\xpay.ps1 logs payment-api
#>

[CmdletBinding()]
param (
    [Parameter(Position = 0)]
    [string]$Command = "help",

    [Parameter(Position = 1)]
    [string]$Option = "",

    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$RemainingArgs
)

$ErrorActionPreference = "Stop"

# Configuration
$ProjectName = "x-pay"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $ScriptDir

$RemoteDbHost = $env:XPAY_REMOTE_DB_HOST
$RemoteDbPort = if ($env:XPAY_REMOTE_DB_PORT) { $env:XPAY_REMOTE_DB_PORT } else { 5432 }
$RemoteDbName = $env:XPAY_REMOTE_DB_NAME
$RemoteDbUser = $env:XPAY_REMOTE_DB_USER
# Remote database credentials come from the environment (XPAY_REMOTE_DB_*); never commit them.
$RemoteDbPass = $env:XPAY_REMOTE_DB_PASSWORD

function Write-Banner {
    Write-Host "  ██╗  ██╗       ██████╗  █████╗ ██╗   ██╗" -ForegroundColor Cyan
    Write-Host "  ╚██╗██╔╝       ██╔══██╗██╔══██╗╚██╗ ██╔╝" -ForegroundColor Cyan
    Write-Host "   ╚███╔╝  █████╗██████╔╝███████║ ╚████╔╝ " -ForegroundColor Cyan
    Write-Host "   ██╔██╗  ╚════╝██╔═══╝ ██╔══██║  ╚██╔╝  " -ForegroundColor Cyan
    Write-Host "  ██╔╝ ██╗       ██║     ██║  ██║   ██║   " -ForegroundColor Cyan
    Write-Host "  ╚═╝  ╚═╝       ╚═╝     ╚═╝  ╚═╝   ╚═╝   " -ForegroundColor Cyan
    Write-Host "  Ethiopian Multi-Provider Payment Gateway" -ForegroundColor DarkCyan
    Write-Host ""
}

function Ensure-Docker {
    $null = docker info 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host "[!] Docker daemon is not running." -ForegroundColor Yellow
        Write-Host "[*] Attempting to launch Docker Desktop..." -ForegroundColor Cyan

        $dockerProc = Get-Process "Docker Desktop" -ErrorAction SilentlyContinue
        if (-not $dockerProc) {
            $dockerDesktopPath = "$env:ProgramFiles\Docker\Docker\Docker Desktop.exe"
            if (Test-Path $dockerDesktopPath) {
                Start-Process $dockerDesktopPath
            } else {
                Start-Process "Docker Desktop" -ErrorAction SilentlyContinue
            }
        }

        Write-Host -NoNewline "Waiting for Docker daemon to initialize"
        for ($i = 1; $i -le 30; $i++) {
            Start-Sleep -Seconds 2
            $null = docker info 2>&1
            if ($LASTEXITCODE -eq 0) {
                Write-Host ""
                Write-Host "[✓] Docker daemon is ready!" -ForegroundColor Green
                return
            }
            Write-Host -NoNewline "."
        }

        Write-Host ""
        Write-Host "[✗] Docker Desktop did not start in time. Please start Docker Desktop manually." -ForegroundColor Red
        exit 1
    }
}

function Show-Help {
    Write-Banner
    Write-Host "TARGET DATABASE: " -NoNewline -ForegroundColor White
    Write-Host "${RemoteDbHost}:${RemoteDbPort}/${RemoteDbName}" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "USAGE:" -ForegroundColor White
    Write-Host "  .\xpay.ps1 <command> [options]    (PowerShell)"
    Write-Host "  xpay <command> [options]          (CMD / PowerShell via xpay.bat)"
    Write-Host ""
    Write-Host "COMMANDS:" -ForegroundColor White
    Write-Host "  up | start             Start 4 .NET 9 backend APIs (connected to remote DB)" -ForegroundColor Green
    Write-Host "  up --all | start:all   Start everything (backend APIs + Angular frontends)" -ForegroundColor Green
    Write-Host "  up --local-db          Start backend APIs + local fallback Postgres container" -ForegroundColor Green
    Write-Host "  down | stop            Stop all running containers" -ForegroundColor Yellow
    Write-Host "  status | ps            List containers in group 'x-pay' and health" -ForegroundColor Cyan
    Write-Host "  logs [service]         Stream live logs (e.g. .\xpay.ps1 logs payment-api)" -ForegroundColor Blue
    Write-Host "  restart [service]      Restart specific service or whole stack" -ForegroundColor Magenta
    Write-Host "  build [service]        Build or rebuild Docker images" -ForegroundColor Cyan
    Write-Host "  db:test                Test network & port connectivity to remote DB" -ForegroundColor Green
    Write-Host "  db:cli                 Connect to remote DB via psql CLI" -ForegroundColor Yellow
    Write-Host ""
    Write-Host "AVAILABLE SERVICES:" -ForegroundColor White
    Write-Host "  identity-api   - Identity & Auth API (Port 7091)"
    Write-Host "  merchant-api   - Merchant & Developer API (Port 7092)"
    Write-Host "  admin-api      - Admin & System Settings API (Port 7093)"
    Write-Host "  payment-api    - Payment Core & Engine API (Port 7094)"
    Write-Host "  checkout-web   - Hosted Checkout Angular Frontend (Port 7074)"
    Write-Host "  admin-web      - Admin Portal Angular Frontend (Port 7071)"
    Write-Host "  merchant-web   - Merchant Portal Angular Frontend (Port 7073)"
    Write-Host "  landing-web    - Public Landing Angular Frontend (Port 7070)"
}

switch ($Command.ToLower()) {
    { $_ -in @("up", "start") } {
        Ensure-Docker
        if ($Option -eq "--all" -or $Command -eq "start:all") {
            Write-Host "[*] Starting all services in group '$ProjectName' (connected to $RemoteDbHost)..." -ForegroundColor Cyan
            docker compose -p $ProjectName --profile all up -d --build
        } elseif ($Option -eq "--local-db") {
            Write-Host "[*] Starting backend APIs + local fallback Postgres..." -ForegroundColor Cyan
            docker compose -p $ProjectName --profile local-db up -d
        } else {
            Write-Host "[*] Starting 4 .NET 9 backend APIs in group '$ProjectName' (connected to $RemoteDbHost)..." -ForegroundColor Cyan
            docker compose -p $ProjectName up -d identity-api merchant-api admin-api payment-api
        }
        Write-Host ""
        Write-Host "[✓] Services started successfully!" -ForegroundColor Green
        Write-Host "Run .\xpay.ps1 status to view ports and health." -ForegroundColor Gray
    }

    { $_ -in @("down", "stop") } {
        Ensure-Docker
        Write-Host "[*] Stopping all services in group '$ProjectName'..." -ForegroundColor Yellow
        docker compose -p $ProjectName --profile all --profile local-db down
        Write-Host "[✓] All containers stopped." -ForegroundColor Green
    }

    "restart" {
        Ensure-Docker
        if ($Option) {
            Write-Host "[*] Restarting $Option..." -ForegroundColor Cyan
            docker compose -p $ProjectName restart $Option
        } else {
            Write-Host "[*] Restarting all services..." -ForegroundColor Cyan
            docker compose -p $ProjectName restart
        }
        Write-Host "[✓] Restart complete." -ForegroundColor Green
    }

    "build" {
        Ensure-Docker
        if ($Option) {
            Write-Host "[*] Building $Option image..." -ForegroundColor Cyan
            docker compose -p $ProjectName --profile all build $Option
        } else {
            Write-Host "[*] Building all images..." -ForegroundColor Cyan
            docker compose -p $ProjectName --profile all build
        }
        Write-Host "[✓] Build complete." -ForegroundColor Green
    }

    "logs" {
        Ensure-Docker
        if ($Option) {
            docker compose -p $ProjectName logs -f --tail=100 $Option
        } else {
            docker compose -p $ProjectName logs -f --tail=50
        }
    }

    { $_ -in @("status", "ps") } {
        Ensure-Docker
        Write-Banner
        Write-Host "Current containers in group '$ProjectName':" -ForegroundColor White
        docker compose -p $ProjectName --profile all --profile local-db ps --format "table {{.Name}}`t{{.Status}}`t{{.Ports}}"
    }

    "db:test" {
        Write-Host "[*] Testing connection to ${RemoteDbHost}:${RemoteDbPort}..." -ForegroundColor Cyan
        try {
            $test = Test-NetConnection -ComputerName $RemoteDbHost -Port $RemoteDbPort -WarningAction SilentlyContinue
            if ($test.TcpTestSucceeded) {
                Write-Host "[✓] Success: Remote PostgreSQL server at ${RemoteDbHost}:${RemoteDbPort} is reachable!" -ForegroundColor Green
            } else {
                Write-Host "[✗] Failed: Cannot connect to ${RemoteDbHost}:${RemoteDbPort}." -ForegroundColor Red
                exit 1
            }
        } catch {
            Write-Host "[!] Test-NetConnection failed. Falling back to TCP socket test..." -ForegroundColor Yellow
            try {
                $tcp = New-Object System.Net.Sockets.TcpClient
                $tcp.Connect($RemoteDbHost, $RemoteDbPort)
                $tcp.Close()
                Write-Host "[✓] Success: Remote PostgreSQL server at ${RemoteDbHost}:${RemoteDbPort} is reachable!" -ForegroundColor Green
            } catch {
                Write-Host "[✗] Failed: Cannot connect to ${RemoteDbHost}:${RemoteDbPort} ($($_.Exception.Message))." -ForegroundColor Red
                exit 1
            }
        }
    }

    "db:cli" {
        Write-Host "[*] Connecting to $RemoteDbName at ${RemoteDbHost}:${RemoteDbPort}..." -ForegroundColor Cyan
        $psqlCmd = Get-Command psql -ErrorAction SilentlyContinue
        if ($psqlCmd) {
            $env:PGPASSWORD = $RemoteDbPass
            & psql -h $RemoteDbHost -p $RemoteDbPort -U $RemoteDbUser -d $RemoteDbName
        } else {
            Ensure-Docker
            docker run --rm -it -e PGPASSWORD=$RemoteDbPass postgres:16-alpine psql -h $RemoteDbHost -p $RemoteDbPort -U $RemoteDbUser -d $RemoteDbName
        }
    }

    { $_ -in @("help", "--help", "-h", "") } {
        Show-Help
    }

    default {
        Write-Host "[✗] Unknown command: $Command" -ForegroundColor Red
        Show-Help
        exit 1
    }
}
