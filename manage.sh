#!/bin/bash
# MangaReaderV3 control plane CLI (bash equivalent of manage.ps1).
# Run without args for an interactive prompt.

set -e

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ENV_FILE="$REPO_ROOT/.env"
ENV_EXAMPLE_FILE="$REPO_ROOT/.env.example"
SESSION_FILE="$REPO_ROOT/.manage-session"
COMPOSE="docker compose -f $REPO_ROOT/docker-compose.yml"

c_cyan='\033[0;36m'; c_green='\033[0;32m'; c_yellow='\033[0;33m'; c_red='\033[0;31m'; c_reset='\033[0m'
info()  { printf "${c_cyan}→ %s${c_reset}\n" "$*"; }
ok()    { printf "${c_green}✓ %s${c_reset}\n" "$*"; }
warn()  { printf "${c_yellow}! %s${c_reset}\n" "$*"; }
err()   { printf "${c_red}✗ %s${c_reset}\n" "$*" >&2; }

require_jq() {
  if ! command -v jq >/dev/null 2>&1; then
    err "jq is required for API commands. Install with: brew install jq  /  apt install jq"
    return 1
  fi
}

load_env() {
  [ -f "$ENV_FILE" ] || return 0
  set -a
  # shellcheck disable=SC1090
  . "$ENV_FILE"
  set +a
}

env_get() {
  local key="$1"
  [ -f "$ENV_FILE" ] || return 0
  grep -E "^\s*${key}=" "$ENV_FILE" | head -1 | sed "s/^[^=]*=//"
}

env_set() {
  local key="$1" value="$2"
  [ -f "$ENV_FILE" ] || { err "No .env file. Run './manage.sh start' once to bootstrap."; return 1; }
  if grep -qE "^\s*${key}=" "$ENV_FILE"; then
    # In-place edit, portable between BSD/GNU sed
    local tmp
    tmp=$(mktemp)
    awk -v k="$key" -v v="$value" 'BEGIN{FS=OFS="="} $1==k {print k "=" v; next} {print}' "$ENV_FILE" > "$tmp"
    mv "$tmp" "$ENV_FILE"
  else
    printf "\n%s=%s\n" "$key" "$value" >> "$ENV_FILE"
  fi
  ok "Set $key in .env"
}

api_base_url() {
  local port
  port=$(env_get API_PORT)
  echo "http://localhost:${port:-5002}"
}

# ── Commands ──────────────────────────────────────────────────────────────

cmd_start() {
  info "Delegating to start-docker.sh..."
  "$REPO_ROOT/start-docker.sh" "$@"
}

cmd_stop() {
  info "Stopping stack..."
  load_env
  $COMPOSE down
}

cmd_restart() {
  load_env
  if [ -n "$1" ]; then
    info "Restarting service: $1"
    $COMPOSE up -d --force-recreate "$1"
  else
    info "Restarting full stack..."
    $COMPOSE up -d --force-recreate
  fi
}

cmd_status() {
  load_env
  info "Containers:"
  $COMPOSE ps
  echo ""
  if [ -f "$SESSION_FILE" ] && require_jq; then
    info "API health"
    local token
    token=$(jq -r '.accessToken' "$SESSION_FILE")
    curl -sS -H "Authorization: Bearer $token" "$(api_base_url)/api/Admin/system/health" | jq .
  else
    warn "Not logged in — skipping API health check. Run './manage.sh api login' first."
  fi
}

cmd_logs() {
  load_env
  local follow="" service=""
  for arg in "$@"; do
    case "$arg" in
      -f|--follow) follow="-f" ;;
      *) service="$arg" ;;
    esac
  done
  if [ -n "$service" ]; then
    $COMPOSE logs $follow --tail 200 "$service"
  else
    $COMPOSE logs $follow --tail 200
  fi
}

cmd_clean() {
  load_env
  warn "This will stop the stack and remove the api-data volume."
  read -r -p "Continue? (y/N) " confirm
  case "$confirm" in
    y|Y) ;;
    *) info "Aborted."; return ;;
  esac
  $COMPOSE down
  docker volume rm mangareaderv3_api-data 2>/dev/null || true
  ok "Cleaned. Run 'start' to bring the stack back up."
}

cmd_config() {
  local action="$1" key="$2" value="$3"
  case "$action" in
    get)
      if [ -n "$key" ]; then
        val=$(env_get "$key")
        if [ -z "$val" ]; then warn "$key not set"; else echo "$val"; fi
      else
        grep -E -v "^\s*(#|$)" "$ENV_FILE"
      fi
      ;;
    set)
      [ -z "$key" ] || [ -z "$value" ] && { err "Usage: manage.sh config set <key> <value>"; return; }
      env_set "$key" "$value"
      ;;
    edit)
      "${EDITOR:-nano}" "$ENV_FILE"
      ;;
    *)
      err "Usage: manage.sh config <get|set|edit> [key] [value]"
      ;;
  esac
}

