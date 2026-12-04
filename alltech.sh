#!/usr/bin/env bash
# ==============================================================================
# XPay Docker Control Utility
# Project Group: x-pay
# Target DB: 196.190.251.194:5433 (xpaydatabase)
# ==============================================================================

set -e

PROJECT_NAME="x-pay"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

# Database Configuration
REMOTE_DB_HOST="${XPAY_REMOTE_DB_HOST:-}"
REMOTE_DB_PORT="${XPAY_REMOTE_DB_PORT:-5432}"
REMOTE_DB_NAME="${XPAY_REMOTE_DB_NAME:-}"
REMOTE_DB_USER="${XPAY_REMOTE_DB_USER:-}"
# Remote database credentials come from the environment (XPAY_REMOTE_DB_*); never commit them.
REMOTE_DB_PASS="${XPAY_REMOTE_DB_PASSWORD:-}"

# Colors for terminal output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
CYAN='\033[0;36m'
BOLD='\033[1m'
NC='\033[0m' # No Color

print_banner() {
    echo -e "${CYAN}${BOLD}"
    echo "  ██╗  ██╗       ██████╗  █████╗ ██╗   ██╗"
    echo "  ╚██╗██╔╝       ██╔══██╗██╔══██╗╚██╗ ██╔╝"
    echo "   ╚███╔╝  █████╗██████╔╝███████║ ╚████╔╝ "
    echo "   ██╔██╗  ╚════╝██╔═══╝ ██╔══██║  ╚██╔╝  "
    echo "  ██╔╝ ██╗       ██║     ██║  ██║   ██║   "
    echo "  ╚═╝  ╚═╝       ╚═╝     ╚═╝  ╚═╝   ╚═╝   "
    echo "  Ethiopian Multi-Provider Payment Gateway"
    echo -e "${NC}"
}

ensure_docker() {
    if ! docker info >/dev/null 2>&1; then
        echo -e "${YELLOW}[!] Docker daemon is not running.${NC}"
        if [[ "$OSTYPE" == "darwin"* ]]; then
            echo -e "${CYAN}[*] Attempting to launch Docker Desktop on macOS...${NC}"
            open -a Docker
        elif [[ "$OSTYPE" == "msys"* || "$OSTYPE" == "cygwin"* ]]; then
            echo -e "${CYAN}[*] Attempting to launch Docker Desktop on Windows...${NC}"
            if command -v powershell.exe >/dev/null 2>&1; then
                powershell.exe -NoProfile -Command "Start-Process 'Docker Desktop' -ErrorAction SilentlyContinue" 2>/dev/null || true
            else
                cmd.exe /c start "" "Docker Desktop" 2>/dev/null || true
            fi
        else
            echo -e "${RED}[✗] Please start Docker service first: sudo systemctl start docker${NC}"
            exit 1
        fi

        echo -ne "Waiting for Docker daemon to initialize"
        for i in {1..30}; do
            if docker info >/dev/null 2>&1; then
                echo -e "\n${GREEN}[✓] Docker daemon is ready!${NC}"
                return 0
            fi
            echo -n "."
            sleep 2
        done
        echo -e "\n${RED}[✗] Docker Desktop did not start in time. Please start it manually.${NC}"
        exit 1
    fi
}

cmd_help() {
    print_banner
    echo -e "${BOLD}TARGET DATABASE:${NC} ${CYAN}${REMOTE_DB_HOST}:${REMOTE_DB_PORT}/${REMOTE_DB_NAME}${NC}"
    echo ""
    echo -e "${BOLD}USAGE:${NC}"
    echo "  ./xpay.sh <command> [options]"
    echo ""
    echo -e "${BOLD}COMMANDS:${NC}"
    echo -e "  ${GREEN}up | start${NC}             Start 4 .NET 9 backend APIs (connected to remote DB)"
    echo -e "  ${GREEN}up --all | start:all${NC}   Start everything (backend APIs + Angular frontends)"
    echo -e "  ${GREEN}up --local-db${NC}          Start backend APIs + local fallback Postgres container"
    echo -e "  ${YELLOW}down | stop${NC}            Stop all running containers"
    echo -e "  ${CYAN}status | ps${NC}            List containers in group 'x-pay' and health"
    echo -e "  ${BLUE}logs [service]${NC}         Stream live logs (e.g. ./xpay.sh logs payment-api)"
    echo -e "  ${MAGENTA}restart [service]${NC}      Restart specific service or whole stack"
    echo -e "  ${CYAN}build [service]${NC}        Build or rebuild Docker images"
    echo -e "  ${GREEN}db:test${NC}                Test network & port connectivity to ${REMOTE_DB_HOST}:${REMOTE_DB_PORT}"
    echo -e "  ${YELLOW}db:cli${NC}                 Connect to ${REMOTE_DB_NAME} on ${REMOTE_DB_HOST}"
    echo ""
    echo -e "${BOLD}AVAILABLE SERVICES:${NC}"
    echo "  identity-api   - Identity & Auth API (Port 7091)"
    echo "  merchant-api   - Merchant & Developer API (Port 7092)"
    echo "  admin-api      - Admin & System Settings API (Port 7093)"
    echo "  payment-api    - Payment Core & Engine API (Port 7094)"
    echo "  checkout-web   - Hosted Checkout Angular Frontend (Port 7074)"
    echo "  admin-web      - Admin Portal Angular Frontend (Port 7071)"
    echo "  merchant-web   - Merchant Portal Angular Frontend (Port 7073)"
    echo "  landing-web    - Public Landing Angular Frontend (Port 7070)"
}

