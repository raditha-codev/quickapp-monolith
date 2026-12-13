#!/usr/bin/env bash
# Integration smoke test: an order created through the monolith is persisted by the order-service.
# Usage: tests/smoke/order-flow.sh            (expects `docker compose up` to be running)
#        tests/smoke/order-flow.sh --compose  (builds, starts and tears down the compose stack)
set -euo pipefail

MONOLITH_URL="${MONOLITH_URL:-http://localhost:5225}"
ORDER_SERVICE_URL="${ORDER_SERVICE_URL:-http://localhost:5003}"
QUICKAPP_USER="${QUICKAPP_USER:-admin}"
QUICKAPP_PASSWORD="${QUICKAPP_PASSWORD:-tempP@ss123}"
REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"

if [[ "${1:-}" == "--compose" ]]; then
  # Separate project name so the throwaway volumes never touch the `docker compose up` dev stack.
  compose=(docker compose -p quickapp-smoke -f "$REPO_ROOT/docker-compose.yml")
  trap '"${compose[@]}" down -v >/dev/null 2>&1' EXIT
  "${compose[@]}" up --build -d
fi

fail() { echo "FAIL: $*" >&2; exit 1; }
pass() { echo "PASS: $*"; }

wait_for() {
  local url=$1
  for _ in $(seq 1 90); do
    curl -fsS -o /dev/null "$url" && return 0
    sleep 2
  done
  fail "$url did not become ready"
}

# status <expected> <curl args...>  -> prints body, fails on unexpected status
request() {
  local expected=$1; shift
  local out status
  out=$(curl -sS -w '\n%{http_code}' "$@")
  status=${out##*$'\n'}
  [[ "$status" == "$expected" ]] || fail "expected HTTP $expected, got $status for: $(sed -E 's/Bearer [^ ]+/Bearer ***/g' <<<"$*") -> ${out%$'\n'*}"
  printf '%s' "${out%$'\n'*}"
}

wait_for "$ORDER_SERVICE_URL/healthz"
wait_for "$MONOLITH_URL/api/customer"
pass "both services are up"

TOKEN=$(request 200 -X POST "$MONOLITH_URL/connect/token" \
  -d grant_type=password -d client_id=quickapp_spa -d scope="profile email roles" \
  --data-urlencode username="$QUICKAPP_USER" --data-urlencode password="$QUICKAPP_PASSWORD" | jq -r .access_token)
[[ -n "$TOKEN" && "$TOKEN" != null ]] || fail "no access token"
AUTH=(-H "Authorization: Bearer $TOKEN")
pass "authenticated with the monolith"

request 401 -o /dev/null -X POST "$MONOLITH_URL/api/orders" -H 'Content-Type: application/json' -d '{}' >/dev/null
pass "anonymous order creation is rejected"

request 401 -o /dev/null "$ORDER_SERVICE_URL/api/orders" >/dev/null
pass "order-service rejects calls without a token"

ORDERS_BEFORE=$(request 200 "${AUTH[@]}" "$ORDER_SERVICE_URL/api/orders" | jq length)

request 400 "${AUTH[@]}" -X POST "$MONOLITH_URL/api/orders" -H 'Content-Type: application/json' \
  -d '{"customerId":1,"orderDetails":[{"productId":999999,"quantity":1}]}' >/dev/null
[[ $(request 200 "${AUTH[@]}" "$ORDER_SERVICE_URL/api/orders" | jq length) == "$ORDERS_BEFORE" ]] \
  || fail "an invalid order reached the order-service"
pass "monolith rejects unknown products before calling the order-service"

CREATED=$(request 201 "${AUTH[@]}" -X POST "$MONOLITH_URL/api/orders" -H 'Content-Type: application/json' \
  -d '{"customerId":1,"discount":10,"comments":"smoke test","orderDetails":[{"productId":1,"quantity":2},{"productId":2,"quantity":1,"discount":5}]}')
ORDER_ID=$(jq -r .id <<<"$CREATED")
TOTAL=$(jq -r .total <<<"$CREATED")
CASHIER=$(jq -r .cashierId <<<"$CREATED")
[[ "$ORDER_ID" =~ ^[0-9]+$ ]] || fail "order id missing: $CREATED"
[[ "$CASHIER" != null && -n "$CASHIER" ]] || fail "cashier was not set from the authenticated user"
jq -e '[.orderDetails[].unitPrice] | sort == [86990, 114234]' <<<"$CREATED" >/dev/null \
  || fail "unit prices were not taken from the monolith product catalog: $CREATED"
jq -e '.total == (114234 * 2 + 86990 - 5 - 10)' <<<"$CREATED" >/dev/null || fail "unexpected total: $TOTAL"
pass "order $ORDER_ID created via monolith (total $TOTAL)"

STORED=$(request 200 "${AUTH[@]}" "$ORDER_SERVICE_URL/api/orders/$ORDER_ID")
jq -e --arg cashier "$CASHIER" --argjson total "$TOTAL" \
  '.customerId == 1 and .cashierId == $cashier and .total == $total and (.details | length) == 2' <<<"$STORED" >/dev/null \
  || fail "order-service copy does not match: $STORED"
pass "order $ORDER_ID is persisted in the order-service"

request 200 "${AUTH[@]}" "$MONOLITH_URL/api/orders/$ORDER_ID" | jq -e --argjson total "$TOTAL" '.total == $total' >/dev/null \
  || fail "monolith read-through does not match"
request 200 "${AUTH[@]}" "$MONOLITH_URL/api/customer" | jq -e --argjson id "$ORDER_ID" \
  '.[] | select(.id == 1) | .orders | any(.id == $id)' >/dev/null || fail "customer 1 does not list order $ORDER_ID"
pass "monolith reads the order back from the order-service (orders + customers APIs)"

request 204 "${AUTH[@]}" -X DELETE "$MONOLITH_URL/api/orders/$ORDER_ID" >/dev/null
request 404 -o /dev/null "${AUTH[@]}" "$ORDER_SERVICE_URL/api/orders/$ORDER_ID" >/dev/null
pass "order $ORDER_ID deleted through the monolith"

echo "Smoke test passed."