cmd_api_login() {
  require_jq || return 1
  local email="$1" password="$2"
  [ -z "$email" ] && read -r -p "Email: " email
  [ -z "$password" ] && { read -r -s -p "Password: " password; echo; }
  local body
  body=$(jq -n --arg e "$email" --arg p "$password" '{email:$e,password:$p}')
  local response
  if ! response=$(curl -sS -X POST -H "Content-Type: application/json" -d "$body" "$(api_base_url)/api/Auth/login"); then
    err "Login request failed."
    return 1
  fi
  local access refresh
  access=$(echo "$response" | jq -r '.accessToken // empty')
  refresh=$(echo "$response" | jq -r '.refreshToken // empty')
  if [ -z "$access" ]; then
    err "Login failed: $response"
    return 1
  fi
  jq -n --arg a "$access" --arg r "$refresh" --arg e "$email" \
    '{accessToken:$a, refreshToken:$r, email:$e, obtainedAt:now|todate}' > "$SESSION_FILE"
  ok "Logged in as $email. Token saved to .manage-session."
}

cmd_api_logout() {
  rm -f "$SESSION_FILE"
  ok "Session cleared."
}

cmd_api_call() {
  require_jq || return 1
  local method="$1" path="$2" body="$3"
  [ -f "$SESSION_FILE" ] || { err "Not logged in. Run './manage.sh api login' first."; return 1; }
  [ -z "$path" ] && { err "Usage: manage.sh api $method <path> [json-body]"; return 1; }
  local token
  token=$(jq -r '.accessToken' "$SESSION_FILE")
  if [ "$method" = "POST" ] && [ -n "$body" ]; then
    curl -sS -X POST -H "Authorization: Bearer $token" -H "Content-Type: application/json" \
      -d "$body" "$(api_base_url)$path" | jq .
  else
    curl -sS -X "$method" -H "Authorization: Bearer $token" "$(api_base_url)$path" | jq .
  fi
}

cmd_test() {
  local target="$1"
  case "$target" in
    frontend)
      info "Running 3 frontend test projects..."
      dotnet test "$REPO_ROOT/MangaReaderV3Web.UnitTests/MangaReaderV3Web.UnitTests.csproj" --nologo
      dotnet test "$REPO_ROOT/MangaReaderV3Web.BlazorApp.Tests/MangaReaderV3Web.BlazorApp.Tests.csproj" --nologo
      dotnet test "$REPO_ROOT/MangaReaderV3Web.Htmx.Tests/MangaReaderV3Web.Htmx.Tests.csproj" --nologo
      ;;
    e2e)
      "$REPO_ROOT/run-e2e.ps1"
      ;;
    *)
      pwsh "$REPO_ROOT/Test/run-tests.ps1" "$@"
      ;;
  esac
}

cmd_shell() {
  local service="$1"
  [ -z "$service" ] && { err "Usage: manage.sh shell <service>"; return 1; }
  load_env
  docker exec -it "mangareader-$service" sh
}

show_help() {
  cat <<'EOF'
MangaReaderV3 management CLI

Usage:
  manage.sh                         Interactive prompt
  manage.sh <command> [args]        One-shot command

Lifecycle:
  start [--build] [--force]         Start the stack (bootstraps .env if missing)
  stop                              docker compose down
  restart [service]                 Recreate one or all services
  status                            Container ps + API health (requires login)
  logs [service] [-f|--follow]      Last 200 lines (or stream)
  clean                             Stop stack + drop api-data volume

Config:
  config get [key]                  Print one value, or the whole .env
  config set <key> <value>          Update a value in place
  config edit                       Open .env in $EDITOR (default nano)

API (requires jq):
  api login [email] [password]      Get JWT, cache in .manage-session
  api logout                        Clear cached session
  api health                        GET /api/Admin/system/health
  api get <path>                    Authenticated GET
  api post <path> [json-body]       Authenticated POST

Testing:
  test                              Backend xUnit (via Test/run-tests.ps1)
  test frontend                     The 3 frontend test projects
  test e2e                          Playwright (via run-e2e.ps1)

Misc:
  shell <service>                   docker exec -it into a container
  help                              Show this message
EOF
}

dispatch() {
  local cmd="$1"; shift || true
  case "$cmd" in
    ""|help|-h|--help) show_help ;;
    start)    cmd_start "$@" ;;
    stop)     cmd_stop ;;
    restart)  cmd_restart "$@" ;;
    status)   cmd_status ;;
    logs)     cmd_logs "$@" ;;
    clean)    cmd_clean ;;
    config)   cmd_config "$@" ;;
    api)
      sub="$1"; shift || true
      case "$sub" in
        login)  cmd_api_login "$@" ;;
        logout) cmd_api_logout ;;
        health) cmd_api_call GET "/api/Admin/system/health" ;;
        get)    cmd_api_call GET "$@" ;;
        post)   cmd_api_call POST "$@" ;;
        *)      err "Unknown api subcommand: $sub"; show_help ;;
      esac
      ;;
    test)     cmd_test "$@" ;;
    shell)    cmd_shell "$@" ;;
    *)        err "Unknown command: $cmd"; show_help ;;
  esac
}

interactive() {
  printf "${c_cyan}MangaReaderV3 management console. Type 'help' for commands, 'exit' to quit.${c_reset}\n\n"
  while true; do
    read -r -e -p "manga> " line || break
    case "$line" in
      ""|" ") continue ;;
      exit|quit|q) break ;;
    esac
    # shellcheck disable=SC2086
    set -- $line
    dispatch "$@" || true
    echo ""
  done
}

if [ $# -eq 0 ]; then
  interactive
else
  dispatch "$@"
fi