case "$1" in
    up|start)
        ensure_docker
        if [ "$2" == "--all" ] || [ "$1" == "start:all" ]; then
            echo -e "${CYAN}[*] Starting all services in group '${PROJECT_NAME}' (connected to ${REMOTE_DB_HOST})...${NC}"
            docker compose -p "$PROJECT_NAME" --profile all up -d --build
        elif [ "$2" == "--local-db" ]; then
            echo -e "${CYAN}[*] Starting backend APIs + local fallback Postgres...${NC}"
            docker compose -p "$PROJECT_NAME" --profile local-db up -d
        else
            echo -e "${CYAN}[*] Starting 4 .NET 9 backend APIs in group '${PROJECT_NAME}' (connected to ${REMOTE_DB_HOST})...${NC}"
            docker compose -p "$PROJECT_NAME" up -d identity-api merchant-api admin-api payment-api
        fi
        echo ""
        echo -e "${GREEN}[✓] Services started successfully!${NC}"
        echo -e "Run ${BOLD}./xpay.sh status${NC} to view ports and health."
        ;;

    down|stop)
        ensure_docker
        echo -e "${YELLOW}[*] Stopping all services in group '${PROJECT_NAME}'...${NC}"
        docker compose -p "$PROJECT_NAME" --profile all --profile local-db down
        echo -e "${GREEN}[✓] All containers stopped.${NC}"
        ;;

    restart)
        ensure_docker
        if [ -n "$2" ]; then
            echo -e "${CYAN}[*] Restarting $2...${NC}"
            docker compose -p "$PROJECT_NAME" restart "$2"
        else
            echo -e "${CYAN}[*] Restarting all services...${NC}"
            docker compose -p "$PROJECT_NAME" restart
        fi
        echo -e "${GREEN}[✓] Restart complete.${NC}"
        ;;

    build)
        ensure_docker
        if [ -n "$2" ]; then
            echo -e "${CYAN}[*] Building $2 image...${NC}"
            docker compose -p "$PROJECT_NAME" --profile all build "$2"
        else
            echo -e "${CYAN}[*] Building all images...${NC}"
            docker compose -p "$PROJECT_NAME" --profile all build
        fi
        echo -e "${GREEN}[✓] Build complete.${NC}"
        ;;

    logs)
        ensure_docker
        if [ -n "$2" ]; then
            docker compose -p "$PROJECT_NAME" logs -f --tail=100 "$2"
        else
            docker compose -p "$PROJECT_NAME" logs -f --tail=50
        fi
        ;;

    status|ps)
        ensure_docker
        print_banner
        echo -e "${BOLD}Current containers in group '${PROJECT_NAME}':${NC}"
        docker compose -p "$PROJECT_NAME" --profile all --profile local-db ps --format "table {{.Name}}\t{{.Status}}\t{{.Ports}}"
        ;;

    db:test)
        echo -e "${CYAN}[*] Testing connection to ${REMOTE_DB_HOST}:${REMOTE_DB_PORT}...${NC}"
        CONNECTED=0
        if command -v nc >/dev/null 2>&1; then
            if nc -zv -w 5 "$REMOTE_DB_HOST" "$REMOTE_DB_PORT" 2>&1; then CONNECTED=1; fi
        elif command -v powershell.exe >/dev/null 2>&1; then
            if powershell.exe -NoProfile -Command "(Test-NetConnection -ComputerName '$REMOTE_DB_HOST' -Port $REMOTE_DB_PORT -WarningAction SilentlyContinue).TcpTestSucceeded" 2>/dev/null | grep -iq "True"; then CONNECTED=1; fi
        elif (echo >/dev/tcp/"$REMOTE_DB_HOST"/"$REMOTE_DB_PORT") >/dev/null 2>&1; then
            CONNECTED=1
        fi

        if [ "$CONNECTED" -eq 1 ]; then
            echo -e "${GREEN}[✓] Success: Remote PostgreSQL server at ${REMOTE_DB_HOST}:${REMOTE_DB_PORT} is reachable!${NC}"
        else
            echo -e "${RED}[✗] Failed: Cannot connect to ${REMOTE_DB_HOST}:${REMOTE_DB_PORT}.${NC}"
            exit 1
        fi
        ;;

    db:cli)
        echo -e "${CYAN}[*] Connecting to ${REMOTE_DB_NAME} at ${REMOTE_DB_HOST}:${REMOTE_DB_PORT}...${NC}"
        if command -v psql >/dev/null 2>&1; then
            PGPASSWORD="$REMOTE_DB_PASS" psql -h "$REMOTE_DB_HOST" -p "$REMOTE_DB_PORT" -U "$REMOTE_DB_USER" -d "$REMOTE_DB_NAME"
        else
            ensure_docker
            docker run --rm -it -e PGPASSWORD="$REMOTE_DB_PASS" postgres:16-alpine psql -h "$REMOTE_DB_HOST" -p "$REMOTE_DB_PORT" -U "$REMOTE_DB_USER" -d "$REMOTE_DB_NAME"
        fi
        ;;

    help|--help|-h|"")
        cmd_help
        ;;

    *)
        echo -e "${RED}[✗] Unknown command: $1${NC}"
        cmd_help
        exit 1
        ;;
esac
