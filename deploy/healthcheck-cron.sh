#!/usr/bin/env bash
# Host cron health check (R-0019). Run every minute, for example in /etc/cron.d/buildinghub:
#   * * * * * root /opt/buildinghub/deploy/healthcheck-cron.sh /etc/buildinghub/healthcheck.env
# The env file sets HEALTH_URL, and optionally ALERT_EMAIL (needs a working `mail` command),
# TELEGRAM_BOT_TOKEN, TELEGRAM_CHAT_ID and TELEGRAM_PROXY (off by default).
# Alerts are sent only when the state changes (failure and recovery), never every minute.
set -uo pipefail
# shellcheck disable=SC1090
[[ -n "${1:-}" ]] && source "$1"
url="${HEALTH_URL:-http://127.0.0.1:8085/health/ready}"
state_file="${STATE_FILE:-/var/tmp/buildinghub-health.state}"

if curl -fsS --max-time 10 -o /dev/null "$url"; then now=up; else now=down; fi
before="$(cat "$state_file" 2>/dev/null || echo up)"
[[ "$now" == "$before" ]] && exit 0
echo "$now" > "$state_file"

message="BuildingHub $(hostname): health check is $now ($url) at $(date -u +%Y-%m-%dT%H:%M:%SZ)"
if [[ -n "${ALERT_EMAIL:-}" ]] && command -v mail >/dev/null; then
  echo "$message" | mail -s "BuildingHub is $now" "$ALERT_EMAIL"
fi
if [[ -n "${TELEGRAM_BOT_TOKEN:-}" && -n "${TELEGRAM_CHAT_ID:-}" ]]; then
  proxy=()
  [[ -n "${TELEGRAM_PROXY:-}" ]] && proxy=(--proxy "$TELEGRAM_PROXY")
  curl -fsS --max-time 20 "${proxy[@]}" -o /dev/null \
    --data-urlencode "chat_id=$TELEGRAM_CHAT_ID" --data-urlencode "text=$message" \
    "https://api.telegram.org/bot$TELEGRAM_BOT_TOKEN/sendMessage" || true
fi
